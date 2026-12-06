using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Xsl;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Resources;
using OSKHtmlToPdf.Toc;
using PuppeteerSharp;

namespace OSKHtmlToPdf
{
    // Outline and tables of contents of the conversion: generation, loading and printing of the tables of contents in passes
    // until their number of pages is stable, tree of the headings of the printed objects and event with the public outline.
    // The XML documentation of the class is in PdfConverter.cs, so the public documentation has a single summary.
    public sealed partial class PdfConverter
    {
        #region Constants

        /// <summary>
        /// Maximum number of passes of the tables of contents: after the last one the page numbers may be wrong
        /// </summary>
        private const int MAXIMUMTOCPASSES = 5;

        /// <summary>
        /// Number of pages of each table of contents assumed in the first pass
        /// </summary>
        private const int INITIALTOCPAGES = 1;

        #endregion

        #region Events

        /// <summary>
        /// Raised once for each conversion with the outline of the document, all the levels with their page numbers,
        /// independently of <see cref="PdfDocumentOptions.Outline"/> and <see cref="PdfDocumentOptions.OutlineDepth"/>; it
        /// comes after the printing of the pages and of the tables of contents and before the printing of headers and footers,
        /// also if the conversion fails later
        /// </summary>
        public event EventHandler<OutlineCreatedEventArgs>? OutlineCreated;

        #endregion

        #region Methods

        #region Tables of contents

        /// <summary>
        /// Generates, loads and prints the tables of contents in passes: the first pass assumes one page for each table of
        /// contents; when the number of pages of a table of contents differs from the one assumed, all the tables of contents
        /// are generated again with the new numbers of pages, up to <see cref="MAXIMUMTOCPASSES"/> passes; the phase is
        /// reported only if the document has at least one table of contents
        /// </summary>
        /// <remarks>
        /// In a pass all the tables of contents receive the same XML of the outline, with the numbers of pages assumed at the
        /// start of the pass, so a pass is stable when every table of contents keeps the number of pages assumed. A table of
        /// contents skipped because of a load error is removed from the document, and the other ones are generated again
        /// without it.
        /// </remarks>
        /// <param name="context">Browser context of the conversion</param>
        /// <param name="document">Validated options of the document</param>
        /// <param name="loadedObjects">Loaded objects; the skipped tables of contents are removed</param>
        /// <param name="printedObjects">Printed objects, in the same order, with null in the place of each table of contents,
        /// which receives the printed table of contents; the skipped tables of contents are removed</param>
        /// <param name="links">Links and markers of each loaded object, in the same order</param>
        /// <param name="styleSheets">Custom style sheets of the document (<see cref="TocGenerator.LoadStyleSheets"/>)</param>
        /// <param name="clock">Cultures of the conversion: language of the default title</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>Task completed when the tables of contents are printed</returns>
        /// <exception cref="ConversionException">A table of contents could not be generated or loaded
        /// (<see cref="ConversionError.LoadFailed"/>), printed (<see cref="ConversionError.PrintFailed"/>) or read
        /// (<see cref="ConversionError.CompositionFailed"/>)</exception>
        private async Task PrintTablesOfContentsAsync(IBrowserContext context, PdfDocumentOptions document,
            List<LoadedObject> loadedObjects, List<PrintedObject?> printedObjects,
            IReadOnlyList<(ObjectLinks Links, MarkerInsertion Markers)> links,
            IReadOnlyDictionary<string, XslCompiledTransform> styleSheets, ConversionClock clock,
            CancellationToken cancellationToken)
        {
            var tocIndexes = Enumerable.Range(0, loadedObjects.Count).Where(index => loadedObjects[index].Page == null).ToList();
            var tocCount   = tocIndexes.Count;

            if (tocCount > 0)
            {
                // Number of pages of each table of contents by index of the object; 0 for a table of contents skipped
                var pageCounts = tocIndexes.ToDictionary(index => index, index => INITIALTOCPAGES);
                var stable     = false;
                var pass       = 0;

                OnPhaseChanged(ConversionPhase.PrintingTableOfContents, tocCount);

                while (!stable && pass < MAXIMUMTOCPASSES)
                {
                    var assumedCounts = new Dictionary<int, int>(pageCounts);
                    var passOutline   = CreatePassOutline(loadedObjects, printedObjects, assumedCounts, document.PageOffset, clock);

                    pass++;

                    if (pass > 1)
                    {
                        OnProgressChanged(ConversionPhase.PrintingTableOfContents, 0, tocCount);
                    }

                    for (var position = 0; position < tocCount; position++)
                    {
                        var index = tocIndexes[position];

                        if (assumedCounts[index] > 0)
                        {
                            var printedObject = await PrintTableOfContentsAsync(context, document, loadedObjects[index], index,
                                links[index].Links, styleSheets, passOutline, clock, cancellationToken).ConfigureAwait(false);

                            printedObjects[index] = printedObject;
                            pageCounts[index]     = printedObject?.Summary.PageCount ?? 0;
                        }

                        OnProgressChanged(ConversionPhase.PrintingTableOfContents, position + 1, tocCount);
                    }

                    stable = ReportChangedPageCounts(tocIndexes, assumedCounts, pageCounts);
                }

                if (!stable)
                {
                    OnMessage(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.TocNotStable, MAXIMUMTOCPASSES));
                }

                RemoveSkippedTablesOfContents(loadedObjects, printedObjects);
            }
        }

