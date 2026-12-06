using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Links
{
    /// <summary>
    /// Tests of the scan of the links of a loaded page: links of the main document with the URL resolved by the browser, URLs
    /// of the document
    /// </summary>
    [TestClass]
    public class LinkScannerTests
    {
        #region Constants

        /// <summary>
        /// Folder of the test pages of the links, relative to the pages and to the server
        /// </summary>
        private const string LINKSFOLDER = "Links";

        private const string SCANFILE   = "scan.html";
        private const string SECONDFILE = "second.html";

        /// <summary>
        /// Description of the origin in the messages
        /// </summary>
        private const string SOURCE = "test";

        #endregion

        #region Methods

        /// <summary>
        /// The links are the HTML "a" elements with href of the main document, in document order, with the URL resolved and
        /// encoded by the browser; anchors without href, SVG links, areas and the links of frames are left out; the result
        /// does not depend on the JavaScript of the page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ScanAsync_PageWithLinks_ReturnsLinksOfMainDocument(bool enableJavaScript)
        {
            // Arrange
            var source     = HtmlSource.FromFile(TestPdf.GetPagePath(LINKSFOLDER, SCANFILE));
            var pageObject = CreatePageObject(source, enableJavaScript);
            var requested  = PageLoader.GetDocumentUrl(source);

            // Act
            var result = await ScanAsync(pageObject, requested);

            // Assert: the links are resolved against the URL of the loaded document, which on Windows may differ from the
            // requested one in the case of the drive letter
            var loaded   = result.DocumentUrls.Last();
            var folder   = loaded.Substring(0, loaded.LastIndexOf('/') + 1);
            var expected = new[]
            {
                folder + "second.html#heading",
                "https://example.com/page?x=1#part",
                loaded + "#local",
                folder + "other%20page.html#citt%C3%A0",
            };
            CollectionAssert.AreEqual(expected, result.Links.ToArray());
            Assert.AreEqual(requested, result.DocumentUrls[0]);
            Assert.AreEqual(1, result.DocumentUrls.Select(ObjectLinks.GetDocumentKey).Distinct().Count());
        }

        /// <summary>
        /// After a redirection the URLs of the document are the requested URL and the URL of the redirection
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ScanAsync_RedirectedPage_ReturnsBothUrls()
        {
            // Arrange
            var server     = TestServer.GetInstance();
            var requested  = server.GetUrl(TestServer.REDIRECTROUTE + LINKSFOLDER + "/" + SECONDFILE);
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromUrl(requested));

            // Act
            var result = await ScanAsync(pageObject, requested);

            // Assert
            CollectionAssert.AreEqual(new[] { requested, server.GetUrl(LINKSFOLDER + "/" + SECONDFILE) }, result.DocumentUrls.ToArray());
            Assert.IsEmpty(result.Links);
        }

        #region Helper methods

        /// <summary>
        /// Creates a page object with JavaScript enabled or disabled
        /// </summary>
        /// <param name="source">Origin of the page</param>
        /// <param name="enableJavaScript">True to run the scripts of the page</param>
        /// <returns>Page object</returns>
        private static PdfObjectOptions CreatePageObject(HtmlSource source, bool enableJavaScript)
        {
            var result = PdfObjectOptions.Page(source);

            result.Web.EnableJavaScript = enableJavaScript;

            return result;
        }

        /// <summary>
        /// Loads a page object in a new browser context and scans its links, which must raise no message
        /// </summary>
        /// <param name="pageObject">Page object</param>
        /// <param name="requestedUrl">URL requested for the document</param>
        /// <returns>URLs and links of the page</returns>
        private static async Task<ScannedObject> ScanAsync(PdfObjectOptions pageObject, string requestedUrl)
        {
            ScannedObject result;
            var           messages = new List<string>();
            var           context  = await TestBrowser.GetHost().CreateContextAsync();

            try
            {
                var page = (await PageLoader.LoadAsync(context, new PdfDocumentOptions(), pageObject, null, IgnoreMessage,
                    CancellationToken.None))!;

                result = await LinkScanner.ScanAsync(page, requestedUrl, SOURCE, (level, message) => messages.Add(message),
                    CancellationToken.None);
            }
            finally
            {
                await context.CloseAsync();
            }

            Assert.IsEmpty(messages);

            return result;
        }

        /// <summary>
        /// Ignores a message of the loading
        /// </summary>
        /// <param name="level">Level of the message</param>
        /// <param name="message">Text of the message</param>
        private static void IgnoreMessage(MessageLevel level, string message)
        {
        }

        #endregion

        #endregion
    }
}
