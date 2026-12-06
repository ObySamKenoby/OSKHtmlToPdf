using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using OSKHtmlToPdf.Tests.TestSupport;
using PuppeteerSharp;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Loading
{
    /// <summary>
    /// Tests of integration on the loading of a page: origins with relative resources, load errors of the page and of its
    /// resources with each handling, timeout and cancellation
    /// </summary>
    [TestClass]
    [TestCategory(TestCategories.INTEGRATION)]
    public class PageLoaderTests
    {
        #region Constants

        /// <summary>
        /// Folder of the test pages of the loading, relative to the pages and to the server
        /// </summary>
        private const string LOADINGFOLDER = "Loading";

        private const string PAGEFILE  = "page.html";
        private const string IMAGEFILE = "image.svg";

        /// <summary>
        /// Test page of the errors of the resources, in the folder of the network options: style sheet, script, image, frame
        /// and image added during the JavaScript delay not loaded, prefetch, fetch and XMLHttpRequest not loaded but not
        /// tracked, image loaded
        /// </summary>
        private const string NETWORKFOLDER = "Network";
        private const string RESOURCESFILE = "resources.html";

        /// <summary>
        /// Absolute URL of an image that needs no network
        /// </summary>
        private const string INLINEIMAGEURL =
            "data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='10' height='10'%3E%3C/svg%3E";

        /// <summary>
        /// Markers of the page with all the relative resources loaded: style sheet, script and image
        /// </summary>
        private const string ALLRESOURCESLOADED = "yes,true,true";

        /// <summary>
        /// Expression that reads the markers of the relative resources of the test page
        /// </summary>
        private const string RESOURCESEXPRESSION =
            "[getComputedStyle(document.documentElement).getPropertyValue('--css-loaded').trim(), String(window.scriptLoaded === true), "
            + "String(document.getElementById('image').naturalWidth > 0)].join(',')";

        /// <summary>
        /// Host that never resolves, for the network errors
        /// </summary>
        private const string UNREACHABLEURL = "http://oskhtmltopdf-unreachable.invalid/";

        /// <summary>
        /// Target of the load error tests that stands for <see cref="UNREACHABLEURL"/>
        /// </summary>
        private const string UNREACHABLETARGET = "unreachable";

        /// <summary>
        /// Encoding of the files of the encoding tests, available on .NET Framework and on .NET without code page providers
        /// </summary>
        private const string LATIN1ENCODING = "iso-8859-1";

        /// <summary>
        /// Text with characters encoded differently in ISO-8859-1 and in UTF-8
        /// </summary>
        private const string ACCENTEDTEXT = "àèìòù";

        /// <summary>
        /// Expression that reads the text of the page
        /// </summary>
        private const string BODYTEXTEXPRESSION = "document.body.innerText.trim()";

        private const int SHORTTIMEOUTMILLISECONDS = 1500;
        private const int MAXIMUMWAITMILLISECONDS  = 15000;

        #endregion

        #region Methods

        #region Origins

        /// <summary>
        /// A local file loads its relative resources
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_File_LoadsRelativeResources()
        {
            // Arrange
            var source = HtmlSource.FromFile(GetPagePath(PAGEFILE));

            // Act
            var markers = await LoadAndEvaluateAsync(source, RESOURCESEXPRESSION);

            // Assert
            Assert.AreEqual(ALLRESOURCESLOADED, markers);
        }

        /// <summary>
        /// A URL loads its relative resources
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_Url_LoadsRelativeResources()
        {
            // Arrange
            var source = HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(LOADINGFOLDER + "/" + PAGEFILE));

            // Act
            var markers = await LoadAndEvaluateAsync(source, RESOURCESEXPRESSION);

            // Assert
            Assert.AreEqual(ALLRESOURCESLOADED, markers);
        }

        /// <summary>
        /// HTML in memory with a local base folder loads the relative resources from that folder
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_HtmlWithBaseFolder_LoadsRelativeResources()
        {
            // Arrange
            var source = HtmlSource.FromHtml(File.ReadAllText(GetPagePath(PAGEFILE)), GetPagePath(string.Empty));

            // Act
            var markers = await LoadAndEvaluateAsync(source, RESOURCESEXPRESSION);

            // Assert
            Assert.AreEqual(ALLRESOURCESLOADED, markers);
        }

        /// <summary>
        /// HTML in memory with a base URL loads the relative resources from that URL
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_HtmlWithBaseUrl_LoadsRelativeResources()
        {
            // Arrange
            var baseUrl = TestServer.GetInstance().GetUrl(LOADINGFOLDER + "/");
            var source  = HtmlSource.FromHtml(File.ReadAllText(GetPagePath(PAGEFILE)), baseUrl);

            // Act
            var markers = await LoadAndEvaluateAsync(source, RESOURCESEXPRESSION);

            // Assert
            Assert.AreEqual(ALLRESOURCESLOADED, markers);
        }

        /// <summary>
        /// A local file read with the given encoding loads the relative resources from its folder
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_FileWithEncoding_LoadsRelativeResources()
        {
            // Arrange
            var source = HtmlSource.FromFile(GetPagePath(PAGEFILE), Encoding.UTF8);

            // Act
            var markers = await LoadAndEvaluateAsync(source, RESOURCESEXPRESSION);

            // Assert
            Assert.AreEqual(ALLRESOURCESLOADED, markers);
        }

        /// <summary>
        /// HTML in memory without base location: the relative image is not found and the absolute one is loaded, except from the
        /// local network, which Chromium blocks for a page with a public origin (Local Network Access)
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_HtmlWithoutBase_LoadsOnlyPublicAbsoluteResources()
        {
            // Arrange
            var loopbackUrl = TestServer.GetInstance().GetUrl(LOADINGFOLDER + "/" + IMAGEFILE);
            var html        = "<!DOCTYPE html><img id=\"relative\" src=\"" + IMAGEFILE + "\">"
                + "<img id=\"absolute\" src=\"" + INLINEIMAGEURL + "\"><img id=\"loopback\" src=\"" + loopbackUrl + "\">";
            var expression  = "['relative', 'absolute', 'loopback'].map(id => document.getElementById(id).naturalWidth > 0).join(',')";

            // Act
            var markers = await LoadAndEvaluateAsync(HtmlSource.FromHtml(html), expression);

            // Assert
            Assert.AreEqual("false,true,false", markers);
        }

        #endregion

        #region Encoding

        /// <summary>
        /// A file read with the given encoding is decoded with it, also when the document declares another charset: the charset
        /// of the response prevails over the meta element (V3)
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("<meta charset=\"utf-8\">")]
        public async Task LoadAsync_FileWithEncoding_DecodesWithGivenEncoding(string charsetDeclaration)
        {
            // Arrange
            var encoding = Encoding.GetEncoding(LATIN1ENCODING);
            var path     = WriteTemporaryHtml(charsetDeclaration, encoding);

            try
            {
                // Act
                var text = await LoadAndEvaluateAsync(HtmlSource.FromFile(path, encoding), BODYTEXTEXPRESSION);

                // Assert
                Assert.AreEqual(ACCENTEDTEXT, text);
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// Without encoding the browser follows the charset declared by the document, which here does not match the bytes: this
        /// is the case that the encoding of the options solves
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_FileWithoutEncoding_UsesDeclaredCharset()
        {
            // Arrange
            var path = WriteTemporaryHtml("<meta charset=\"utf-8\">", Encoding.GetEncoding(LATIN1ENCODING));

            try
            {
                // Act
                var text = await LoadAndEvaluateAsync(HtmlSource.FromFile(path), BODYTEXTEXPRESSION);

                // Assert
                Assert.AreNotEqual(ACCENTEDTEXT, text);
            }
            finally
            {
                File.Delete(path);
            }
        }

        #endregion

        #region Load errors

        /// <summary>
        /// With <see cref="LoadErrorHandling.Abort"/> an HTTP error or a network error stops the conversion
        /// </summary>
        [TestMethod]
        [DataRow(TestServer.STATUSROUTE + "404")]
        [DataRow(TestServer.STATUSROUTE + "500")]
        [DataRow(UNREACHABLETARGET)]
        public async Task LoadAsync_LoadErrorWithAbort_ThrowsLoadFailed(string target)
        {
            // Arrange
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromUrl(GetTargetUrl(target)));

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => LoadAsync(pageObject, new ConcurrentQueue<string>()));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.Contains(pageObject.Description, exception.Message);
        }

        /// <summary>
        /// With <see cref="LoadErrorHandling.Skip"/> the page is omitted with a warning
        /// </summary>
        [TestMethod]
        [DataRow(TestServer.STATUSROUTE + "404")]
        [DataRow(TestServer.STATUSROUTE + "500")]
        [DataRow(UNREACHABLETARGET)]
        public async Task LoadAsync_LoadErrorWithSkip_ReturnsNoPageWithWarning(string target)
        {
            // Arrange
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromUrl(GetTargetUrl(target)));
            var warnings   = new ConcurrentQueue<string>();
            pageObject.Load.ErrorHandling = LoadErrorHandling.Skip;

            // Act
            var loaded = await LoadAsync(pageObject, warnings);

            // Assert
            Assert.IsFalse(loaded);
            Assert.HasCount(1, warnings);
        }

        /// <summary>
        /// With <see cref="LoadErrorHandling.Ignore"/> the page is printed as loaded, with a warning
        /// </summary>
        [TestMethod]
        [DataRow(TestServer.STATUSROUTE + "404")]
        [DataRow(TestServer.STATUSROUTE + "500")]
        [DataRow(UNREACHABLETARGET)]
        public async Task LoadAsync_LoadErrorWithIgnore_ReturnsPageWithWarning(string target)
        {
            // Arrange
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromUrl(GetTargetUrl(target)));
            var warnings   = new ConcurrentQueue<string>();
            pageObject.Load.ErrorHandling = LoadErrorHandling.Ignore;

            // Act
            var loaded = await LoadAsync(pageObject, warnings);

            // Assert
            Assert.IsTrue(loaded);
            Assert.HasCount(1, warnings);
        }

        /// <summary>
        /// With an HTTP error and <see cref="LoadErrorHandling.Ignore"/> the content sent by the server is loaded
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_HttpErrorWithIgnore_LoadsErrorPage()
        {
            // Arrange
            var source = HtmlSource.FromUrl(GetTargetUrl(TestServer.STATUSROUTE + "404"));

            // Act
            var text = await LoadAndEvaluateAsync(source, "document.body.innerText", LoadErrorHandling.Ignore);

            // Assert
            Assert.Contains(TestServer.STATUSTEXT + "404", text);
        }

        /// <summary>
        /// A missing local file is a load error
        /// </summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task LoadAsync_MissingFile_ThrowsLoadFailed(bool withEncoding)
        {
            // Arrange
            var path       = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".html");
            var source     = withEncoding ? HtmlSource.FromFile(path, Encoding.UTF8) : HtmlSource.FromFile(path);
            var pageObject = PdfObjectOptions.Page(source);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => LoadAsync(pageObject, new ConcurrentQueue<string>()));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
        }

        /// <summary>
        /// Intervento 011: the message of a network error has the origin of the document and the network error code of
        /// Chromium, without the URL that PuppeteerSharp repeats in its error
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_UnreachableHostWithAbort_DescribesErrorWithNetworkCode()
        {
            // Arrange
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromUrl(UNREACHABLEURL));

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => LoadAsync(pageObject, new ConcurrentQueue<string>()));

            // Assert
            var expected = string.Format(CultureInfo.CurrentCulture, Messages.LoadFailed, pageObject.Source, "net::ERR_NAME_NOT_RESOLVED");
            Assert.AreEqual(expected, exception.Message);
        }

        /// <summary>
        /// Intervento 011: the warning of a missing file skipped has its path and the network error code of Chromium, without
        /// the URL of the file
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_MissingFileWithSkip_WarnsWithNetworkCode()
        {
            // Arrange
            var path       = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".html");
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromFile(path));
            var warnings   = new ConcurrentQueue<string>();
            pageObject.Load.ErrorHandling = LoadErrorHandling.Skip;

            // Act
            var loaded = await LoadAsync(pageObject, warnings);

            // Assert
            var expected = string.Format(CultureInfo.CurrentCulture, Messages.LoadErrorSkipped, pageObject.Source, "net::ERR_FILE_NOT_FOUND");
            Assert.IsFalse(loaded);
            CollectionAssert.AreEqual(new[] { expected }, warnings.ToArray());
        }

        /// <summary>
        /// A navigation error is described by the network error code of Chromium at its start, without the URLs that follow;
        /// any other message is kept unchanged
        /// </summary>
        /// <param name="message">Message of the navigation error</param>
        /// <param name="expected">Expected description</param>
        [TestMethod]
        [DataRow("net::ERR_FILE_NOT_FOUND at file:///C:/a.html at file:///C:/a.html", "net::ERR_FILE_NOT_FOUND")]
        [DataRow("net::ERR_NAME_NOT_RESOLVED at https://example.invalid/", "net::ERR_NAME_NOT_RESOLVED")]
        [DataRow("net::ERR_HTTP2_PROTOCOL_ERROR", "net::ERR_HTTP2_PROTOCOL_ERROR")]
        [DataRow("Navigation failed because browser has disconnected!", "Navigation failed because browser has disconnected!")]
        [DataRow("Error net::ERR_ABORTED at https://example.com/", "Error net::ERR_ABORTED at https://example.com/")]
        public void GetNavigationError_Message_ReturnsNetworkErrorCode(string message, string expected)
        {
            // Act
            var result = PageLoader.GetNavigationError(message);

            // Assert
            Assert.AreEqual(expected, result);
        }

        #endregion

        #region Resource errors

        /// <summary>
        /// With <see cref="LoadErrorHandling.Ignore"/>, the default, the page is printed with a warning for each resource not
        /// loaded, also during the JavaScript delay; the prefetch and the requests of the scripts are not warned
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_ResourceErrorsWithIgnore_WarnsForEachPrintedResource()
        {
            // Arrange
            var server     = TestServer.GetInstance();
            var pageUrl    = server.GetUrl(NETWORKFOLDER + "/" + RESOURCESFILE + "?ignore-" + Guid.NewGuid().ToString("N"));
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromUrl(pageUrl));
            var warnings   = new ConcurrentQueue<string>();

            // Act
            var loaded = await LoadAsync(pageObject, warnings);

            // Assert
            var expected = new[]
            {
                GetResourceWarning(pageObject, server.GetUrl(NETWORKFOLDER + "/missing.css"), GetStatusCause(404)),
                GetResourceWarning(pageObject, "http://oskhtmltopdf-unreachable.invalid/script.js", "net::ERR_NAME_NOT_RESOLVED"),
                GetResourceWarning(pageObject, server.GetUrl(TestServer.STATUSROUTE + "404?image"), GetStatusCause(404)),
                GetResourceWarning(pageObject, server.GetUrl(TestServer.STATUSROUTE + "500?frame"), GetStatusCause(500)),
                GetResourceWarning(pageObject, server.GetUrl(TestServer.STATUSROUTE + "410?delayed"), GetStatusCause(410)),
            };
            Assert.IsTrue(loaded);
            CollectionAssert.AreEquivalent(expected, warnings.ToArray(), string.Join(Environment.NewLine, warnings));
        }

        /// <summary>
        /// With <see cref="LoadErrorHandling.Skip"/> a resource not loaded omits the page, with a warning that names the
        /// resource; the HTML in memory, served by the interception, is tracked as the other documents
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_ResourceErrorWithSkip_ReturnsNoPageWithWarning()
        {
            // Arrange
            var server     = TestServer.GetInstance();
            var imageRoute = TestServer.STATUSROUTE + "404?skip-" + Guid.NewGuid().ToString("N");
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>SKIPPED</p><img src='" + imageRoute + "'>", server.GetUrl(string.Empty)));
            var warnings   = new ConcurrentQueue<string>();
            pageObject.Load.ResourceErrorHandling = LoadErrorHandling.Skip;

            // Act
            var loaded = await LoadAsync(pageObject, warnings);

            // Assert
            var expected = string.Format(CultureInfo.CurrentCulture, Messages.LoadErrorSkipped, pageObject.Source,
                GetResourceError(server.GetUrl(imageRoute), GetStatusCause(404)));
            Assert.IsFalse(loaded);
            CollectionAssert.AreEqual(new[] { expected }, warnings.ToArray());
        }

        /// <summary>
        /// With <see cref="LoadErrorHandling.Abort"/> a resource not loaded stops the conversion, with the resource in the
        /// message
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_ResourceErrorWithAbort_ThrowsLoadFailed()
        {
            // Arrange
            var server     = TestServer.GetInstance();
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromHtml(
                "<p>ABORTED</p><script src='" + UNREACHABLEURL + "script.js'></script>", server.GetUrl(string.Empty)));
            pageObject.Load.ResourceErrorHandling = LoadErrorHandling.Abort;

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => LoadAsync(pageObject, new ConcurrentQueue<string>()));

            // Assert
            var expected = string.Format(CultureInfo.CurrentCulture, Messages.LoadFailed, pageObject.Source,
                GetResourceError(UNREACHABLEURL + "script.js", "net::ERR_NAME_NOT_RESOLVED"));
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.AreEqual(expected, exception.Message);
        }

        /// <summary>
        /// A page without resources errors loads without warnings with every handling
        /// </summary>
        /// <param name="handling">Handling of the errors of the resources</param>
        [TestMethod]
        [DataRow(LoadErrorHandling.Abort)]
        [DataRow(LoadErrorHandling.Skip)]
        public async Task LoadAsync_NoResourceErrors_LoadsWithoutWarnings(LoadErrorHandling handling)
        {
            // Arrange
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(LOADINGFOLDER + "/" + PAGEFILE)));
            var warnings   = new ConcurrentQueue<string>();
            pageObject.Load.ResourceErrorHandling = handling;

            // Act
            var loaded = await LoadAsync(pageObject, warnings);

            // Assert
            Assert.IsTrue(loaded);
            Assert.IsEmpty(warnings);
        }

        #endregion

        #region Timeout and cancellation

        /// <summary>
        /// A page that never answers ends with a timeout error within the timeout
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_NoResponseWithTimeout_ThrowsTimeout()
        {
            // Arrange
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromUrl(GetTargetUrl(TestServer.NORESPONSEROUTE)));
            var stopwatch  = Stopwatch.StartNew();

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => ConversionTimeout.RunAsync(
                TimeSpan.FromMilliseconds(SHORTTIMEOUTMILLISECONDS), CancellationToken.None,
                token => LoadAsync(pageObject, new ConcurrentQueue<string>(), token)));

            // Assert
            Assert.AreEqual(ConversionError.Timeout, exception.Error);
            Assert.IsLessThan(MAXIMUMWAITMILLISECONDS, stopwatch.ElapsedMilliseconds);
        }

        /// <summary>
        /// The cancellation of the caller stops the loading of a page that never answers
        /// </summary>
        [TestMethod]
        public async Task LoadAsync_NoResponseCancelled_ThrowsOperationCanceledException()
        {
            // Arrange
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromUrl(GetTargetUrl(TestServer.NORESPONSEROUTE)));

            using (var cancellation = new CancellationTokenSource(SHORTTIMEOUTMILLISECONDS))
            {
                // Act and assert
                await Assert.ThrowsAsync<OperationCanceledException>(
                    () => LoadAsync(pageObject, new ConcurrentQueue<string>(), cancellation.Token));
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Returns the full path of a file of the test pages of the loading
        /// </summary>
        /// <param name="fileName">Name of the file; empty for the folder</param>
        /// <returns>Full path</returns>
        private static string GetPagePath(string fileName)
            => Path.Combine(TestServer.GetInstance().PagesDirectory, LOADINGFOLDER, fileName);

        /// <summary>
        /// Writes a temporary HTML file with <see cref="ACCENTEDTEXT"/> in the given encoding
        /// </summary>
        /// <param name="charsetDeclaration">Meta element that declares the charset; empty for none</param>
        /// <param name="encoding">Encoding of the bytes of the file</param>
        /// <returns>Full path of the file, to delete</returns>
        private static string WriteTemporaryHtml(string charsetDeclaration, Encoding encoding)
        {
            var result = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".html");

            File.WriteAllBytes(result, encoding.GetBytes("<!DOCTYPE html>" + charsetDeclaration + "<p>" + ACCENTEDTEXT + "</p>"));

            return result;
        }

        /// <summary>
        /// Returns the URL of a target of the load error tests
        /// </summary>
        /// <param name="target">Route of the test server, or <see cref="UNREACHABLETARGET"/></param>
        /// <returns>Absolute URL</returns>
        private static string GetTargetUrl(string target)
            => target == UNREACHABLETARGET ? UNREACHABLEURL : TestServer.GetInstance().GetUrl(target);

        /// <summary>
        /// Returns the cause of an error status of a resource
        /// </summary>
        /// <param name="status">HTTP status</param>
        /// <returns>Text of the cause</returns>
        private static string GetStatusCause(int status)
            => string.Format(CultureInfo.CurrentCulture, Messages.LoadHttpStatus, status);

        /// <summary>
        /// Returns the description of a resource not loaded, used by the messages of the handlings Skip and Abort
        /// </summary>
        /// <param name="url">URL of the resource</param>
        /// <param name="cause">Cause of the error</param>
        /// <returns>Text of the description</returns>
        private static string GetResourceError(string url, string cause)
            => string.Format(CultureInfo.CurrentCulture, Messages.ResourceError, url, cause);

        /// <summary>
        /// Returns the warning of a resource not loaded with the handling Ignore
        /// </summary>
        /// <param name="pageObject">Object of the page</param>
        /// <param name="url">URL of the resource</param>
        /// <param name="cause">Cause of the error</param>
        /// <returns>Text of the warning</returns>
        private static string GetResourceWarning(PdfObjectOptions pageObject, string url, string cause)
            => string.Format(CultureInfo.CurrentCulture, Messages.ResourceLoadFailed, pageObject.Source, url, cause);

        /// <summary>
        /// Loads the page in a new context of the shared browser and evaluates an expression in it
        /// </summary>
        /// <param name="source">Origin of the page</param>
        /// <param name="expression">JavaScript expression that returns a string</param>
        /// <param name="errorHandling">Handling of the load errors</param>
        /// <returns>Value of the expression</returns>
        private static async Task<string> LoadAndEvaluateAsync(HtmlSource source, string expression,
            LoadErrorHandling errorHandling = LoadErrorHandling.Abort)
        {
            string result;
            var    pageObject = PdfObjectOptions.Page(source);
            var    context    = await TestBrowser.GetHost().CreateContextAsync();
            pageObject.Load.ErrorHandling = errorHandling;

            try
            {
                var page = await PageLoader.LoadAsync(context, CreateDocument(pageObject), pageObject, null, (level, message) => { },
                    CancellationToken.None);

                Assert.IsNotNull(page);
                result = await page.EvaluateExpressionAsync<string>(expression);
            }
            finally
            {
                await context.CloseAsync();
            }

            return result;
        }

        /// <summary>
        /// Loads the page in a new context of the shared browser, collecting the warnings
        /// </summary>
        /// <param name="pageObject">Object to load</param>
        /// <param name="warnings">Receives the warnings</param>
        /// <param name="cancellationToken">Cancels the loading</param>
        /// <returns>True if a page was returned, false if it was skipped</returns>
        private static async Task<bool> LoadAsync(PdfObjectOptions pageObject, ConcurrentQueue<string> warnings,
            CancellationToken cancellationToken = default)
        {
            IPage? page;
            var    context = await TestBrowser.GetHost().CreateContextAsync();

            try
            {
                page = await PageLoader.LoadAsync(context, CreateDocument(pageObject), pageObject, null, (level, message) =>
                {
                    if (level == MessageLevel.Warning)
                    {
                        warnings.Enqueue(message);
                    }
                }, cancellationToken);
            }
            finally
            {
                await context.CloseAsync();
            }

            return page != null;
        }

        /// <summary>
        /// Creates a document with the default options and the object
        /// </summary>
        /// <param name="pageObject">Object of the document</param>
        /// <returns>Document</returns>
        private static PdfDocumentOptions CreateDocument(PdfObjectOptions pageObject)
        {
            var result = new PdfDocumentOptions();
            result.Objects.Add(pageObject);

            return result;
        }

        #endregion

        #endregion
    }
}
