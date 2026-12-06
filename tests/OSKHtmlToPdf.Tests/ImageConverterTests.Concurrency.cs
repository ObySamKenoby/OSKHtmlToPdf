using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of integration of the conversions to image and to PDF at the same time on the same browser
    /// </summary>
    public partial class ImageConverterTests
    {
        #region Constants

        /// <summary>
        /// Executable of Edge among the installed browsers
        /// </summary>
        private const string EDGEEXECUTABLE = "msedge.exe";

        /// <summary>
        /// Delay of the timer of the page of the PDF, in milliseconds; the page writes the time it measured
        /// </summary>
        private const int TIMERDELAYMILLISECONDS = 500;

        /// <summary>
        /// Maximum time measured by the timer of the page of the PDF: a tab in the background would delay it beyond, if the
        /// screenshots of the other tabs throttled its timers
        /// </summary>
        private const int MAXIMUMTIMERMILLISECONDS = 1000;

        /// <summary>
        /// Page of the PDF that measures its timer during the screenshots of the images
        /// </summary>
        private const string TIMERPAGE =
            "<!DOCTYPE html><html><body><p id=\"timer\">WAITING</p><script>const start = performance.now();"
            + " setTimeout(() => { document.getElementById('timer').textContent = 'TIMER' + Math.round(performance.now() - start); },"
            + " 500);</script></body></html>";

        /// <summary>
        /// Text written by the page of the PDF: TIMER followed by the milliseconds measured
        /// </summary>
        private const string TIMERPATTERN = @"TIMER(\d+)";

        #endregion

        #region Methods

        /// <summary>
        /// Two images and a PDF converted at the same time on the test browser complete, with the timers of the PDF page not
        /// delayed by the screenshots
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ImagesAndPdfTogether_Complete()
        {
            // Act and assert
            await AssertConcurrentConversionsAsync(TestBrowser.GetHost());
        }

        /// <summary>
        /// Windows: two images and a PDF converted at the same time with Edge, in the headless mode of the full browser where
        /// the screenshot of a tab in the background gets no answer, complete
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ImagesAndPdfTogetherWithEdge_Complete()
        {
            // Arrange
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Assert.Inconclusive("Edge is tested only on Windows");
            }

            var edge = BrowserLocator.GetCandidates(null, OSPlatform.Windows, Environment.GetEnvironmentVariable, "missing")
                .Where(candidate => candidate.Path.EndsWith(EDGEEXECUTABLE, StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault(candidate => File.Exists(candidate.Path));

            if (edge == null)
            {
                Assert.Inconclusive("Edge is not installed");
            }

            var host = await BrowserHost.LaunchAsync(new BrowserOptions(), edge!, CancellationToken.None);

            try
            {
                // Act and assert
                await AssertConcurrentConversionsAsync(host);
            }
            finally
            {
                await host.DisposeAsync();
            }
        }

        /// <summary>
        /// Converts two full page images and a PDF at the same time on a browser and checks the results
        /// </summary>
        /// <param name="host">Browser of the conversions</param>
        /// <returns>Task completed when the results are checked</returns>
        private static async Task AssertConcurrentConversionsAsync(BrowserHost host)
        {
            var imageConverter = new ImageConverter(host);
            var pdfConverter   = new PdfConverter(host);
            var document       = new PdfDocumentOptions();
            var pdfPage        = PdfObjectOptions.Page(HtmlSource.FromHtml(TIMERPAGE));
            pdfPage.Load.JavaScriptDelay = TimeSpan.FromMilliseconds(3 * TIMERDELAYMILLISECONDS);
            document.Objects.Add(pdfPage);

            var images = Enumerable.Range(0, 2)
                .Select(index => imageConverter.ConvertAsync(CreateOptions(BLOCKSFILE, false)))
                .ToList();
            var pdf    = pdfConverter.ConvertAsync(document);

            await Task.WhenAny(Task.WhenAll(images.Cast<Task>().Append(pdf)), Task.Delay(MAXIMUMWAITMILLISECONDS));

            Assert.IsTrue(images.All(image => image.IsCompleted) && pdf.IsCompleted, "The conversions did not complete");

            foreach (var image in images)
            {
                AssertHeader(await image, ImageFormat.Png, DEFAULTWIDTH, BLOCKSHEIGHT);
            }

            var match = Regex.Match(TestPdf.GetText(await pdf), TIMERPATTERN);
            Assert.IsTrue(match.Success, TestPdf.GetText(await pdf));
            Assert.IsLessThan(MAXIMUMTIMERMILLISECONDS, int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
        }

        #endregion
    }
}