        /// <summary>
        /// Generates, loads and prints a table of contents, and reads its printed PDF
        /// </summary>
        /// <remarks>
        /// When some headings have links back, the elements of the table of contents whose id is the <c>backLink</c> of their
        /// entries receive a marker, after the destinations of the links of its headers and footers: the positions of the
        /// entries are the destinations of the links back (<see cref="PrintedObject.EntryPositions"/>).
        /// </remarks>
        /// <param name="context">Browser context of the conversion</param>
        /// <param name="document">Validated options of the document</param>
        /// <param name="loadedObject">Table of contents, with its margins</param>
        /// <param name="objectIndex">Index of the table of contents among the loaded objects, written in its markers</param>
        /// <param name="objectLinks">Links of the table of contents: destinations of the links of its headers and footers</param>
        /// <param name="styleSheets">Custom style sheets of the document</param>
        /// <param name="passOutline">XML of the outline of the current pass and identifiers of the entries of the headings with
        /// links back</param>
        /// <param name="clock">Cultures of the conversion: language of the default title</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>Printed table of contents, with its title as title and as only heading and the positions of the entries of
        /// the headings with links back; null if it was skipped because of a load error, with a warning</returns>
        /// <exception cref="ConversionException">The table of contents could not be generated or loaded
        /// (<see cref="ConversionError.LoadFailed"/>), printed (<see cref="ConversionError.PrintFailed"/>) or read
        /// (<see cref="ConversionError.CompositionFailed"/>)</exception>
        private async Task<PrintedObject?> PrintTableOfContentsAsync(IBrowserContext context, PdfDocumentOptions document,
            LoadedObject loadedObject, int objectIndex, ObjectLinks objectLinks,
            IReadOnlyDictionary<string, XslCompiledTransform> styleSheets, (string Xml, IReadOnlyList<int> BackLinkIds) passOutline,
            ConversionClock clock, CancellationToken cancellationToken)
        {
            PrintedObject? result    = null;
            var            options   = loadedObject.Options;
            var            title     = GetTableOfContentsTitle(options, clock);
            var            source    = TocGenerator.Generate(options.TableOfContentsOptions!, styleSheets, passOutline.Xml, title);
            var            fragments = objectLinks.Destinations.Concat(passOutline.BackLinkIds.Select(OutlineXml.GetBackLink)).ToList();
            var            page      = await PageLoader.LoadAsync(context, source, options.Load, options.Web, options.Requests,
                null, document.Network, document.ViewportSize, PageLoader.DEFAULTDEVICESCALEFACTOR, OnMessage,
                cancellationToken).ConfigureAwait(false);

            if (page != null)
            {
                // The headings of the generated HTML are not marked: the only heading of a table of contents is its title
                var markers = await ElementLocator.InsertMarkersAsync(page, objectIndex, fragments, false, options.Description,
                    OnMessage, cancellationToken).ConfigureAwait(false);
                var pdf     = await ObjectRenderer.PrintAsync(page, document, options, loadedObject.Margins, OnMessage,
                    cancellationToken).ConfigureAwait(false);

                await PageLoader.CloseAsync(page).ConfigureAwait(false);

                // The title of the object is the title of the table of contents, also with a custom style sheet that writes
                // another title in the page, or none
                var printed      = ReadPrinted(pdf, objectIndex);
                var summary      = new PrintedSummary(printed.PageCount, title, printed.Markers);
                var headings     = OutlineBuilder.GetTableOfContentsHeadings(options, title);
                var destinations = objectLinks.Destinations.Count;

                result = new PrintedObject(pdf, summary, options, loadedObject.Margins, objectLinks,
                    new MarkerInsertion(markers.Resolutions.Take(destinations).ToList(), headings));
                result.EntryPositions = GetEntryPositions(passOutline.BackLinkIds, destinations, markers.Resolutions, printed.Markers);
            }

            return result;
        }

