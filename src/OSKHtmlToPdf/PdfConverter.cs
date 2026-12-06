using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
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
    /// <summary>
    /// Converts HTML documents to PDF with a running browser; each conversion works in its own isolated browser context, so the
    /// same converter can run several conversions, also at the same time
    /// </summary>
    /// <remarks>
    /// The events and their threads are described in <see cref="HtmlConverter"/>.
    /// </remarks>
    /// <example>
    /// <code>
    /// using (var host = BrowserHost.Launch(new BrowserOptions()))
    /// {
    ///     var converter = new PdfConverter(host);
    ///     var document  = new PdfDocumentOptions();
    ///     document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromFile("page.html")));
    ///     converter.Message += (sender, e) => Console.Error.WriteLine(e.Message);
    ///     converter.Convert(document, "page.pdf");
    /// }
    /// </code>
    /// </example>
    public sealed partial class PdfConverter : HtmlConverter
    {
        #region Constants

        /// <summary>
        /// Steps reported by <see cref="HtmlConverter.ProgressChanged"/> in the phase
        /// <see cref="ConversionPhase.ComposingDocument"/>: the composition is a single operation on the whole document
        /// </summary>
        private const int COMPOSITIONSTEPS = 1;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a converter that uses the given browser
        /// </summary>
        /// <param name="host">Running browser; it stays owned by the caller, who disposes it after the conversions</param>
        /// <exception cref="ArgumentNullException"><paramref name="host"/> is null</exception>
        public PdfConverter(BrowserHost host)
            : base(host)
        {
        }

        #endregion

        #region Methods

        #region Conversion

        /// <summary>
        /// Converts the document to PDF
        /// </summary>
        /// <param name="document">Options of the document</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Content of the PDF</returns>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> is null</exception>
        /// <exception cref="ArgumentException">An option is not valid; the message is localized</exception>
        /// <exception cref="ConversionException">
        /// The conversion failed: page, document of a header or style sheet of a table of contents not loaded, table of contents
        /// not generated, or initial cookies rejected by the browser (<see cref="ConversionError.LoadFailed"/>), no page to
        /// print (<see cref="ConversionError.NoPageToPrint"/>), page not printed, or without space for its content between header
        /// and footer (<see cref="ConversionError.PrintFailed"/>), document not composed
        /// (<see cref="ConversionError.CompositionFailed"/>) or timeout expired (<see cref="ConversionError.Timeout"/>)
        /// </exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        /// <exception cref="ObjectDisposedException">The browser host was disposed</exception>
        public Task<byte[]> ConvertAsync(PdfDocumentOptions document, CancellationToken cancellationToken = default)
        {
            ValidateDocument(document);

            return RunConversionAsync(document, cancellationToken);
        }

        /// <inheritdoc cref="ConvertAsync(PdfDocumentOptions, CancellationToken)"/>
        public byte[] Convert(PdfDocumentOptions document, CancellationToken cancellationToken = default)
            => ConvertAsync(document, cancellationToken).ConfigureAwait(false).GetAwaiter().GetResult();

        /// <summary>
        /// Converts the document to PDF and writes it to a stream
        /// </summary>
        /// <param name="document">Options of the document</param>
        /// <param name="output">Writable stream that receives the PDF; it is not closed</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Task completed when the PDF is written</returns>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="output"/> is null</exception>
        /// <exception cref="ArgumentException">An option is not valid; the message is localized</exception>
        /// <exception cref="ConversionException">
        /// The conversion failed (see <see cref="ConvertAsync(PdfDocumentOptions, CancellationToken)"/>), or the PDF could not be
        /// written (<see cref="ConversionError.OutputFailed"/>)
        /// </exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        /// <exception cref="ObjectDisposedException">The browser host was disposed</exception>
        public Task ConvertAsync(PdfDocumentOptions document, Stream output, CancellationToken cancellationToken = default)
        {
            ValidateDocument(document);

            if (output == null)
            {
                throw new ArgumentNullException(nameof(output));
            }

            return ConvertToStreamAsync(document, output, cancellationToken);
        }

        /// <inheritdoc cref="ConvertAsync(PdfDocumentOptions, Stream, CancellationToken)"/>
        public void Convert(PdfDocumentOptions document, Stream output, CancellationToken cancellationToken = default)
            => ConvertAsync(document, output, cancellationToken).ConfigureAwait(false).GetAwaiter().GetResult();

        /// <summary>
        /// Converts the document to PDF and writes it to a file, only if the conversion succeeds
        /// </summary>
        /// <param name="document">Options of the document</param>
        /// <param name="outputPath">Path of the PDF file, relative to the current folder or absolute; an existing file is
        /// replaced</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Task completed when the file is written</returns>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="outputPath"/> is null</exception>
        /// <exception cref="ArgumentException">An option is not valid, or the path is empty; the message is localized</exception>
        /// <exception cref="ConversionException">
        /// The conversion failed (see <see cref="ConvertAsync(PdfDocumentOptions, CancellationToken)"/>), or the file could not
        /// be written (<see cref="ConversionError.OutputFailed"/>)
        /// </exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        /// <exception cref="ObjectDisposedException">The browser host was disposed</exception>
        public Task ConvertAsync(PdfDocumentOptions document, string outputPath, CancellationToken cancellationToken = default)
        {
            ValidateDocument(document);
            ValidateOutputPath(outputPath);

            return ConvertToFileAsync(document, outputPath, cancellationToken);
        }

        /// <inheritdoc cref="ConvertAsync(PdfDocumentOptions, string, CancellationToken)"/>
        public void Convert(PdfDocumentOptions document, string outputPath, CancellationToken cancellationToken = default)
            => ConvertAsync(document, outputPath, cancellationToken).ConfigureAwait(false).GetAwaiter().GetResult();

        /// <summary>
        /// Checks the document before starting the conversion
        /// </summary>
        /// <param name="document">Options of the document</param>
        /// <exception cref="ArgumentNullException"><paramref name="document"/> is null</exception>
        /// <exception cref="ArgumentException">An option is not valid</exception>
        private static void ValidateDocument(PdfDocumentOptions document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            document.Validate();
        }

        /// <summary>
        /// Runs the conversion of a validated document within its timeout
        /// </summary>
        /// <param name="document">Validated options of the document</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Content of the PDF</returns>
        private Task<byte[]> RunConversionAsync(PdfDocumentOptions document, CancellationToken cancellationToken)
        {
            // Date, time and culture of the variables of headers and footers, and the language of the default title of the tables
            // of contents, are read once, on the thread of the caller
            var clock = new ConversionClock(DateTime.Now, CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);

            return RunWithinTimeoutAsync(document.Timeout, token => ConvertDocumentAsync(document, clock, token),
                cancellationToken);
        }

        /// <summary>
        /// Prints the objects of the document and composes the final PDF
        /// </summary>
        /// <param name="document">Validated options of the document</param>
        /// <param name="clock">Date, time and culture of the conversion</param>
        /// <param name="cancellationToken">Cancels the conversion, also at the end of the timeout</param>
        /// <returns>Content of the composed PDF</returns>
        private async Task<byte[]> ConvertDocumentAsync(PdfDocumentOptions document, ConversionClock clock,
            CancellationToken cancellationToken)
        {
            var printedObjects = await PrintObjectsAsync(document, clock, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            return ComposeDocument(printedObjects, document);
        }

        /// <summary>
        /// Compiles the custom style sheets of the tables of contents and prepares the POST bodies of the objects, loads the
        /// pages and covers of the document and the documents of the headers and footers in a new browser context with the
        /// proxy and the initial cookies, resolves the links between the objects, then prints them, generates and prints the tables of
        /// contents, collects the cookies and prints the strips of the headers and footers; the context is closed at the end in
        /// any case, with all its tabs
        /// </summary>
        /// <param name="document">Validated options of the document</param>
        /// <param name="clock">Date, time and cultures of the conversion</param>
        /// <param name="cancellationToken">Cancels the conversion, also at the end of the timeout</param>
        /// <returns>Printed objects, with their PDFs, margins, links and strips, in the order of the document; the skipped
        /// objects are left out</returns>
        /// <exception cref="ConversionException">An object, a style sheet or a file of the POST fields could not be loaded, the
        /// initial cookies could not be set, an object could not be printed, or every page and cover was skipped
        /// (<see cref="ConversionError.NoPageToPrint"/>)</exception>
        private async Task<IReadOnlyList<PrintedObject>> PrintObjectsAsync(PdfDocumentOptions document, ConversionClock clock,
            CancellationToken cancellationToken)
        {
            var result = new List<PrintedObject>();

            // An error of a style sheet or of a file of the POST fields stops the conversion before the browser does any work
            var styleSheets = TocGenerator.LoadStyleSheets(document);
            var postBodies  = await PostRequest.CreateBodiesAsync(document).ConfigureAwait(false);
            var context     = await CreateContextAsync(document.Network, ContextNetwork.GetDocumentHosts(document),
                cancellationToken).ConfigureAwait(false);

            try
            {

                var loadedObjects = await LoadObjectsAsync(context, document, postBodies, cancellationToken).ConfigureAwait(false);

                // The tables of contents have no page: without pages and covers there is nothing to list
                if (loadedObjects.All(loadedObject => loadedObject.Page == null))
                {
                    throw new ConversionException(ConversionError.NoPageToPrint, Messages.ErrorNoPageToPrint);
                }

                await LoadHeadersAndFootersAsync(context, document, loadedObjects, clock, cancellationToken).ConfigureAwait(false);

                var links          = await ResolveLinksAsync(loadedObjects, cancellationToken).ConfigureAwait(false);
                var printedObjects = await PrintLoadedObjectsAsync(loadedObjects, links, document, cancellationToken)
                    .ConfigureAwait(false);

                await PrintTablesOfContentsAsync(context, document, loadedObjects, printedObjects, links, styleSheets, clock,
                    cancellationToken).ConfigureAwait(false);

                // Every document is loaded: the documents of the headers and footers before the printing of the pages, the tables
                // of contents in their phase
                await CollectCookiesAsync(context, cancellationToken).ConfigureAwait(false);

                // After the phase of the tables of contents every object of the list is printed
                result.AddRange(printedObjects.Select(printedObject => printedObject!));
                CreateOutline(result, document);

                await PrintHeadersAndFootersAsync(loadedObjects, result, document, clock, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                await CloseContextAsync(context).ConfigureAwait(false);
            }

            return result;
        }

        /// <summary>
        /// Loads the pages and covers of the document, at most <see cref="PdfDocumentOptions.LoadConcurrency"/> at the same
        /// time, each in its own tab that stays open until it is printed; the tables of contents take their place in the order
        /// without tab, until they are generated
        /// </summary>
        /// <param name="context">Browser context of the conversion</param>
        /// <param name="document">Validated options of the document</param>
        /// <param name="postBodies">Bodies of the POST requests by object (<see cref="PostRequest.CreateBodiesAsync"/>)</param>
        /// <param name="cancellationToken">Cancels the loading</param>
        /// <returns>Loaded objects with their pages and the margins of the document, in the order of the document, tables of
        /// contents included; the skipped objects are left out</returns>
        /// <remarks>
        /// All the objects are loaded before the printing, so the links between objects can be resolved before any page is
        /// printed. The loading is concurrent (<see cref="OrderedLoader"/>), but the messages, the progress and the error that
        /// stops the conversion are those of a sequential loading, in the order of the objects. The progress counts the pages
        /// and covers.
        /// </remarks>
        private async Task<List<LoadedObject>> LoadObjectsAsync(IBrowserContext context, PdfDocumentOptions document,
            IReadOnlyDictionary<PdfObjectOptions, PostBody> postBodies, CancellationToken cancellationToken)
        {
            var result      = new List<LoadedObject>();
            var pageObjects = document.Objects
                .Where(documentObject => documentObject.Kind != PdfObjectKind.TableOfContents)
                .ToList();
            var pageIndex   = 0;

            OnPhaseChanged(ConversionPhase.LoadingPages, pageObjects.Count);

            var pages = await OrderedLoader.LoadAsync(pageObjects, document.LoadConcurrency,
                (documentObject, report, token) =>
                {
                    postBodies.TryGetValue(documentObject, out var postBody);

                    return PageLoader.LoadAsync(context, document, documentObject, postBody, report, token);
                },
                (index, page) => OnProgressChanged(ConversionPhase.LoadingPages, index + 1, pageObjects.Count), OnMessage,
                cancellationToken).ConfigureAwait(false);

            // The skipped pages and covers are left out; the tables of contents keep their place
            foreach (var documentObject in document.Objects)
            {
                if (documentObject.Kind == PdfObjectKind.TableOfContents)
                {
                    result.Add(new LoadedObject(documentObject, null, document.Margins));
                }
                else
                {
                    var page = pages[pageIndex++];

                    if (page != null)
                    {
                        result.Add(new LoadedObject(documentObject, page, document.Margins));
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Finds the links between the loaded objects, also in the documents of their headers and footers, and inserts the
        /// position markers of their destinations and of the headings of the outline; a table of contents, not loaded yet, has
        /// only the links of its headers and footers, and its markers are inserted when it is generated
        /// </summary>
        /// <param name="loadedObjects">Loaded objects with their pages</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>For each loaded object, in order, its links, the result of the search of each of its destinations and its
        /// headings</returns>
        /// <remarks>
        /// All the links are known before the printing, so the markers go only on the destinations of the links and on the
        /// headings; the markers of an object are inserted after the links of every object are found, because the markers are
        /// links too. The headings are marked also without bookmarks, because the outline serves also the table of contents and
        /// the section variables.
        /// </remarks>
        private async Task<IReadOnlyList<(ObjectLinks Links, MarkerInsertion Markers)>> ResolveLinksAsync(
            IReadOnlyList<LoadedObject> loadedObjects, CancellationToken cancellationToken)
        {
            var result           = new List<(ObjectLinks Links, MarkerInsertion Markers)>();
            var scanned          = new List<ScannedObject>();
            var scannedDocuments = new Dictionary<HeaderFooterDocument, ScannedObject>();
            var objectCount      = loadedObjects.Count;

            OnPhaseChanged(ConversionPhase.ResolvingLinks, objectCount);

            foreach (var loadedObject in loadedObjects)
            {
                var headersFooters = await ScanHeadersFootersAsync(loadedObject, scannedDocuments, cancellationToken)
                    .ConfigureAwait(false);

                if (loadedObject.Page != null)
                {
                    var source = loadedObject.Options.Source!;
                    var page   = await LinkScanner.ScanAsync(loadedObject.Page, PageLoader.GetDocumentUrl(source),
                        source.ToString(), OnMessage, cancellationToken).ConfigureAwait(false);

                    scanned.Add(new ScannedObject(page.DocumentUrls, page.Links, headersFooters));
                }
                else
                {
                    // A table of contents has no URL, so it is never the destination of a link
                    scanned.Add(new ScannedObject(Array.Empty<string>(), Array.Empty<string>(), headersFooters));
                }
            }

            var objectLinks = ObjectLinks.Resolve(scanned);

            for (var index = 0; index < objectCount; index++)
            {
                var loadedObject = loadedObjects[index];
                var markers      = new MarkerInsertion(Array.Empty<FragmentResolution>(), Array.Empty<OutlineHeading>());

                // The markers of a table of contents are inserted when it is generated
                if (loadedObject.Page != null)
                {
                    markers = await ElementLocator.InsertMarkersAsync(loadedObject.Page, index, objectLinks[index].Destinations,
                        OutlineBuilder.HasHeadings(loadedObject.Options), loadedObject.Options.Description, OnMessage,
                        cancellationToken).ConfigureAwait(false);
                }

                result.Add((objectLinks[index], markers));
                OnProgressChanged(ConversionPhase.ResolvingLinks, index + 1, objectCount);
            }

            return result;
        }

        /// <summary>
        /// Prints the loaded pages and covers in order with their margins, closing the tab of each object after its printing,
        /// and reads once from each printed PDF the number of pages, the title and the positions of the markers
        /// </summary>
        /// <param name="loadedObjects">Loaded objects with their pages and margins</param>
        /// <param name="links">Links and markers of each loaded object, in the same order</param>
        /// <param name="document">Validated options of the document</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>For each loaded object, in order, the printed object; null for a table of contents, printed in the next
        /// phase</returns>
        /// <exception cref="ConversionException">An object could not be printed (<see cref="ConversionError.PrintFailed"/>), or
        /// its PDF could not be read (<see cref="ConversionError.CompositionFailed"/>)</exception>
        private async Task<List<PrintedObject?>> PrintLoadedObjectsAsync(IReadOnlyList<LoadedObject> loadedObjects,
            IReadOnlyList<(ObjectLinks Links, MarkerInsertion Markers)> links, PdfDocumentOptions document,
            CancellationToken cancellationToken)
        {
            var result       = new List<PrintedObject?>();
            var pageCount    = loadedObjects.Count(loadedObject => loadedObject.Page != null);
            var printedCount = 0;

            OnPhaseChanged(ConversionPhase.PrintingPages, pageCount);

            for (var index = 0; index < loadedObjects.Count; index++)
            {
                var loadedObject = loadedObjects[index];

                if (loadedObject.Page != null)
                {
                    var pdf = await ObjectRenderer.PrintAsync(loadedObject.Page, document, loadedObject.Options,
                        loadedObject.Margins, OnMessage, cancellationToken).ConfigureAwait(false);

                    await PageLoader.CloseAsync(loadedObject.Page).ConfigureAwait(false);
                    result.Add(new PrintedObject(pdf, ReadPrinted(pdf, index), loadedObject.Options, loadedObject.Margins,
                        links[index].Links, links[index].Markers));

                    OnProgressChanged(ConversionPhase.PrintingPages, ++printedCount, pageCount);
                }
                else
                {
                    result.Add(null);
                }
            }

            return result;
        }

        /// <summary>
        /// Reads the summary of a printed PDF: number of pages, title and positions of the markers
        /// </summary>
        /// <param name="pdf">PDF printed by the browser</param>
        /// <param name="objectIndex">Index of the object in the document</param>
        /// <returns>Summary of the PDF</returns>
        /// <exception cref="ConversionException">The PDF could not be read (<see cref="ConversionError.CompositionFailed"/>)</exception>
        private static PrintedSummary ReadPrinted(byte[] pdf, int objectIndex)
        {
            PrintedSummary result;

            try
            {
                result = PdfComposer.ReadPrinted(pdf, objectIndex);
            }
            catch (Exception ex)
            {
                throw new ConversionException(ConversionError.CompositionFailed,
                    string.Format(CultureInfo.CurrentCulture, Messages.CompositionFailed, ex.Message), ex);
            }

            return result;
        }

        /// <summary>
        /// Composes the final PDF from the printed objects, after closing the browser context
        /// </summary>
        /// <param name="printedObjects">Printed objects, with their PDFs and links</param>
        /// <param name="document">Validated options of the document</param>
        /// <returns>Content of the composed PDF</returns>
        /// <exception cref="ConversionException">The composition failed (<see cref="ConversionError.CompositionFailed"/>)</exception>
        private byte[] ComposeDocument(IReadOnlyList<PrintedObject> printedObjects, PdfDocumentOptions document)
        {
            byte[] result;

            OnPhaseChanged(ConversionPhase.ComposingDocument, COMPOSITIONSTEPS);

            try
            {
                result = PdfComposer.Compose(printedObjects, document, OnMessage);
            }
            catch (Exception ex)
            {
                throw new ConversionException(ConversionError.CompositionFailed,
                    string.Format(CultureInfo.CurrentCulture, Messages.CompositionFailed, ex.Message), ex);
            }

            OnProgressChanged(ConversionPhase.ComposingDocument, COMPOSITIONSTEPS, COMPOSITIONSTEPS);

            return result;
        }

        #endregion

        #region Output

        /// <summary>
        /// Converts the document and writes the PDF to the stream
        /// </summary>
        /// <param name="document">Validated options of the document</param>
        /// <param name="output">Stream that receives the PDF</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Task completed when the PDF is written</returns>
        private async Task ConvertToStreamAsync(PdfDocumentOptions document, Stream output, CancellationToken cancellationToken)
        {
            var pdf = await RunConversionAsync(document, cancellationToken).ConfigureAwait(false);

            await WriteToStreamAsync(pdf, output, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Converts the document and writes the PDF to the file; a file partially written because of an error is deleted
        /// </summary>
        /// <param name="document">Validated options of the document</param>
        /// <param name="outputPath">Path of the PDF file</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Task completed when the file is written</returns>
        private async Task ConvertToFileAsync(PdfDocumentOptions document, string outputPath, CancellationToken cancellationToken)
        {
            var pdf = await RunConversionAsync(document, cancellationToken).ConfigureAwait(false);

            await WriteToFileAsync(pdf, outputPath).ConfigureAwait(false);
        }

        #endregion

        #endregion
    }
}
