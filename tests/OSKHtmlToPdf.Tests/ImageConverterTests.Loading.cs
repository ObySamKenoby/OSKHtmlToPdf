using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of integration of the loading of the page of an image: options of the loading, of the rendering, of the requests
    /// and of the network, load errors, timeout and cancellation
    /// </summary>
    public partial class ImageConverterTests
    {
        #region Constants

        /// <summary>
        /// Page with a block of 100 × 100 pixels, red until a script, the window status or the style sheet change its color
        /// </summary>
        private const string COLORPAGE =
            "<!DOCTYPE html><html><head><style>html,body{margin:0} @media print { #block { background: rgb(0, 128, 0) !important; } }"
            + "</style></head><body><div id=\"block\" style=\"width:100px;height:100px;background:rgb(255,0,0)\"></div></body></html>";

        /// <summary>
        /// Timeout of the conversions that must expire, and maximum wait of the tests of the timeout, in milliseconds
        /// </summary>
        private const int SHORTTIMEOUTMILLISECONDS = 1500;
        private const int MAXIMUMWAITMILLISECONDS  = 30000;

        /// <summary>
        /// Folder of the test pages of the loading, with an image outside the folder of the images
        /// </summary>
        private const string LOADINGFOLDER = "Loading";

        #endregion

        #region Methods

        #region Load and rendering options

        /// <summary>
        /// The capture waits for the window status set by the page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_WindowStatus_CapturesAfterStatus()
        {
            // Arrange
            var html    = COLORPAGE.Replace("</body>", "<script>setTimeout(() => {"
                          + " document.getElementById('block').style.background = 'rgb(0, 0, 255)'; window.status = 'ready'; }, 500);"
                          + "</script></body>");
            var options = CreateColorOptions(html);
            options.Load.JavaScriptDelay = TimeSpan.Zero;
            options.Load.WindowStatus    = "ready";

            // Act
            var image = await ConvertAsync(options);

            // Assert
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _blue));
        }

        /// <summary>
        /// The scripts of the options run before the capture
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_RunScript_CapturesAfterScript()
        {
            // Arrange
            var options = CreateColorOptions(COLORPAGE);
            options.Load.RunScripts.Add("document.getElementById('block').style.background = 'rgb(0, 0, 255)'");

            // Act
            var image = await ConvertAsync(options);

            // Assert
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _blue));
        }

        /// <summary>
        /// The user style sheet and the print media type apply to the image
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_UserStyleSheetAndPrintMedia_AreApplied()
        {
            // Arrange
            var styleSheet = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".css");
            var withStyle  = CreateColorOptions(COLORPAGE);
            var withPrint  = CreateColorOptions(COLORPAGE);
            File.WriteAllText(styleSheet, "#block { background: rgb(0, 0, 255) !important; }");
            withStyle.Web.UserStyleSheet = styleSheet;
            withPrint.Web.MediaType      = MediaType.Print;

            try
            {
                // Act
                var styleImage = await ConvertAsync(withStyle);
                var printImage = await ConvertAsync(withPrint);

                // Assert
                await AssertPixelsAsync(styleImage, ImageFormat.Png, (50, 50, _blue));
                await AssertPixelsAsync(printImage, ImageFormat.Png, (50, 50, _green));
            }
            finally
            {
                File.Delete(styleSheet);
            }
        }

        #endregion

        #region Load errors

        /// <summary>
        /// A page not loaded stops the conversion with the default handling
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_MissingPage_ThrowsLoadFailed()
        {
            // Arrange
            var options = CreateOptions("missing.html", false);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => ConvertAsync(options));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
        }

        /// <summary>
        /// A page skipped because of a load error leaves nothing to capture
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_MissingPageSkipped_ThrowsNoPageToPrint()
        {
            // Arrange
            var converter = new ImageConverter(TestBrowser.GetHost());
            var options   = CreateOptions("missing.html", false);
            var warnings  = new List<string>();
            options.Load.ErrorHandling = LoadErrorHandling.Skip;
            converter.Message += (sender, e) => warnings.Add(e.Level + " " + e.Message);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(options));

            // Assert
            Assert.AreEqual(ConversionError.NoPageToPrint, exception.Error);
            Assert.HasCount(1, warnings);
            StringAssert.StartsWith(warnings[0], MessageLevel.Warning.ToString());
        }

        /// <summary>
        /// A page with an HTTP error is captured with a warning when the errors are ignored
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HttpErrorIgnored_CapturesWithWarning()
        {
            // Arrange
            var converter = new ImageConverter(TestBrowser.GetHost());
            var options   = new ImageOptions(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "404")));
            var warnings  = new List<string>();
            options.Load.ErrorHandling = LoadErrorHandling.Ignore;
            options.Height             = 100;
            converter.Message += (sender, e) => warnings.Add(e.Message);

            // Act
            var image = await converter.ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH, 100);
            Assert.HasCount(1, warnings);
        }

        #endregion

        #region Requests and network

        /// <summary>
        /// The initial cookies are sent, and the cookies of the server are collected with the initial ones
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_Cookies_AreSentAndCollected()
        {
            // Arrange
            var server    = TestServer.GetInstance();
            var pageUrl   = TestServer.SETCOOKIEROUTE + "server/s1/" + IMAGEFOLDER + "/" + BLOCKSFILE + "?image-cookie-"
                            + Guid.NewGuid().ToString("N");
            var converter = new ImageConverter(TestBrowser.GetHost());
            var options   = new ImageOptions(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
            var collected = new List<IReadOnlyList<Cookie>>();
            options.Height = 100;
            options.Network.Cookies.Add(new Cookie("initial", "i1"));
            converter.CookiesCollected += (sender, e) => collected.Add(e.Cookies);

            // Act
            await converter.ConvertAsync(options);

            // Assert
            var request = server.GetRequests(pageUrl).Single();
            StringAssert.Contains(request.GetHeader("Cookie"), "initial=i1");
            CollectionAssert.AreEqual(new[] { "initial=i1", "server=s1" },
                collected.Single().Select(cookie => cookie.ToString()).OrderBy(text => text, StringComparer.Ordinal).ToList());
        }

        /// <summary>
        /// The HTTP headers and the POST fields of the options are sent with the request of the page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HeadersAndPost_AreSent()
        {
            // Arrange
            var server  = TestServer.GetInstance();
            var pageUrl = IMAGEFOLDER + "/" + BLOCKSFILE + "?image-post-" + Guid.NewGuid().ToString("N");
            var options = new ImageOptions(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
            options.Height = 100;
            options.Requests.Headers.Add("X-Image-Test", "header-value");
            options.Requests.PostFields.Add(PostField.Text("field", "post value"));

            // Act
            await ConvertAsync(options);

            // Assert
            var request = server.GetRequests(pageUrl).Single();
            Assert.AreEqual("POST", request.Method);
            Assert.AreEqual("header-value", request.GetHeader("X-Image-Test"));
            Assert.AreEqual("field=post+value", System.Text.Encoding.UTF8.GetString(request.Body));
        }

        /// <summary>
        /// A local file outside the folder of the document is not loaded, with a warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_LocalFileOutsideFolder_IsBlockedWithWarning()
        {
            // Arrange
            var converter = new ImageConverter(TestBrowser.GetHost());
            var html      = "<!DOCTYPE html><html><body><img src=\"../" + LOADINGFOLDER + "/image.svg\"></body></html>";
            var options   = new ImageOptions(HtmlSource.FromHtml(html, TestPdf.GetPagePath(IMAGEFOLDER, string.Empty)));
            var warnings  = new List<string>();
            options.Height = 100;
            converter.Message += (sender, e) => warnings.Add(e.Message);

            // Act
            await converter.ConvertAsync(options);

            // Assert
            Assert.IsTrue(warnings.Any(warning => warning.Contains("image.svg")), string.Join(Environment.NewLine, warnings));
        }

        #endregion

        #region Timeout and cancellation

        /// <summary>
        /// The timeout expires while the page is loading
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_NoResponse_ThrowsTimeout()
        {
            // Arrange
            var options   = new ImageOptions(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.NORESPONSEROUTE)));
            var stopwatch = Stopwatch.StartNew();
            options.Timeout = TimeSpan.FromMilliseconds(SHORTTIMEOUTMILLISECONDS);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => ConvertAsync(options));

            // Assert
            Assert.AreEqual(ConversionError.Timeout, exception.Error);
            Assert.IsLessThan(MAXIMUMWAITMILLISECONDS, stopwatch.ElapsedMilliseconds);
        }

        /// <summary>
        /// The wait for the screenshot of another conversion is part of the timeout and can be cancelled; after the screenshot
        /// of the other conversion the capture goes on
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_WaitingForOtherScreenshot_ExpiresOrIsCancelled()
        {
            // Arrange
            var host          = TestBrowser.GetHost();
            var otherCapture  = new TaskCompletionSource<bool>();
            var expiring      = CreateColorOptions(COLORPAGE);
            var cancelled     = CreateColorOptions(COLORPAGE);
            var waiting       = CreateColorOptions(COLORPAGE);
            var heldLock      = host.RunScreenshotAsync(() => otherCapture.Task, CancellationToken.None);
            expiring.Timeout  = TimeSpan.FromMilliseconds(SHORTTIMEOUTMILLISECONDS);
            Task<byte[]> waitingImage;

            try
            {
                // Act
                var timeout = await Assert.ThrowsExactlyAsync<ConversionException>(() => ConvertAsync(expiring));

                using (var cancellation = new CancellationTokenSource(SHORTTIMEOUTMILLISECONDS))
                {
                    await Assert.ThrowsAsync<OperationCanceledException>(
                        () => new ImageConverter(host).ConvertAsync(cancelled, cancellation.Token));
                }

                waitingImage = ConvertAsync(waiting);
                await Task.Delay(SHORTTIMEOUTMILLISECONDS);

                // Assert
                Assert.AreEqual(ConversionError.Timeout, timeout.Error);
                Assert.IsFalse(waitingImage.IsCompleted);
            }
            finally
            {
                otherCapture.SetResult(true);
                await heldLock;
            }

            await AssertPixelsAsync(await waitingImage, ImageFormat.Png, (50, 50, _red));
        }

        #endregion

        #region Support

        /// <summary>
        /// Creates the options of a page in memory of 200 × 200 pixels
        /// </summary>
        /// <param name="html">HTML of the page</param>
        /// <returns>Options of the page</returns>
        private static ImageOptions CreateColorOptions(string html)
        {
            var result = new ImageOptions(HtmlSource.FromHtml(html));
            result.Width  = 200;
            result.Height = 200;

            return result;
        }

        #endregion

        #endregion
    }
}