        /// <summary>
        /// Gets the positions of the entries in a printed table of contents from the markers of their elements
        /// </summary>
        /// <param name="backLinkIds">Identifiers of the entries marked, in the order of their markers</param>
        /// <param name="firstMarker">Index of the marker of the first entry: the markers of the destinations of the links of
        /// headers and footers come first</param>
        /// <param name="resolutions">Result of the search of each fragment marked in the table of contents</param>
        /// <param name="markers">Position of each marker with an annotation in the printed table of contents</param>
        /// <returns>Position of each entry whose element was found and printed, by identifier of the entry</returns>
        internal static Dictionary<int, MarkerPosition> GetEntryPositions(IReadOnlyList<int> backLinkIds, int firstMarker,
            IReadOnlyList<FragmentResolution> resolutions, IReadOnlyDictionary<int, MarkerPosition> markers)
        {
            var result = new Dictionary<int, MarkerPosition>();

            for (var index = 0; index < backLinkIds.Count; index++)
            {
                var markerIndex = firstMarker + index;

                if (markerIndex < resolutions.Count && resolutions[markerIndex] == FragmentResolution.Marked
                    && markers.TryGetValue(markerIndex, out var position))
                {
                    result[backLinkIds[index]] = position;
                }
            }

            return result;
        }

        /// <summary>
        /// Creates the outline of a pass of the tables of contents: the printed pages and covers, and the tables of contents
        /// with the number of pages assumed for the pass
        /// </summary>
        /// <remarks>
        /// The identifiers of the entries depend only on the objects and on their headings, not on the numbers of pages: the
        /// composition finds them again in the outline of the printed objects.
        /// </remarks>
        /// <param name="loadedObjects">Loaded objects</param>
        /// <param name="printedObjects">Printed objects, in the same order, with the pages and covers printed</param>
        /// <param name="tocPageCounts">Number of pages assumed for each table of contents, by index of the object; 0 for a
        /// table of contents skipped, left out of the outline</param>
        /// <param name="pageOffset">Number added to the position of each page</param>
        /// <param name="clock">Cultures of the conversion: language of the default title</param>
        /// <returns>XML of the outline with the page numbers of the pass, and identifiers of the entries of the headings with
        /// links back (<see cref="OutlineBuilder.GetBackLinkEntries"/>), in order</returns>
        private static (string Xml, IReadOnlyList<int> BackLinkIds) CreatePassOutline(IReadOnlyList<LoadedObject> loadedObjects,
            IReadOnlyList<PrintedObject?> printedObjects, IReadOnlyDictionary<int, int> tocPageCounts, int pageOffset,
            ConversionClock clock)
        {
            var numberedObjects = new List<NumberedObject>();

            for (var index = 0; index < loadedObjects.Count; index++)
            {
                var options = loadedObjects[index].Options;

                if (loadedObjects[index].Page != null)
                {
                    numberedObjects.Add(printedObjects[index]!.ToNumberedObject());
                }
                else if (tocPageCounts[index] > 0)
                {
                    var title = GetTableOfContentsTitle(options, clock);

                    numberedObjects.Add(new NumberedObject(options, tocPageCounts[index], title,
                        OutlineBuilder.GetTableOfContentsHeadings(options, title), new Dictionary<int, MarkerPosition>()));
                }
            }

            var objectEntries = OutlineBuilder.Build(numberedObjects);
            var xml           = OutlineBuilder.CreateOutline(objectEntries, numberedObjects, pageOffset).ToXml();
            var backLinkIds   = OutlineBuilder.GetBackLinkEntries(objectEntries, numberedObjects).Select(entry => entry.Id).ToList();

            return (xml, backLinkIds);
        }

