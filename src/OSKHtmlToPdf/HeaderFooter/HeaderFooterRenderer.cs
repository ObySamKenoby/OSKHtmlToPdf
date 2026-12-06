using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Loads, measures and prints the documents of the headers and footers of the objects: each document is loaded once for
    /// all the objects with the same key (<see cref="HeaderFooterKey"/>), an HTML document in its own tab and a text model in
    /// the tab of the text models of the conversion (<see cref="TemplateTab"/>), with a viewport as wide as the strip,
    /// so it is laid out on screen as in printing; after the printing of the objects its content is replicated once for each
    /// page of those objects with the values of the variables, and the copies are printed as strips, one for each page, in
    /// blocks of at most <see cref="MAXIMUMSTRIPSPERPRINT"/> strips with a PDF each
    /// </summary>
    /// <remarks>
    /// The text headers are loaded as the HTML document of <see cref="HeaderFooterTemplate"/>, without base location, with zoom
    /// 1, without background, without user style sheet and without JavaScript delay: the text does not depend on the
    /// rendering options of the object. The text model is measured with the values known before the printing (the sections
    /// with the longest title of their level), and with the names of the other variables (page numbers, and sections whose
    /// headings could not be read). The HTML documents inherit from the object JavaScript,
    /// JavaScript delay, console messages, load error handling, background, media type and zoom; the scripts to run, the window
    /// status and the user style sheet are tied to the content of the page and are not applied. Measure and replication are
    /// made by the script <c>HeaderFooter.js</c>, embedded resource of the assembly, which passes no callback to the DOM and so
    /// works also with the JavaScript of the page disabled. The scripts of the document do not run again for the copies, and
    /// its load event is not repeated.
    /// </remarks>
    internal static class HeaderFooterRenderer
    {
        #region Constants

        /// <summary>
        /// Name of the embedded resource of the script of the headers and footers
        /// </summary>
        private const string SCRIPTRESOURCE = "OSKHtmlToPdf.HeaderFooter.HeaderFooter.js";

        /// <summary>
        /// Operation of the script that measures the height of the content of the body
        /// </summary>
        private const string MEASUREOPERATION = "measure";

        /// <summary>
        /// Operation of the script that replicates the content of the body for each page
        /// </summary>
        private const string REPLICATEOPERATION = "replicate";

        /// <summary>
        /// Settings of the replication: height of each copy, side of alignment, values of each page
        /// </summary>
        private const string HEIGHTSETTING = "height";
        private const string ALIGNSETTING  = "align";
        private const string VALUESSETTING = "values";

        /// <summary>
        /// Side of alignment of the copies of a header, against the content below
        /// </summary>
        private const string BOTTOMALIGN = "bottom";

        /// <summary>
        /// Side of alignment of the copies of a footer, against the content above
        /// </summary>
        private const string TOPALIGN = "top";

        /// <summary>
        /// Excess of height of a copy over the strip, in CSS pixels, below which the copy is not considered clipped: the
        /// layout of the browser has a precision of 1/64 of pixel
        /// </summary>
        private const double CLIPTOLERANCE = 0.5;

        /// <summary>
        /// Separators of the page ranges in the messages
        /// </summary>
        private const string PAGERANGESEPARATOR = "-";
        private const string PAGELISTSEPARATOR  = ", ";

        /// <summary>
        /// Points in a CSS pixel (1/96 of an inch)
        /// </summary>
        private const double POINTSPERPIXEL = 0.75;

        /// <summary>
        /// Thickness of the line between strip and content, in points: 1 CSS pixel
        /// </summary>
        internal const double LINETHICKNESS = POINTSPERPIXEL;

        /// <summary>
        /// Minimum width of the viewport, in CSS pixels
        /// </summary>
        private const int MINIMUMVIEWPORTWIDTH = 1;

        /// <summary>
        /// Maximum number of strips printed in a single PDF: the time of a printing grows faster than its pages, because the
        /// browser lays out the whole document at every printing (V1 of the plan of interventions 007 and 008); an object
        /// with more pages is printed in several blocks (intervento 015)
        /// </summary>
        internal const int MAXIMUMSTRIPSPERPRINT = 500;

        #endregion

        #region Properties

        /// <summary>
        /// Script of the headers and footers: a function of the name of the operation
        /// </summary>
        private static string Script { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Reads the script of the headers and footers from the resources of the assembly
        /// </summary>
        static HeaderFooterRenderer()
        {
            Script = ReadScript();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Tells whether a header or footer of an object has a document to load: the object is not a cover and the header is
        /// active, with texts, line or HTML document
        /// </summary>
        /// <param name="pageObject">Object</param>
        /// <param name="options">Header or footer of the object</param>
        /// <returns>True if the document is loaded</returns>
        public static bool HasDocument(PdfObjectOptions pageObject, HeaderFooterOptions options)
            => pageObject.Kind != PdfObjectKind.Cover && options.IsActive;

        /// <summary>
        /// Creates the key of the document of a header or footer of an object: its source, the HTML generated from the text
        /// model or the HTML document of the object, and the options derived from the object
        /// </summary>
        /// <param name="pageObject">Object of the header or footer</param>
        /// <param name="position">Header or footer</param>
        /// <param name="knownValues">Values of the variables and of the replacements of the object known before the printing,
        /// with which the text model is generated; the HTML documents do not use them</param>
        /// <returns>New key</returns>
        public static HeaderFooterKey CreateKey(PdfObjectOptions pageObject, HeaderFooterPosition position,
            IReadOnlyDictionary<string, string> knownValues)
        {
            var options    = GetOptions(pageObject, position);
            var isTemplate = options.Html == null;
            var source     = options.Html
                ?? HtmlSource.FromHtml(HeaderFooterTemplate.Create(options, position, pageObject.Replacements.Keys, knownValues));

            return new HeaderFooterKey(position, isTemplate, source, CreateLoadOptions(pageObject, options),
                CreateWebOptions(pageObject, options), CreateRequestOptions(pageObject, options));
        }

        /// <summary>
        /// Loads the document of a header or footer and measures the height of its content: an HTML document in a new tab, a
        /// text model as a variant of the tab of the text models of the conversion
        /// </summary>
        /// <param name="context">Browser context of the conversion, closed by the caller</param>
        /// <param name="document">Options of the document: page size, margins, viewport and network options</param>
        /// <param name="templates">Tab of the text models of the conversion, closed by the caller after the printing</param>
        /// <param name="key">Key of the document: source and options with which it is loaded</param>
        /// <param name="description">Description of the origin of the object, for the messages</param>
        /// <param name="report">Receives the messages</param>
        /// <param name="cancellationToken">Cancels the loading</param>
        /// <returns>Loaded and measured document, whose tab stays open; null if the document was skipped because of a load
        /// error or could not be measured, with a warning: the object is printed without it. The tab of a skipped HTML document
        /// is closed, the tab of the text models stays open for the other variants</returns>
        /// <exception cref="ConversionException">The HTML document could not be loaded and the load error handling of the
        /// object is <see cref="LoadErrorHandling.Abort"/> (<see cref="ConversionError.LoadFailed"/>)</exception>
        /// <exception cref="OperationCanceledException">The loading was cancelled</exception>
        public static async Task<HeaderFooterDocument?> LoadAsync(IBrowserContext context, PdfDocumentOptions document,
            TemplateTab templates, HeaderFooterKey key, string description, Action<MessageLevel, string> report,
            CancellationToken cancellationToken)
        {
            HeaderFooterDocument? result = null;

            if (key.IsTemplate)
            {
                var page = await templates.AcquireAsync(key, report, cancellationToken).ConfigureAwait(false);

                try
                {
                    if (page != null)
                    {
                        result = await MeasureDocumentAsync(key, page, templates, description, report, cancellationToken)
                            .ConfigureAwait(false);
                    }
                }
                finally
                {
                    templates.Release();
                }
            }
            else
            {
                var viewport = new ViewportSize(GetViewportWidth(document, key.Web.Zoom), document.ViewportSize.Height);
                var page     = await PageLoader.LoadAsync(context, key.Source, key.Load, key.Web, key.Requests, null,
                    document.Network, viewport, PageLoader.DEFAULTDEVICESCALEFACTOR, report, cancellationToken).ConfigureAwait(false);

                if (page != null)
                {
                    result = await MeasureDocumentAsync(key, page, null, description, report, cancellationToken)
                        .ConfigureAwait(false);

                    if (result == null)
                    {
                        await PageLoader.CloseAsync(page).ConfigureAwait(false);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Measures the height of the content of a loaded document of a header or footer
        /// </summary>
        /// <param name="key">Key of the document</param>
        /// <param name="page">Tab with the document</param>
        /// <param name="templates">Tab of the text models that hosts the document, for a text model; null for an HTML
        /// document</param>
        /// <param name="description">Description of the origin of the object, for the messages</param>
        /// <param name="report">Receives the warning of a measure that fails</param>
        /// <param name="cancellationToken">Cancels the measure</param>
        /// <returns>Measured document; null if it could not be measured, with a warning</returns>
        /// <exception cref="OperationCanceledException">The measure was cancelled</exception>
        private static async Task<HeaderFooterDocument?> MeasureDocumentAsync(HeaderFooterKey key, IPage page,
            TemplateTab? templates, string description, Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            HeaderFooterDocument? result        = null;
            string?               error         = null;
            double                contentHeight = 0;

            try
            {
                contentHeight = await MeasureAsync(page, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                error = ex.Message;
            }

            if (error == null)
            {
                result = new HeaderFooterDocument(key, page, templates, contentHeight);
            }
            else
            {
                var message = key.Position == HeaderFooterPosition.Header
                    ? Messages.HeaderMeasureFailed
                    : Messages.FooterMeasureFailed;

                report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, message, description, error));
            }

            return result;
        }

        /// <summary>
        /// Prints the strips of a loaded document for all the objects that share it, one for each page of each object, with
        /// the values of the variables of each page: the pages are printed in blocks (<see cref="SplitIntoBlocks"/>), each in a
        /// single PDF shared by the objects of the block; the tab of the document is left open
        /// </summary>
        /// <param name="headerFooter">Loaded and measured document of the header or footer</param>
        /// <param name="document">Options of the document: page size and margins</param>
        /// <param name="objects">Objects that share the document, at least one, in the order of the conversion</param>
        /// <param name="report">Receives the messages</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>For each object, in order, its printed strips: a part for each block with its pages, each with the PDF of
        /// the block from the first page of the part, without parts if the strip has no content (line only); null for the
        /// objects with a block whose content could not be replicated, with a warning for each object: they are printed
        /// without the header or footer</returns>
        /// <exception cref="ConversionException">The strips could not be printed (<see cref="ConversionError.PrintFailed"/>,
        /// with the description of the first object of the block)</exception>
        /// <exception cref="OperationCanceledException">The printing was cancelled</exception>
        /// <remarks>
        /// The content of the document is replicated again for each block, from the content as it was loaded; the scripts of
        /// the document do not run again. The copies of the content higher than the measured height are clipped, with a warning
        /// for each object that lists its pages. The warnings are reported after the printing of all the blocks, in the order
        /// of the objects. A text model is shown again in the tab of the text models, which is held until its last block is
        /// printed; if it cannot be shown, its objects are printed without it, as with a replication that fails.
        /// </remarks>
        public static async Task<IReadOnlyList<PrintedStrip?>> PrintAsync(HeaderFooterDocument headerFooter,
            PdfDocumentOptions document, IReadOnlyList<StripObject> objects, Action<MessageLevel, string> report,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<PrintedStrip?> result;
            var                          templates = headerFooter.Templates;

            if (templates == null)
            {
                result = await PrintBlocksAsync(headerFooter, document, objects, null, report, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                var     acquired  = false;
                string? showError = null;

                // The tab is open while the variants have documents: the acquisition only shows the variant again
                try
                {
                    await templates.AcquireAsync(headerFooter.Key, report, cancellationToken).ConfigureAwait(false);
                    acquired = true;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    showError = ex.Message;
                }

                try
                {
                    result = await PrintBlocksAsync(headerFooter, document, objects, showError, report, cancellationToken)
                        .ConfigureAwait(false);
                }
                finally
                {
                    if (acquired)
                    {
                        templates.Release();
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Prints the strips of a loaded document, already shown in its tab, for all the objects that share it, in blocks
        /// </summary>
        /// <param name="headerFooter">Loaded and measured document of the header or footer</param>
        /// <param name="document">Options of the document: page size and margins</param>
        /// <param name="objects">Objects that share the document, at least one, in the order of the conversion</param>
        /// <param name="showError">Error of the showing of a text model in its tab: nothing is printed and every object
        /// receives it as error of the replication; null if the document is shown</param>
        /// <param name="report">Receives the messages</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>For each object, in order, its printed strips; null for the objects with an error, with a warning</returns>
        /// <exception cref="ConversionException">The strips could not be printed (<see cref="ConversionError.PrintFailed"/>)</exception>
        /// <exception cref="OperationCanceledException">The printing was cancelled</exception>
        private static async Task<IReadOnlyList<PrintedStrip?>> PrintBlocksAsync(HeaderFooterDocument headerFooter,
            PdfDocumentOptions document, IReadOnlyList<StripObject> objects, string? showError,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            var result  = new List<PrintedStrip?>();
            var parts   = new List<List<StripPart>>();
            var heights = new List<List<double>>();
            var errors  = new string?[objects.Count];

            for (var objectIndex = 0; objectIndex < objects.Count; objectIndex++)
            {
                parts.Add(new List<StripPart>());
                heights.Add(new List<double>());
                errors[objectIndex] = showError;
            }

            // A text model that cannot be shown is not printed
            var blocks = showError == null
                ? SplitIntoBlocks(objects, MAXIMUMSTRIPSPERPRINT)
                : Array.Empty<IReadOnlyList<StripSlice>>();

            foreach (var block in blocks)
            {
                var printed   = await PrintBlockAsync(headerFooter, document, block, report, cancellationToken)
                    .ConfigureAwait(false);
                var firstPage = 0;

                // Each slice of the block receives its part of the PDF and the heights of its copies, or the error of the block
                foreach (var slice in block)
                {
                    if (printed.Error != null)
                    {
                        errors[slice.ObjectIndex] = errors[slice.ObjectIndex] ?? printed.Error;
                    }
                    else
                    {
                        if (printed.Pdf != null)
                        {
                            parts[slice.ObjectIndex].Add(new StripPart(printed.Pdf, firstPage, slice.FirstPage));
                        }

                        heights[slice.ObjectIndex].AddRange(printed.Heights.Skip(firstPage).Take(slice.PageCount));
                    }

                    firstPage += slice.PageCount;
                }
            }

            for (var objectIndex = 0; objectIndex < objects.Count; objectIndex++)
            {
                result.Add(CreateStrip(headerFooter, objects[objectIndex], parts[objectIndex], heights[objectIndex],
                    errors[objectIndex], report));
            }

            return result;
        }

        /// <summary>
        /// Splits the pages of the objects that share a document into blocks printed together: consecutive whole objects, or
        /// the pages of an object with more pages than a block
        /// </summary>
        /// <param name="objects">Objects that share the document, in order</param>
        /// <param name="maximumStrips">Maximum number of strips of a block</param>
        /// <returns>Blocks in order, each with at most <paramref name="maximumStrips"/> strips: consecutive objects with at most
        /// as many pages, whole; an object with more pages is split into blocks of its own, the last one also when
        /// shorter</returns>
        internal static IReadOnlyList<IReadOnlyList<StripSlice>> SplitIntoBlocks(IReadOnlyList<StripObject> objects,
            int maximumStrips)
        {
            var result     = new List<IReadOnlyList<StripSlice>>();
            var block      = new List<StripSlice>();
            var stripCount = 0;

            for (var objectIndex = 0; objectIndex < objects.Count; objectIndex++)
            {
                var stripObject = objects[objectIndex];
                var pageCount   = stripObject.Values.Count;

                if (block.Count > 0 && stripCount + pageCount > maximumStrips)
                {
                    result.Add(block);
                    block      = new List<StripSlice>();
                    stripCount = 0;
                }

                if (pageCount > maximumStrips)
                {
                    for (var firstPage = 0; firstPage < pageCount; firstPage += maximumStrips)
                    {
                        result.Add(new[]
                        {
                            new StripSlice(objectIndex, stripObject, firstPage, Math.Min(maximumStrips, pageCount - firstPage)),
                        });
                    }
                }
                else
                {
                    block.Add(new StripSlice(objectIndex, stripObject, 0, pageCount));
                    stripCount += pageCount;
                }
            }

            if (block.Count > 0)
            {
                result.Add(block);
            }

            return result;
        }

        /// <summary>
        /// Replicates the content of a loaded document for the pages of a block and prints their strips in a single PDF
        /// </summary>
        /// <param name="headerFooter">Loaded and measured document of the header or footer</param>
        /// <param name="document">Options of the document: page size and margins</param>
        /// <param name="slices">Pages of the objects of the block, at least one slice, in order</param>
        /// <param name="report">Receives the messages of the printing</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>PDF with a strip for each page of the block, in order, null if the strip has no content; height of the
        /// content of each copy in CSS pixels, empty without content; error of the replication, null if replicated</returns>
        /// <exception cref="ConversionException">The strips could not be printed (<see cref="ConversionError.PrintFailed"/>,
        /// with the description of the first object of the block)</exception>
        /// <exception cref="OperationCanceledException">The printing was cancelled</exception>
        private static async Task<(byte[]? Pdf, IReadOnlyList<double> Heights, string? Error)> PrintBlockAsync(
            HeaderFooterDocument headerFooter, PdfDocumentOptions document, IReadOnlyList<StripSlice> slices,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            byte[]?               pdf     = null;
            IReadOnlyList<double> heights = Array.Empty<double>();
            string?               error   = null;

            if (headerFooter.ContentHeight > 0)
            {
                try
                {
                    heights = await ReplicateAsync(headerFooter, slices.SelectMany(slice => slice.GetValues()).ToList(),
                        cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    error = ex.Message;
                }

                if (error == null)
                {
                    var source        = slices[0].Object.Source;
                    var failedMessage = headerFooter.Position == HeaderFooterPosition.Header
                        ? Messages.HeaderPrintFailed
                        : Messages.FooterPrintFailed;

                    pdf = await ObjectRenderer.PrintStripsAsync(headerFooter.Page,
                        new Length(GetStripWidth(document), LengthUnit.Point),
                        new Length(headerFooter.ContentPoints, LengthUnit.Point), headerFooter.Web, source,
                        printError => string.Format(CultureInfo.CurrentCulture, failedMessage, source, printError), report,
                        cancellationToken).ConfigureAwait(false);
                }
            }

            return (pdf, heights, error);
        }

        /// <summary>
        /// Creates the printed strips of an object that shares a document, after the printing of all the blocks, and reports
        /// its warnings
        /// </summary>
        /// <param name="headerFooter">Printed document</param>
        /// <param name="stripObject">Object</param>
        /// <param name="parts">Parts of the strips of the object, in order; empty if the strip has no content</param>
        /// <param name="heights">Height of the content of each copy of the object in CSS pixels</param>
        /// <param name="error">Error of the replication of the first block of the object that could not be replicated; null if
        /// all its blocks were replicated</param>
        /// <param name="report">Receives the warnings</param>
        /// <returns>Strips of the object; null if a block of the object could not be replicated, with a warning</returns>
        private static PrintedStrip? CreateStrip(HeaderFooterDocument headerFooter, StripObject stripObject,
            IReadOnlyList<StripPart> parts, IReadOnlyList<double> heights, string? error, Action<MessageLevel, string> report)
        {
            PrintedStrip? result   = null;
            var           isHeader = headerFooter.Position == HeaderFooterPosition.Header;

            if (error == null)
            {
                ReportClippedPages(heights, headerFooter.ContentHeight, isHeader, stripObject.Source, report);

                result = new PrintedStrip(headerFooter.Position, parts, headerFooter.ContentPoints,
                    stripObject.Options.Spacing.ToPoints(), stripObject.Options.Line);
            }
            else
            {
                var message = isHeader ? Messages.HeaderReplicateFailed : Messages.FooterReplicateFailed;

                report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, message, stripObject.Source, error));
            }

            return result;
        }

        /// <summary>
        /// Replicates the content of a loaded document for each page, with the values of the variables of the page, in
        /// copies as high as the measured content and placed against the side of the content of the page
        /// </summary>
        /// <param name="headerFooter">Loaded and measured document</param>
        /// <param name="values">Values of the variables and of the replacements of each page, in order</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Height of the content of each copy in CSS pixels, without the zoom</returns>
        /// <exception cref="OperationCanceledException">The operation was cancelled</exception>
        /// <exception cref="Exception">The script failed (exceptions of PuppeteerSharp)</exception>
        internal static async Task<IReadOnlyList<double>> ReplicateAsync(HeaderFooterDocument headerFooter,
            IReadOnlyList<IReadOnlyDictionary<string, string>> values, CancellationToken cancellationToken)
        {
            var settings = new Dictionary<string, object>
            {
                [HEIGHTSETTING] = headerFooter.ContentHeight,
                [ALIGNSETTING]  = headerFooter.Position == HeaderFooterPosition.Header ? BOTTOMALIGN : TOPALIGN,
                [VALUESSETTING] = values,
            };

            return await headerFooter.Page.EvaluateFunctionAsync<double[]>(Script, REPLICATEOPERATION, settings)
                .WithCancellationAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Finds the copies of the content higher than the strip
        /// </summary>
        /// <param name="heights">Height of the content of each copy in CSS pixels</param>
        /// <param name="contentHeight">Measured height of the content, height of the strip, in CSS pixels</param>
        /// <returns>Numbers of the pages in the object, from 1, of the copies that are clipped</returns>
        internal static IReadOnlyList<int> FindClippedPages(IReadOnlyList<double> heights, double contentHeight)
        {
            var result = new List<int>();

            for (var index = 0; index < heights.Count; index++)
            {
                if (heights[index] > contentHeight + CLIPTOLERANCE)
                {
                    result.Add(index + 1);
                }
            }

            return result;
        }

        /// <summary>
        /// Formats a list of page numbers in ascending order as ranges, e.g. "1-3, 5"
        /// </summary>
        /// <param name="pages">Page numbers in ascending order</param>
        /// <returns>Ranges of the pages, separated by commas</returns>
        internal static string FormatPageRanges(IReadOnlyList<int> pages)
        {
            var ranges = new List<string>();
            var index  = 0;

            while (index < pages.Count)
            {
                var first = pages[index];
                var last  = first;

                while (index + 1 < pages.Count && pages[index + 1] == last + 1)
                {
                    index++;
                    last = pages[index];
                }

                ranges.Add(first == last
                    ? first.ToString(CultureInfo.InvariantCulture)
                    : first.ToString(CultureInfo.InvariantCulture) + PAGERANGESEPARATOR + last.ToString(CultureInfo.InvariantCulture));
                index++;
            }

            return string.Join(PAGELISTSEPARATOR, ranges);
        }

        /// <summary>
        /// Warns about the copies of the content higher than the strip, which are clipped
        /// </summary>
        /// <param name="heights">Height of the content of each copy in CSS pixels</param>
        /// <param name="contentHeight">Height of the strip in CSS pixels</param>
        /// <param name="isHeader">True for a header, false for a footer</param>
        /// <param name="source">Description of the origin of the object</param>
        /// <param name="report">Receives the warning</param>
        private static void ReportClippedPages(IReadOnlyList<double> heights, double contentHeight, bool isHeader, string source,
            Action<MessageLevel, string> report)
        {
            var clippedPages = FindClippedPages(heights, contentHeight);

            if (clippedPages.Count > 0)
            {
                var message = isHeader ? Messages.HeaderClipped : Messages.FooterClipped;

                report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, message, source,
                    FormatPageRanges(clippedPages)));
            }
        }

        /// <summary>
        /// Measures the height of the content of the body of a loaded document, as it was loaded
        /// </summary>
        /// <param name="page">Loaded document</param>
        /// <param name="cancellationToken">Cancels the measure</param>
        /// <returns>Height in CSS pixels, without the zoom</returns>
        /// <exception cref="OperationCanceledException">The measure was cancelled</exception>
        /// <exception cref="Exception">The script failed (exceptions of PuppeteerSharp)</exception>
        internal static Task<double> MeasureAsync(IPage page, CancellationToken cancellationToken)
            => page.EvaluateFunctionAsync<double>(Script, MEASUREOPERATION).WithCancellationAsync(cancellationToken);

        /// <summary>
        /// Gets the height of a strip from the height of its content
        /// </summary>
        /// <param name="contentHeight">Height of the content in CSS pixels, without the zoom</param>
        /// <param name="zoom">Zoom of the document</param>
        /// <param name="line">True if the strip has the line towards the content</param>
        /// <returns>Height of the strip in points</returns>
        internal static double GetStripHeight(double contentHeight, double zoom, bool line)
            => contentHeight * POINTSPERPIXEL * zoom + (line ? LINETHICKNESS : 0);

        /// <summary>
        /// Gets the width of the strips of the document in points: width of the page between the left and right margins, which
        /// the headers and footers do not change
        /// </summary>
        /// <param name="document">Options of the document</param>
        /// <returns>Width of the strips in points</returns>
        internal static double GetStripWidth(PdfDocumentOptions document)
            => document.GetPageWidth().ToPoints() - document.Margins.Left.ToPoints() - document.Margins.Right.ToPoints();

        /// <summary>
        /// Gets the width of the viewport of a document of a header or footer: the width of the strip in whole CSS pixels,
        /// divided by the zoom; the printing uses the exact width
        /// </summary>
        /// <param name="document">Options of the document</param>
        /// <param name="zoom">Zoom of the document of the header or footer</param>
        /// <returns>Width of the viewport in CSS pixels, at least 1</returns>
        /// <remarks>
        /// The width is rounded down: on screen the text wraps at most as early as in printing, so the measured height is not
        /// lower than the printed one.
        /// </remarks>
        internal static int GetViewportWidth(PdfDocumentOptions document, double zoom)
            => Math.Max(MINIMUMVIEWPORTWIDTH, (int)Math.Floor(GetStripWidth(document) / POINTSPERPIXEL / zoom));

        /// <summary>
        /// Creates the load options of the document of a header or footer: for an HTML document, JavaScript delay, console
        /// messages and handling of the load errors of the page and of its resources of the object, without scripts to run and
        /// window status, which are tied to the content of the page; for the text model, no JavaScript delay
        /// </summary>
        /// <param name="pageObject">Object of the header or footer</param>
        /// <param name="options">Header or footer of the object</param>
        /// <returns>New load options</returns>
        internal static LoadOptions CreateLoadOptions(PdfObjectOptions pageObject, HeaderFooterOptions options)
        {
            LoadOptions result;

            if (options.Html != null)
            {
                result = new LoadOptions
                {
                    JavaScriptDelay       = pageObject.Load.JavaScriptDelay,
                    DebugJavaScript       = pageObject.Load.DebugJavaScript,
                    ErrorHandling         = pageObject.Load.ErrorHandling,
                    ResourceErrorHandling = pageObject.Load.ResourceErrorHandling,
                };
            }
            else
            {
                result = new LoadOptions { JavaScriptDelay = TimeSpan.Zero };
            }

            return result;
        }

        /// <summary>
        /// Creates the rendering options of the document of a header or footer: for an HTML document, JavaScript, background,
        /// media type and zoom of the object, without user style sheet, which is tied to the content of the page; for the text
        /// model, zoom 1 and no background
        /// </summary>
        /// <param name="pageObject">Object of the header or footer</param>
        /// <param name="options">Header or footer of the object</param>
        /// <returns>New rendering options</returns>
        internal static WebOptions CreateWebOptions(PdfObjectOptions pageObject, HeaderFooterOptions options)
        {
            WebOptions result;

            if (options.Html != null)
            {
                result = new WebOptions
                {
                    EnableJavaScript = pageObject.Web.EnableJavaScript,
                    Background       = pageObject.Web.Background,
                    MediaType        = pageObject.Web.MediaType,
                    Zoom             = pageObject.Web.Zoom,
                };
            }
            else
            {
                result = new WebOptions { Background = false };
            }

            return result;
        }

        /// <summary>
        /// Creates the request options of the document of a header or footer: for an HTML document, all the request options of
        /// the object except the POST fields, which are sent only with the main request of the object; for the text model, the
        /// default options
        /// </summary>
        /// <param name="pageObject">Object of the header or footer</param>
        /// <param name="options">Header or footer of the object</param>
        /// <returns>New request options</returns>
        internal static RequestOptions CreateRequestOptions(PdfObjectOptions pageObject, HeaderFooterOptions options)
        {
            var result = new RequestOptions();

            if (options.Html != null)
            {
                var requests = pageObject.Requests;

                foreach (var header in requests.Headers)
                {
                    result.Headers[header.Key] = header.Value;
                }

                foreach (var path in requests.AllowedPaths)
                {
                    result.AllowedPaths.Add(path);
                }

                result.PropagateHeaders = requests.PropagateHeaders;
                result.UserName         = requests.UserName;
                result.Password         = requests.Password;
                result.LocalFileAccess  = requests.LocalFileAccess;
                result.LoadImages       = requests.LoadImages;
            }

            return result;
        }

        /// <summary>
        /// Gets the options of the header or of the footer of an object
        /// </summary>
        /// <param name="pageObject">Object</param>
        /// <param name="position">Header or footer</param>
        /// <returns>Options of the header or footer</returns>
        internal static HeaderFooterOptions GetOptions(PdfObjectOptions pageObject, HeaderFooterPosition position)
            => position == HeaderFooterPosition.Header ? pageObject.Header : pageObject.Footer;

        /// <summary>
        /// Reads the script of the headers and footers from the resources of the assembly
        /// </summary>
        /// <returns>Text of the script</returns>
        private static string ReadScript()
        {
            string result;

            using (var stream = typeof(HeaderFooterRenderer).Assembly.GetManifestResourceStream(SCRIPTRESOURCE)!)
            using (var reader = new StreamReader(stream))
            {
                result = reader.ReadToEnd();
            }

            return result;
        }

        #endregion
    }
}
