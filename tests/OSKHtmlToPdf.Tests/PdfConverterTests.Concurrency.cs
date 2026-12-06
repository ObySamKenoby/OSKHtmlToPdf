using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of the concurrent loading of the documents of the conversion: waits that overlap, messages, progress and errors
    /// in the order of the objects, loading one at a time with a limit of 1
    /// </summary>
    public partial class PdfConverterTests
    {
        #region Constants

        /// <summary>
        /// JavaScript delay of the pages loaded together, in milliseconds
        /// </summary>
        private const int LOADDELAYMILLISECONDS = 1000;

        /// <summary>
        /// Number of pages loaded together
        /// </summary>
        private const int LOADPAGECOUNT = 4;

        #endregion

        #region Methods

        #region Concurrent loading

        /// <summary>
        /// The JavaScript delays of the pages loaded together overlap: the loading takes less than the sum of the delays, and
        /// the pages stay in order
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_PagesWithJavaScriptDelay_LoadsThemTogether()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var document  = new PdfDocumentOptions { LoadConcurrency = LOADPAGECOUNT };
            var stopwatch = new Stopwatch();
            var tokens    = Enumerable.Range(0, LOADPAGECOUNT).Select(index => "CONCURRENTPAGE" + index).ToList();

            foreach (var token in tokens)
            {
                var page = PdfObjectOptions.Page(CreateHtmlSource(token));
                page.Load.JavaScriptDelay = TimeSpan.FromMilliseconds(LOADDELAYMILLISECONDS);
                document.Objects.Add(page);
            }

            converter.PhaseChanged += (sender, e) =>
            {
                if (e.Phase == Events.ConversionPhase.LoadingPages)
                {
                    stopwatch.Start();
                }
                else
                {
                    stopwatch.Stop();
                }
            };

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert: in sequence the delays alone would take 4 seconds
            Assert.IsLessThan(LOADPAGECOUNT * LOADDELAYMILLISECONDS * 3 / 4, stopwatch.ElapsedMilliseconds);
            Assert.AreEqual(string.Join(" ", tokens), TestPdf.GetText(pdf));
        }

        /// <summary>
        /// A page loaded after the next one gives its messages and its progress before those of the next one
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_LaterPageLoadedFirst_RaisesMessagesAndProgressInOrder()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var events    = new ConcurrentQueue<string>();
            var document  = new PdfDocumentOptions();
            document.Objects.Add(CreateLoggingPage("FIRSTLOG", LOADDELAYMILLISECONDS));
            document.Objects.Add(CreateLoggingPage("SECONDLOG", 0));
            converter.Message += (sender, e) =>
            {
                if (e.Message.Contains("LOG"))
                {
                    events.Enqueue(e.Message.Contains("FIRSTLOG") ? "FIRSTLOG" : "SECONDLOG");
                }
            };
            converter.ProgressChanged += (sender, e) =>
            {
                if (e.Phase == Events.ConversionPhase.LoadingPages)
                {
                    events.Enqueue($"{e.CompletedObjects}/{e.TotalObjects}");
                }
            };

            // Act
            await converter.ConvertAsync(document);

            // Assert
            CollectionAssert.AreEqual(new[] { "0/2", "FIRSTLOG", "1/2", "SECONDLOG", "2/2" }, events.ToArray());
        }

        /// <summary>
        /// With load errors that stop the conversion, the error is the one of the first object in order, and the messages of the
        /// objects after it are not raised
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_LoadErrorsWithAbort_ThrowsErrorOfFirstObjectInOrder()
        {
            // Arrange
            var server    = TestServer.GetInstance();
            var converter = new PdfConverter(TestBrowser.GetHost());
            var messages  = new ConcurrentQueue<string>();
            var document  = new PdfDocumentOptions();
            document.Objects.Add(CreateLoggingPage("FIRSTLOG", LOADDELAYMILLISECONDS / 2));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl(server.GetUrl(TestServer.STATUSROUTE + "404"))));
            document.Objects.Add(CreateLoggingPage("THIRDLOG", 0));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl(server.GetUrl(TestServer.STATUSROUTE + "500"))));
            converter.Message += (sender, e) => messages.Enqueue(e.Message);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            StringAssert.Contains(exception.Message, TestServer.STATUSROUTE + "404");
            Assert.IsTrue(messages.Any(message => message.Contains("FIRSTLOG")), string.Join(Environment.NewLine, messages));
            Assert.IsFalse(messages.Any(message => message.Contains("THIRDLOG")), string.Join(Environment.NewLine, messages));
        }

        /// <summary>
        /// With a limit of 1 the pages are loaded one at a time: a cookie set by a page is sent with the request of the next one
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_LoadConcurrencyOne_SendsCookieOfEarlierPage()
        {
            // Arrange
            var server    = TestServer.GetInstance();
            var tag       = Guid.NewGuid().ToString("N");
            var firstUrl  = TestServer.SETCOOKIEROUTE + "sequence/" + tag + "/" + LOADINGFOLDER + "/page.html?sequence-first-" + tag;
            var secondUrl = LOADINGFOLDER + "/page.html?sequence-second-" + tag;
            var document  = new PdfDocumentOptions { LoadConcurrency = 1 };
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl(server.GetUrl(firstUrl))));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl(server.GetUrl(secondUrl))));

            // Act
            await TestPdf.ConvertAsync(document);

            // Assert
            Assert.AreEqual("sequence=" + tag, server.GetRequests(secondUrl).Single().GetHeader("Cookie"));
        }

        /// <summary>
        /// The distinct documents of the footers are loaded together: their JavaScript delays overlap, their messages and the
        /// progress arrive in the order of the objects also when the first document is loaded last, and each object prints its
        /// own footer
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_DistinctFootersWithJavaScriptDelay_LoadsThemTogetherInOrder()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var events    = new ConcurrentQueue<string>();
            var stopwatch = new Stopwatch();
            var document  = new PdfDocumentOptions { LoadConcurrency = LOADPAGECOUNT };

            for (var index = 0; index < LOADPAGECOUNT; index++)
            {
                var page = PdfObjectOptions.Page(CreateHtmlSource("FOOTERPAGE" + index));
                page.Load.DebugJavaScript = true;
                page.Load.JavaScriptDelay = TimeSpan.FromMilliseconds(LOADDELAYMILLISECONDS * (index == 0 ? 3 : 2) / 2);
                page.Footer.Html          = HtmlSource.FromHtml("<!DOCTYPE html><html><body><p>FOOTERTEXT" + index
                    + "</p><script>console.log('FOOTERLOG" + index + "');</script></body></html>");
                document.Objects.Add(page);
            }

            converter.Message += (sender, e) =>
            {
                if (e.Message.Contains("FOOTERLOG"))
                {
                    events.Enqueue(e.Message.Substring(e.Message.IndexOf("FOOTERLOG", StringComparison.Ordinal), "FOOTERLOG".Length + 1));
                }
            };
            converter.PhaseChanged += (sender, e) =>
            {
                if (e.Phase == Events.ConversionPhase.LoadingHeadersAndFooters)
                {
                    stopwatch.Start();
                }
                else
                {
                    stopwatch.Stop();
                }
            };
            converter.ProgressChanged += (sender, e) =>
            {
                if (e.Phase == Events.ConversionPhase.LoadingHeadersAndFooters)
                {
                    events.Enqueue($"{e.CompletedObjects}/{e.TotalObjects}");
                }
            };

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert: in sequence the delays alone would take 4.5 seconds
            var expected = new[]
            {
                "0/4", "FOOTERLOG0", "1/4", "FOOTERLOG1", "2/4", "FOOTERLOG2", "3/4", "FOOTERLOG3", "4/4",
            };
            List<string> pages;

            using (var result = TestPdf.Open(pdf))
            {
                pages = result.GetPages().Select(page => page.Text).ToList();
            }
            CollectionAssert.AreEqual(expected, events.ToArray());
            Assert.IsLessThan(LOADPAGECOUNT * LOADDELAYMILLISECONDS * 3 / 4, stopwatch.ElapsedMilliseconds);
            Assert.HasCount(LOADPAGECOUNT, pages);

            for (var index = 0; index < LOADPAGECOUNT; index++)
            {
                StringAssert.Contains(pages[index], "FOOTERPAGE" + index);
                StringAssert.Contains(pages[index], "FOOTERTEXT" + index);
            }
        }

        /// <summary>
        /// Creates a page in memory that writes a text to the console when loaded, with the console messages reported
        /// </summary>
        /// <param name="text">Text written to the console and on the page</param>
        /// <param name="delayMilliseconds">JavaScript delay of the page, in milliseconds</param>
        /// <returns>Page object</returns>
        private static PdfObjectOptions CreateLoggingPage(string text, int delayMilliseconds)
        {
            var result = PdfObjectOptions.Page(HtmlSource.FromHtml("<!DOCTYPE html><html><body><p>" + text
                + "</p><script>console.log('" + text + "');</script></body></html>"));

            result.Load.DebugJavaScript = true;
            result.Load.JavaScriptDelay = TimeSpan.FromMilliseconds(delayMilliseconds);

            return result;
        }

        #endregion

        #endregion
    }
}