        /// <summary>
        /// Compares the numbers of pages of the tables of contents printed in a pass with the numbers assumed, with a debug
        /// message for each table of contents that changed
        /// </summary>
        /// <param name="tocIndexes">Indexes of the tables of contents among the loaded objects, in order</param>
        /// <param name="assumedCounts">Number of pages assumed in the pass, by index of the object</param>
        /// <param name="pageCounts">Number of pages printed in the pass, by index of the object</param>
        /// <returns>True if every table of contents has the number of pages assumed</returns>
        private bool ReportChangedPageCounts(IReadOnlyList<int> tocIndexes, IReadOnlyDictionary<int, int> assumedCounts,
            IReadOnlyDictionary<int, int> pageCounts)
        {
            var result = true;

            for (var position = 0; position < tocIndexes.Count; position++)
            {
                var index = tocIndexes[position];

                if (pageCounts[index] != assumedCounts[index])
                {
                    result = false;
                    OnMessage(MessageLevel.Debug, string.Format(CultureInfo.CurrentCulture, Messages.TocPagesChanged,
                        position + 1, assumedCounts[index], pageCounts[index]));
                }
            }

            return result;
        }

        /// <summary>
        /// Removes from the loaded and printed objects the tables of contents skipped because of a load error, and updates the
        /// links between the remaining objects: a table of contents is never the destination of a link
        /// </summary>
        /// <param name="loadedObjects">Loaded objects</param>
        /// <param name="printedObjects">Printed objects, in the same order, with null in the place of a table of contents
        /// skipped</param>
        internal static void RemoveSkippedTablesOfContents(List<LoadedObject> loadedObjects, List<PrintedObject?> printedObjects)
        {
            // From the end, so the indexes still to examine do not change
            for (var index = printedObjects.Count - 1; index >= 0; index--)
            {
                if (printedObjects[index] == null)
                {
                    loadedObjects.RemoveAt(index);
                    printedObjects.RemoveAt(index);

                    foreach (var printedObject in printedObjects)
                    {
                        printedObject?.Links.RemoveObject(index);
                    }
                }
            }
        }

        /// <summary>
        /// Gets the title of a table of contents
        /// </summary>
        /// <param name="options">Options of the table of contents</param>
        /// <param name="clock">Cultures of the conversion: language of the default title</param>
        /// <returns>Title of the options, or the default title in the language of the caller</returns>
        private static string GetTableOfContentsTitle(PdfObjectOptions options, ConversionClock clock)
            => TocGenerator.GetTitle(options.TableOfContentsOptions!, clock.UICulture);

        #endregion

        #region Outline

        /// <summary>
        /// Builds the outline of the printed objects and raises <see cref="OutlineCreated"/>, if it has handlers
        /// </summary>
        /// <param name="printedObjects">Printed objects, in the order of the document, with their headings and the positions
        /// of their markers</param>
        /// <param name="document">Validated options of the document: page offset</param>
        private void CreateOutline(IReadOnlyList<PrintedObject> printedObjects, PdfDocumentOptions document)
        {
            var handler = OutlineCreated;

            if (handler != null)
            {
                var numberedObjects = printedObjects.Select(printedObject => printedObject.ToNumberedObject()).ToList();
                var objectEntries   = OutlineBuilder.Build(numberedObjects);
                var outline         = OutlineBuilder.CreateOutline(objectEntries, numberedObjects, document.PageOffset);

                handler(this, new OutlineCreatedEventArgs(outline));
            }
        }

        #endregion

        #endregion
    }
}
