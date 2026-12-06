using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Resources;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using OptionsDocument = OSKHtmlToPdf.Options.PdfDocumentOptions;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Composes the final PDF from the PDFs printed by the browser for the objects of the document: imports their pages in
    /// order into a new document, once for each copy, draws the strips of headers and footers over them
    /// (<see cref="StripOverlay"/>), rewrites their internal links and the links between objects (<see cref="AnnotationRewriter"/>),
    /// rewrites the links of the tables of contents and adds the links back from the headings (<see cref="OutlineLinks"/>),
    /// applies the link options of the objects, writes the bookmarks (<see cref="BookmarkWriter"/>), title and creator, shows
    /// the pages in shades of gray if requested (<see cref="GrayscaleOverlay"/>), compresses the streams and saves the result
    /// in memory
    /// </summary>
    /// <remarks>
    /// The composition runs for every document, also with a single object, so that metadata and compression are always the
    /// same. The save options of PDFsharp never compress: the streams are compressed by <see cref="ZlibCompressor"/>. The
    /// outline of the bookmarks and of the links of the tables of contents is built from the headings of the printed objects
    /// with <see cref="OutlineBuilder"/>: the same outline of the conversion, with the same identifiers.
    /// </remarks>
    internal static class PdfComposer
    {
        #region Constants

        /// <summary>
        /// Name of the product in the creator of the documents
        /// </summary>
        internal const string PRODUCTNAME = "OSKHtmlToPdf";

        /// <summary>
        /// Separator of the build metadata in the informational version, e.g. "0.1.0+3f2a1b4"
        /// </summary>
        private const char BUILDMETADATASEPARATOR = '+';

        #endregion

        #region Properties

        /// <summary>
        /// Creator written in the documents: product name and version of the library, e.g. "OSKHtmlToPdf 0.1.0"
        /// </summary>
        internal static string Creator { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Reads the version of the library for the creator
        /// </summary>
        static PdfComposer()
        {
            Creator = PRODUCTNAME + " " + GetLibraryVersion();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Composes the document
        /// </summary>
        /// <param name="objects">Printed objects, in the order of the document; at least one</param>
        /// <param name="document">Options of the document: page size, title, compression, copies, collation, grayscale and
        /// bookmarks</param>
        /// <param name="report">Receives the diagnostic messages of the composition</param>
        /// <returns>Content of the composed PDF</returns>
        /// <exception cref="ArgumentException"><paramref name="objects"/> is empty</exception>
        /// <exception cref="Exception">A PDF cannot be read, or the result cannot be written (exceptions of PDFsharp)</exception>
        public static byte[] Compose(IReadOnlyList<PrintedObject> objects, OptionsDocument document, Action<MessageLevel, string> report)
        {
            if (objects.Count == 0)
            {
                throw new ArgumentException(null, nameof(objects));
            }

            byte[] result;
            var    sources = new List<PdfDocument>();

            try
            {
                foreach (var printed in objects)
                {
                    sources.Add(OpenForImport(printed.Pdf));
                }

                var destinations  = ReadDestinations(objects, sources, report);
                var objectEntries = OutlineBuilder.Build(objects.Select(printed => printed.ToNumberedObject()).ToList());

                using (var composed = new PdfDocument())
                {
                    var importedPages = ImportPages(composed, sources, objects, destinations, objectEntries, document);

                    if (document.Outline && document.OutlineDepth > 0)
                    {
                        BookmarkWriter.Write(composed, objectEntries, document.OutlineDepth, objects, importedPages[0]);
                    }

                    WriteInformation(composed, document.Title, objects[0].Summary.Title);

                    if (document.Grayscale)
                    {
                        GrayscaleOverlay.Apply(composed);
                    }

                    if (document.Compression)
                    {
                        ZlibCompressor.CompressStreams(composed);
                    }

                    result = Save(composed);
                }
            }
            finally
            {
                foreach (var source in sources)
                {
                    source.Dispose();
                }
            }

            return result;
        }

        /// <summary>
        /// Opens a printed PDF to import its pages
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Document opened in import mode, to dispose</returns>
        private static PdfDocument OpenForImport(byte[] pdf)
        {
            PdfDocument result;

            using (var stream = new MemoryStream(pdf, false))
            {
                // PDFsharp reads the whole stream while opening: it can be closed right after
                result = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
            }

            return result;
        }

        /// <summary>
        /// Reads once the values of a PDF printed by the browser needed before the composition: number of pages, title and
        /// positions of the markers of the object
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <param name="objectIndex">Index of the object in the document, written in the URIs of its markers</param>
        /// <returns>Number of pages, title written by the browser (the title of the page, empty if the page has none) and
        /// position of each marker with an annotation</returns>
        /// <exception cref="Exception">The PDF cannot be read (exceptions of PDFsharp)</exception>
        public static PrintedSummary ReadPrinted(byte[] pdf, int objectIndex)
        {
            PrintedSummary result;

            using (var source = OpenForImport(pdf))
            {
                result = new PrintedSummary(source.PageCount, source.Info.Title, ElementLocator.ReadMarkers(source, objectIndex));
            }

            return result;
        }

        /// <summary>
        /// Gets the order of the pages in the composed document. With collation the whole sequence of the pages is repeated
        /// for each copy (1-2-3, 1-2-3); without, each page is repeated for each copy before the next one (1-1, 2-2, 3-3)
        /// </summary>
        /// <param name="pageCounts">Number of pages of each object, in the order of the document</param>
        /// <param name="copies">Number of copies, at least 1</param>
        /// <param name="collate">True to collate the copies</param>
        /// <returns>Copy (from 0), index of the object and index of the page in the object of each page of the composed
        /// document, in order</returns>
        internal static List<(int Copy, int ObjectIndex, int PageIndex)> GetPageOrder(IReadOnlyList<int> pageCounts, int copies,
            bool collate)
        {
            var pages       = pageCounts
                .SelectMany((pageCount, objectIndex) => Enumerable.Range(0, pageCount).Select(pageIndex => (objectIndex, pageIndex)))
                .ToList();
            var copyIndexes = Enumerable.Range(0, copies).ToList();
            var result      = collate
                ? copyIndexes.SelectMany(copy => pages.Select(page => (copy, page.objectIndex, page.pageIndex)))
                : pages.SelectMany(page => copyIndexes.Select(copy => (copy, page.objectIndex, page.pageIndex)));

            return result.ToList();
        }

        /// <summary>
        /// Gets the position of the destinations of every object from the markers read from its printed PDF; a destination
        /// that does not exist or is not printed (hidden element) leads to the start of the object, with a diagnostic message
        /// </summary>
        /// <remarks>
        /// The ordinate of a destination is the top of its marker raised by the top margin of its object, up to the top of the
        /// page (<see cref="AnnotationRewriter.GetViewTop"/>). The margin is the one with which the object was printed, grown
        /// for its header.
        /// </remarks>
        /// <param name="objects">Printed objects, with the positions of their markers</param>
        /// <param name="sources">Printed PDFs of the objects, opened in import mode</param>
        /// <param name="report">Receives the diagnostic messages</param>
        /// <returns>For each object, the position of each of its destinations: index of the page in the object and ordinate
        /// shown at the top of the window; null for the start of the object</returns>
        private static List<(int PageIndex, double Top)?[]> ReadDestinations(IReadOnlyList<PrintedObject> objects,
            IReadOnlyList<PdfDocument> sources, Action<MessageLevel, string> report)
        {
            var result = new List<(int PageIndex, double Top)?[]>();

            for (var objectIndex = 0; objectIndex < objects.Count; objectIndex++)
            {
                var printed   = objects[objectIndex];
                var topMargin = printed.Margins.Top.ToPoints();
                var fragments = printed.Links.Destinations;
                var positions = new (int PageIndex, double Top)?[fragments.Count];
                var markers   = printed.Summary.Markers;

                for (var index = 0; index < fragments.Count; index++)
                {
                    var resolution = index < printed.Resolutions.Count ? printed.Resolutions[index] : FragmentResolution.Missing;

                    if (resolution == FragmentResolution.Marked && markers.TryGetValue(index, out var position))
                    {
                        var pageTop = AnnotationRewriter.GetPageTop(sources[objectIndex].Pages[position.PageIndex]);

                        positions[index] = (position.PageIndex, AnnotationRewriter.GetViewTop(position.Top, topMargin, pageTop));
                    }
                    else if (resolution != FragmentResolution.DocumentTop)
                    {
                        report(MessageLevel.Debug, string.Format(CultureInfo.CurrentCulture, Messages.LinkDestinationMissing,
                            fragments[index], printed.Options.Description));
                    }
                }

                result.Add(positions);
            }

            return result;
        }

        /// <summary>
        /// Imports the pages of the sources in the order of the copies, draws the strips of headers and footers over them and
        /// rewrites their links (<see cref="RewriteLinks"/>); the version of the result is the highest of the sources
        /// </summary>
        /// <param name="composed">Document that receives the pages</param>
        /// <param name="sources">Documents opened in import mode</param>
        /// <param name="objects">Printed objects, with their options and links</param>
        /// <param name="destinations">Position of the destinations of every object (<see cref="ReadDestinations"/>)</param>
        /// <param name="objectEntries">Entries of the outline of the objects, in the same order (<see cref="OutlineBuilder.Build"/>)</param>
        /// <param name="document">Options of the document: page size, copies and collation</param>
        /// <returns>For each copy, the pages of each object in the composed document, in the order of the pages of the
        /// object</returns>
        private static List<PdfPage>[][] ImportPages(PdfDocument composed, IReadOnlyList<PdfDocument> sources, IReadOnlyList<PrintedObject> objects,
            IReadOnlyList<IReadOnlyList<(int PageIndex, double Top)?>> destinations, IReadOnlyList<OutlineEntry> objectEntries,
            OptionsDocument document)
        {
            var copies = document.Copies;

            // Pages imported for each copy and each object, in the order of the pages of the object
            var importedPages   = Enumerable.Range(0, copies)
                .Select(copy => sources.Select(source => new List<PdfPage>()).ToArray())
                .ToArray();
            var annotationPages = new Dictionary<PdfReference, PdfPage>();
            var pageOrder       = GetPageOrder(sources.Select(source => source.PageCount).ToList(), copies, document.Collate);

            foreach (var source in sources)
            {
                composed.Version = Math.Max(composed.Version, source.Version);
            }

            // Every page gets its own annotations right after the import, before any destination is rewritten; the position
            // markers are no longer needed
            foreach (var (copy, objectIndex, pageIndex) in pageOrder)
            {
                var page = composed.AddPage(sources[objectIndex].Pages[pageIndex]);

                AnnotationRewriter.DetachSharedAnnotations(composed, page, annotationPages);
                AnnotationRewriter.RemoveMarkers(page);
                importedPages[copy][objectIndex].Add(page);
            }

            // The strips come before the links, so their links will follow the rules of the links of the objects
            StripOverlay.Apply(objects, importedPages, document);
            RewriteLinks(composed, sources, objects, destinations, objectEntries, importedPages);

            return importedPages;
        }

        /// <summary>
        /// Rewrites the links of the imported pages, copy by copy: internal links, links between objects and links of the
        /// tables of contents become explicit destinations to the pages of the same copy, the headings with links back get
        /// their links to the first table of contents, and the links disabled by the options of each object are removed
        /// </summary>
        /// <param name="composed">Composed document that owns the pages</param>
        /// <param name="sources">Printed PDFs of the objects, opened in import mode</param>
        /// <param name="objects">Printed objects, with their options and links</param>
        /// <param name="destinations">Position of the destinations of every object (<see cref="ReadDestinations"/>)</param>
        /// <param name="objectEntries">Entries of the outline of the objects, in the same order</param>
        /// <param name="importedPages">For each copy, the pages of each object in the composed document</param>
        private static void RewriteLinks(PdfDocument composed, IReadOnlyList<PdfDocument> sources, IReadOnlyList<PrintedObject> objects,
            IReadOnlyList<IReadOnlyList<(int PageIndex, double Top)?>> destinations, IReadOnlyList<OutlineEntry> objectEntries,
            IReadOnlyList<IReadOnlyList<PdfPage>[]> importedPages)
        {
            var entries  = OutlineBuilder.IndexEntries(objectEntries);
            var tocIndex = OutlineLinks.FindFirstTableOfContents(objects);

            // The filters come last, because the rewritten links and the links back are internal links
            foreach (var copyPages in importedPages)
            {
                for (var objectIndex = 0; objectIndex < sources.Count; objectIndex++)
                {
                    var objectPages = copyPages[objectIndex];
                    var options     = objects[objectIndex].Options;

                    AnnotationRewriter.RewriteNamedDestinations(composed, sources[objectIndex], objectPages, options.Web.Zoom);
                    AnnotationRewriter.RewriteObjectLinks(composed, objectPages, objects[objectIndex].Links, copyPages, destinations);

                    if (options.Kind == PdfObjectKind.TableOfContents)
                    {
                        OutlineLinks.RewriteTableOfContentsLinks(composed, objectPages, entries, objects, copyPages);
                    }

                    if (tocIndex.HasValue && OutlineBuilder.HasBackLinks(options))
                    {
                        OutlineLinks.AddBackLinks(composed, objectEntries[objectIndex], objects[objectIndex], objectPages,
                            objects[tocIndex.Value], copyPages[tocIndex.Value]);
                    }

                    AnnotationRewriter.FilterLinks(objectPages, options.InternalLinks, options.ExternalLinks);
                }
            }
        }

        /// <summary>
        /// Writes title and creator in the document information; the producer and the creation date are the ones written by
        /// PDFsharp
        /// </summary>
        /// <param name="composed">Composed document</param>
        /// <param name="title">Title of the options; null or empty to use the title of the first printed object</param>
        /// <param name="firstObjectTitle">Title written by the browser in the PDF of the first printed object (the title of the
        /// page); empty if the page has none</param>
        private static void WriteInformation(PdfDocument composed, string? title, string firstObjectTitle)
        {
            var documentTitle = GetDocumentTitle(title, firstObjectTitle);

            if (!string.IsNullOrEmpty(documentTitle))
            {
                composed.Info.Title = documentTitle;
            }

            composed.Info.Creator = Creator;
        }

        /// <summary>
        /// Gets the title of the document: the title of the options or, if it is null or empty, the title of the first printed
        /// object; the only rule for the information of the PDF and for the variable <c>[doctitle]</c> of headers and footers
        /// </summary>
        /// <param name="title">Title of the options</param>
        /// <param name="firstObjectTitle">Title written by the browser in the PDF of the first printed object (the title of the
        /// page); empty if the page has none</param>
        /// <returns>Title of the document; empty if there is none</returns>
        internal static string GetDocumentTitle(string? title, string firstObjectTitle)
            // string.IsNullOrEmpty has no nullable annotations on netstandard2.0: title is not null in the second branch
            => string.IsNullOrEmpty(title) ? firstObjectTitle : title!;

        /// <summary>
        /// Saves the document in memory with the compression of PDFsharp disabled
        /// </summary>
        /// <param name="composed">Composed document</param>
        /// <returns>Content of the PDF</returns>
        private static byte[] Save(PdfDocument composed)
        {
            byte[] result;

            composed.Options.CompressContentStreams = false;
            composed.Options.NoCompression          = false;

            using (var output = new MemoryStream())
            {
                composed.Save(output, false);
                result = output.ToArray();
            }

            return result;
        }

        /// <summary>
        /// Gets the version of the library without the build metadata, e.g. "0.1.0" or "0.2.0-beta1"
        /// </summary>
        /// <returns>Version of the library</returns>
        private static string GetLibraryVersion()
        {
            var assembly  = typeof(PdfComposer).Assembly;
            var version   = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString()
                ?? string.Empty;
            var separator = version.IndexOf(BUILDMETADATASEPARATOR);

            return separator >= 0 ? version.Substring(0, separator) : version;
        }

        #endregion
    }
}
