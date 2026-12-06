using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf
{
    // Phases of the headers and footers of the conversion: loading and measure of their documents, with the margins of the
    // objects, scan of their links, and printing of their strips with the variables of the pages. The XML documentation of
    // the class is in PdfConverter.cs, so the public documentation has a single summary.
    public sealed partial class PdfConverter
    {
        #region Methods

        #region Headers and footers

        /// <summary>
        /// Loads and measures the documents of the headers and footers of the loaded objects, at most
        /// <see cref="PdfDocumentOptions.LoadConcurrency"/> at the same time, each HTML document in its own tab and all the text
        /// models in a single tab (<see cref="TemplateTab"/>), which stay open until the strips are printed, and calculates the
        /// margins of each object; the objects whose documents have the same key
        /// (<see cref="HeaderFooterKey"/>) share a single document, loaded once; the phase is reported only if at least one
        /// object has a document to load, with the number of distinct documents
        /// </summary>
        /// <param name="context">Browser context of the conversion</param>
        /// <param name="document">Validated options of the document</param>
        /// <param name="loadedObjects">Loaded objects, at least one, which receive the documents and their margins</param>
        /// <param name="clock">Date, time and culture of the conversion</param>
        /// <param name="cancellationToken">Cancels the loading</param>
        /// <returns>Task completed when the documents are loaded</returns>
        /// <exception cref="ConversionException">A document could not be loaded (<see cref="ConversionError.LoadFailed"/>), or
        /// the margins of an object leave no space for its content (<see cref="ConversionError.PrintFailed"/>)</exception>
        /// <remarks>
        /// The text model of each document is generated with the values of the variables known before the printing, so two
        /// objects share it only if they have the same known values in it. A shared document is loaded with the description of
        /// its first object in the messages; skipped because of a load error, it is missing for all its objects, with a single
        /// warning. The distinct documents are loaded together (<see cref="OrderedLoader"/>), with messages, progress and the
        /// error that stops the conversion in the order of their first objects, header before footer. The margins of each
        /// object depend on the spacing and on the line of its own header and footer.
        /// </remarks>
        private async Task LoadHeadersAndFootersAsync(IBrowserContext context, PdfDocumentOptions document,
            IReadOnlyList<LoadedObject> loadedObjects, ConversionClock clock, CancellationToken cancellationToken)
        {
            if (loadedObjects.Any(loadedObject => CountHeaderFooterDocuments(loadedObject.Options) > 0))
            {
                var keys      = await CreateHeaderFooterKeysAsync(document, loadedObjects, clock, cancellationToken)
                    .ConfigureAwait(false);
                var toLoad    = new List<(HeaderFooterKey Key, string Description)>();
                var documents = new Dictionary<HeaderFooterKey, HeaderFooterDocument?>();

                // Distinct documents in the order of their first object, header before footer
                for (var index = 0; index < loadedObjects.Count; index++)
                {
                    foreach (var key in new[] { keys[index].Header, keys[index].Footer })
                    {
                        if (key != null && !documents.ContainsKey(key))
                        {
                            documents.Add(key, null);
                            toLoad.Add((key, loadedObjects[index].Options.Description));
                        }
                    }
                }

                OnPhaseChanged(ConversionPhase.LoadingHeadersAndFooters, toLoad.Count);

                // The text models share a single tab, opened by the first of them and closed after their printing
                var templates = new TemplateTab(context, document);
                var loaded    = await OrderedLoader.LoadAsync(toLoad, document.LoadConcurrency,
                    (item, report, token) => HeaderFooterRenderer.LoadAsync(context, document, templates, item.Key,
                        item.Description, report, token),
                    (index, headerFooter) => OnProgressChanged(ConversionPhase.LoadingHeadersAndFooters, index + 1, toLoad.Count),
                    OnMessage, cancellationToken).ConfigureAwait(false);

                for (var index = 0; index < toLoad.Count; index++)
                {
                    documents[toLoad[index].Key] = loaded[index];
                }

                for (var index = 0; index < loadedObjects.Count; index++)
                {
                    var loadedObject = loadedObjects[index];
                    var options      = loadedObject.Options;

                    loadedObject.Header  = keys[index].Header != null ? documents[keys[index].Header!] : null;
                    loadedObject.Footer  = keys[index].Footer != null ? documents[keys[index].Footer!] : null;
                    loadedObject.Margins = EffectiveMargins.Calculate(document, loadedObject.Header?.GetExtent(options.Header) ?? 0,
                        loadedObject.Footer?.GetExtent(options.Footer) ?? 0, options.Description, OnMessage);
                }
            }
        }

        /// <summary>
        /// Creates the keys of the documents of the header and footer of each loaded object, with the values of the variables
        /// known before the printing
        /// </summary>
        /// <param name="document">Validated options of the document</param>
        /// <param name="loadedObjects">Loaded objects, at least one</param>
        /// <param name="clock">Date, time and culture of the conversion</param>
        /// <param name="cancellationToken">Cancels the reading of titles and headings</param>
        /// <returns>For each object, in order, the keys of its header and footer; null for a header or footer without
        /// document</returns>
        /// <exception cref="OperationCanceledException">The reading was cancelled</exception>
        /// <remarks>
        /// The title of each object is the title of its loaded page, which the browser writes in its PDF, or the title of a
        /// table of contents; each section variable is measured with the longest title of its level among the headings of the
        /// object, for a table of contents its title.
        /// </remarks>
        private static async Task<IReadOnlyList<(HeaderFooterKey? Header, HeaderFooterKey? Footer)>> CreateHeaderFooterKeysAsync(
            PdfDocumentOptions document, IReadOnlyList<LoadedObject> loadedObjects, ConversionClock clock,
            CancellationToken cancellationToken)
        {
            var result = new List<(HeaderFooterKey? Header, HeaderFooterKey? Footer)>();

            // The title of the document is unknown only if the title of the first object cannot be read
            var firstTitle    = await GetObjectTitleAsync(loadedObjects[0], clock, cancellationToken).ConfigureAwait(false);
            var documentTitle = firstTitle != null ? PdfComposer.GetDocumentTitle(document.Title, firstTitle) : null;

            foreach (var loadedObject in loadedObjects)
            {
                var              options = loadedObject.Options;
                HeaderFooterKey? header  = null;
                HeaderFooterKey? footer  = null;

                if (CountHeaderFooterDocuments(options) > 0)
                {
                    var title       = await GetObjectTitleAsync(loadedObject, clock, cancellationToken).ConfigureAwait(false);
                    var knownValues = PageVariables.CalculateKnownValues(options, title, documentTitle, clock.Now, clock.Culture);
                    var sections    = await ReadSectionMeasuresAsync(loadedObject, clock, cancellationToken).ConfigureAwait(false);

                    if (sections != null)
                    {
                        PageVariables.AddSections(knownValues, sections);
                    }

                    if (HeaderFooterRenderer.HasDocument(options, options.Header))
                    {
                        header = HeaderFooterRenderer.CreateKey(options, HeaderFooterPosition.Header, knownValues);
                    }

                    if (HeaderFooterRenderer.HasDocument(options, options.Footer))
                    {
                        footer = HeaderFooterRenderer.CreateKey(options, HeaderFooterPosition.Footer, knownValues);
                    }
                }

                result.Add((header, footer));
            }

            return result;
        }

        /// <summary>
        /// Counts the documents of the header and footer of an object to load
        /// </summary>
        /// <param name="pageObject">Object</param>
        /// <returns>Number of documents, from 0 to 2</returns>
        private static int CountHeaderFooterDocuments(PdfObjectOptions pageObject)
            => (HeaderFooterRenderer.HasDocument(pageObject, pageObject.Header) ? 1 : 0)
                + (HeaderFooterRenderer.HasDocument(pageObject, pageObject.Footer) ? 1 : 0);

        /// <summary>
        /// Gets the values with which the section variables of the text header and footer of a loaded object are measured:
        /// the longest title of each level among the headings of the object, read without markers, because the pages of the
        /// headings are known only after the printing
        /// </summary>
        /// <param name="loadedObject">Loaded object</param>
        /// <param name="clock">Cultures of the conversion: language of the default title of a table of contents</param>
        /// <param name="cancellationToken">Cancels the reading</param>
        /// <returns>Longest title of each level; for a table of contents its title as section; empty titles for an object
        /// without headings in the outline, whose sections are always empty; null if the text header and footer have no section
        /// variables, or the headings could not be read: the variables are then measured with their names</returns>
        /// <exception cref="OperationCanceledException">The reading was cancelled</exception>
        private static async Task<PageSections?> ReadSectionMeasuresAsync(LoadedObject loadedObject, ConversionClock clock,
            CancellationToken cancellationToken)
        {
            PageSections? result  = null;
            var           options = loadedObject.Options;

            if (HeaderFooterTemplate.ContainsAnyVariable(options.Header, PageVariables.SectionNames)
                || HeaderFooterTemplate.ContainsAnyVariable(options.Footer, PageVariables.SectionNames))
            {
                IReadOnlyList<OutlineHeading>? headings = Array.Empty<OutlineHeading>();

                // The headings of an object without headings in the outline are not read: its sections are always empty; the
                // only heading of a table of contents is its title
                if (loadedObject.Page == null)
                {
                    headings = OutlineBuilder.GetTableOfContentsHeadings(options, GetTableOfContentsTitle(options, clock));
                }
                else if (OutlineBuilder.HasHeadings(options))
                {
                    headings = await ElementLocator.ReadHeadingsAsync(loadedObject.Page, cancellationToken).ConfigureAwait(false);
                }

                if (headings != null)
                {
                    result = OutlineBuilder.GetLongestTitles(options, headings);
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the title of a loaded object known before the printing: the title of its page, which the browser writes in its
        /// PDF, or the title of a table of contents
        /// </summary>
        /// <param name="loadedObject">Loaded object</param>
        /// <param name="clock">Cultures of the conversion: language of the default title of a table of contents</param>
        /// <param name="cancellationToken">Cancels the reading</param>
        /// <returns>Title of the object, empty if the page has none; null if the title of the page could not be read</returns>
        /// <exception cref="OperationCanceledException">The reading was cancelled</exception>
        private static async Task<string?> GetObjectTitleAsync(LoadedObject loadedObject, ConversionClock clock,
            CancellationToken cancellationToken)
        {
            string? result;

            if (loadedObject.Page != null)
            {
                result = await ReadTitleAsync(loadedObject.Page, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                result = GetTableOfContentsTitle(loadedObject.Options, clock);
            }

            return result;
        }

        /// <summary>
        /// Reads the title of a loaded page, which the browser writes in the PDF of the page
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="cancellationToken">Cancels the reading</param>
        /// <returns>Title of the page, empty if it has none; null if it could not be read</returns>
        /// <exception cref="OperationCanceledException">The reading was cancelled</exception>
        private static async Task<string?> ReadTitleAsync(IPage page, CancellationToken cancellationToken)
        {
            string? result = null;

            try
            {
                result = await page.GetTitleAsync().WithCancellationAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                // The title stays unknown: the text headers and footers are measured with the names of the title variables, and
                // a longer title is clipped with a warning
            }

            return result;
        }

        /// <summary>
        /// Finds the URLs and the links of the HTML documents of the header and footer of a loaded object; the text template
        /// has no links and is not examined; a document shared by several objects is scanned once
        /// </summary>
        /// <param name="loadedObject">Loaded object, with the documents of its header and footer</param>
        /// <param name="scannedDocuments">Documents already scanned, with their URLs and links; receives the documents scanned
        /// now</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>URLs and links of the documents, header first; empty without HTML documents</returns>
        /// <exception cref="OperationCanceledException">The operation was cancelled</exception>
        private async Task<IReadOnlyList<ScannedObject>> ScanHeadersFootersAsync(LoadedObject loadedObject,
            Dictionary<HeaderFooterDocument, ScannedObject> scannedDocuments, CancellationToken cancellationToken)
        {
            var result = new List<ScannedObject>();

            foreach (var headerFooter in new[] { loadedObject.Header, loadedObject.Footer })
            {
                if (headerFooter != null && !headerFooter.Key.IsTemplate)
                {
                    if (!scannedDocuments.TryGetValue(headerFooter, out var scanned))
                    {
                        var source = headerFooter.Key.Source;

                        scanned = await LinkScanner.ScanAsync(headerFooter.Page, PageLoader.GetDocumentUrl(source),
                            source.ToString(), OnMessage, cancellationToken).ConfigureAwait(false);
                        scannedDocuments.Add(headerFooter, scanned);
                    }

                    result.Add(scanned);
                }
            }

            return result;
        }

        /// <summary>
        /// Calculates the variables of the pages of the printed objects, sections included, and prints the strips of the loaded
        /// documents of their headers and footers, once for each document with the pages of all the objects that share it,
        /// closing the tab of each HTML document after its printing and the tab of the text models after the printing of all
        /// of them; the phase is reported only if at least one document is loaded, with the number of distinct documents
        /// </summary>
        /// <param name="loadedObjects">Loaded objects, with the documents of their headers and footers</param>
        /// <param name="printedObjects">Printed objects, in the same order, which receive the strips</param>
        /// <param name="document">Validated options of the document</param>
        /// <param name="clock">Date, time and culture of the conversion</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>Task completed when the strips are printed</returns>
        /// <exception cref="ConversionException">The strips could not be printed (<see cref="ConversionError.PrintFailed"/>)</exception>
        private async Task PrintHeadersAndFootersAsync(IReadOnlyList<LoadedObject> loadedObjects,
            IReadOnlyList<PrintedObject> printedObjects, PdfDocumentOptions document, ConversionClock clock,
            CancellationToken cancellationToken)
        {
            var sharedDocuments = GroupObjectsByDocument(loadedObjects);

            if (sharedDocuments.Count > 0)
            {
                OnPhaseChanged(ConversionPhase.PrintingHeadersAndFooters, sharedDocuments.Count);

                // The numbering counts the pages of every printed object, covers and objects without headers included; the
                // sections come from the outline of the printed objects
                var numberedObjects = printedObjects.Select(printedObject => printedObject.ToNumberedObject()).ToList();
                var sections        = OutlineBuilder.CalculateSections(OutlineBuilder.Build(numberedObjects), numberedObjects);
                var values          = PageVariables.Calculate(numberedObjects, sections, document.Title, document.PageOffset,
                    clock.Now, clock.Culture);

                for (var documentIndex = 0; documentIndex < sharedDocuments.Count; documentIndex++)
                {
                    var (headerFooter, objectIndexes) = sharedDocuments[documentIndex];
                    var isHeader     = headerFooter.Position == HeaderFooterPosition.Header;
                    var stripObjects = objectIndexes
                        .Select(index => new StripObject(
                            HeaderFooterRenderer.GetOptions(loadedObjects[index].Options, headerFooter.Position), values[index],
                            loadedObjects[index].Options.Description))
                        .ToList();

                    var strips = await HeaderFooterRenderer.PrintAsync(headerFooter, document, stripObjects, OnMessage,
                        cancellationToken).ConfigureAwait(false);

                    if (headerFooter.Templates == null)
                    {
                        await PageLoader.CloseAsync(headerFooter.Page).ConfigureAwait(false);
                    }

                    for (var stripIndex = 0; stripIndex < objectIndexes.Count; stripIndex++)
                    {
                        var printedObject = printedObjects[objectIndexes[stripIndex]];

                        if (isHeader)
                        {
                            printedObject.Header = strips[stripIndex];
                        }
                        else
                        {
                            printedObject.Footer = strips[stripIndex];
                        }
                    }

                    OnProgressChanged(ConversionPhase.PrintingHeadersAndFooters, documentIndex + 1, sharedDocuments.Count);
                }

                // All the variants of the conversion share the same tab of the text models
                var templates = sharedDocuments.Select(shared => shared.Document.Templates).FirstOrDefault(tab => tab != null);

                if (templates != null)
                {
                    await templates.CloseAsync().ConfigureAwait(false);
                }
            }
        }

        /// <summary>
        /// Groups the loaded objects by the documents of their headers and footers
        /// </summary>
        /// <param name="loadedObjects">Loaded objects, with the documents of their headers and footers</param>
        /// <returns>Distinct documents in the order of their first object, header before footer, each with the indexes of
        /// its objects in order</returns>
        private static IReadOnlyList<(HeaderFooterDocument Document, List<int> ObjectIndexes)> GroupObjectsByDocument(
            IReadOnlyList<LoadedObject> loadedObjects)
        {
            var result  = new List<(HeaderFooterDocument Document, List<int> ObjectIndexes)>();
            var indexes = new Dictionary<HeaderFooterDocument, List<int>>();

            for (var index = 0; index < loadedObjects.Count; index++)
            {
                foreach (var headerFooter in new[] { loadedObjects[index].Header, loadedObjects[index].Footer })
                {
                    if (headerFooter != null)
                    {
                        if (!indexes.TryGetValue(headerFooter, out var objectIndexes))
                        {
                            objectIndexes = new List<int>();
                            indexes.Add(headerFooter, objectIndexes);
                            result.Add((headerFooter, objectIndexes));
                        }

                        objectIndexes.Add(index);
                    }
                }
            }

            return result;
        }

        #endregion

        #endregion
    }
}
