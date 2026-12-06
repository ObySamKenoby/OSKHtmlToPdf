using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using OSKHtmlToPdf.Image;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using OSKHtmlToPdf.Tests.TestSupport;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of integration of the smart width and of the zoom of the images, also with the crop
    /// </summary>
    /// <remarks>
    /// <c>wide.html</c> has a minimum width of 1500 pixels, with blocks of 100 × 100 pixels at (0, 0) red and (1400, 0) blue and
    /// a table of five columns of 300 pixels.
    /// </remarks>
    public partial class ImageConverterTests
    {
        #region Constants

        /// <summary>
        /// Page wider than the default window
        /// </summary>
        private const string WIDEFILE = "wide.html";

        /// <summary>
        /// Minimum width of the page wider than the default window
        /// </summary>
        private const int WIDEWIDTH = 1500;

        /// <summary>
        /// Page with an element that follows the window and stays 100 pixels wider than it: it grows at each widening
        /// </summary>
        private const string GROWINGPAGE =
            "<!DOCTYPE html><html><body style=\"margin:0\"><div style=\"width:calc(100vw + 100px);height:50px\"></div></body></html>";

        #endregion

        #region Methods

        #region Smart width

        /// <summary>
        /// With the smart width the window is widened to the content: the image is as wide as the page, with the block at the
        /// right edge
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_SmartWidthWithWideContent_WidensToContent()
        {
            // Arrange
            var options = CreateOptions(WIDEFILE, false);
            options.Height = 200;

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, WIDEWIDTH, 200);
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _red), (1450, 50, _blue), (1350, 50, _white));
        }

        /// <summary>
        /// Without the smart width the content beyond the window is cut
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_SmartWidthDisabledWithWideContent_IsCutAtWidth()
        {
            // Arrange
            var options = CreateOptions(WIDEFILE, true);
            options.Height     = 200;
            options.SmartWidth = false;

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH, 200);
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _red), (1010, 50, _white));
        }

        /// <summary>
        /// An element 100vw wide, without margins, fits in the window: no widening and no warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_SmartWidthWithViewportWideContent_KeepsWidth()
        {
            // Arrange
            var html     = "<!DOCTYPE html><html><body style=\"margin:0\"><div style=\"width:100vw;height:50px\"></div></body></html>";
            var options  = new ImageOptions(HtmlSource.FromHtml(html));
            var warnings = new List<string>();
            options.Height = 100;

            // Act
            var image = await ConvertCollectingWarningsAsync(options, warnings);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH, 100);
            Assert.IsEmpty(warnings);
        }

        /// <summary>
        /// Content that grows with the window stops after the maximum number of widenings, with a warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_SmartWidthWithGrowingContent_StopsWithWarning()
        {
            // Arrange
            var options       = new ImageOptions(HtmlSource.FromHtml(GROWINGPAGE));
            var warnings      = new List<string>();
            var expectedWidth = DEFAULTWIDTH + SmartWidth.MAXIMUMWIDENINGS * 100;
            options.Height = 100;

            // Act
            var image = await ConvertCollectingWarningsAsync(options, warnings);

            // Assert
            AssertHeader(image, ImageFormat.Png, expectedWidth, 100);
            CollectionAssert.AreEqual(new[]
            {
                string.Format(CultureInfo.CurrentCulture, Messages.SmartWidthNotStable, options.Source, SmartWidth.MAXIMUMWIDENINGS,
                              expectedWidth),
            }, warnings);
        }

        /// <summary>
        /// Content wider than the limit of the size widens the window up to the limit, with a warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_SmartWidthWithContentBeyondLimit_StopsAtLimitWithWarning()
        {
            // Arrange
            var html     = "<!DOCTYPE html><html><body style=\"margin:0\"><div style=\"width:20000px;height:50px\"></div></body></html>";
            var options  = new ImageOptions(HtmlSource.FromHtml(html));
            var warnings = new List<string>();
            options.Height = 100;

            // Act
            var image = await ConvertCollectingWarningsAsync(options, warnings);

            // Assert
            AssertHeader(image, ImageFormat.Png, ImageOptions.MAXIMUMSIZE, 100);
            CollectionAssert.AreEqual(new[]
            {
                string.Format(CultureInfo.CurrentCulture, Messages.SmartWidthLimitReached, options.Source, ImageOptions.MAXIMUMSIZE),
            }, warnings);
        }

        #endregion

        #region Zoom

        /// <summary>
        /// With zoom 2 the image keeps the width of the options and a block of 100 CSS pixels takes 200 pixels of the image
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_Zoom_ScalesContentInImage()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Height     = 400;
            options.SmartWidth = false;
            options.Web.Zoom   = 2;

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH, 400);
            await AssertPixelsAsync(image, ImageFormat.Png, (190, 190, _red), (210, 50, _white), (50, 210, _white));
        }

        /// <summary>
        /// With zoom 0.5 the full page is half the height of the document, laid out on a window twice as wide
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ZoomBelowOneFullPage_ReturnsHalfHeight()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Web.Zoom = 0.5;

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH, BLOCKSHEIGHT / 2);
            await AssertPixelsAsync(image, ImageFormat.Png,
                (25, 25, _red), (275, 525, _blue), (475, 1475, _green), (60, 25, _white));
        }

        /// <summary>
        /// With the zoom the smart width widens the window in CSS pixels, and the image is wider in proportion
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ZoomWithSmartWidth_WidensInCssPixels()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Height   = 400;
            options.Web.Zoom = 2;

            // Act
            var image = await ConvertAsync(options);

            // Assert: the page of the blocks is 1000 CSS pixels wide, more than the 512 of the window
            AssertHeader(image, ImageFormat.Png, 2000, 400);
            await AssertPixelsAsync(image, ImageFormat.Png, (190, 190, _red), (1990, 10, _white));
        }

        /// <summary>
        /// With the zoom the crop is in pixels of the image
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ZoomWithCrop_CropsInImagePixels()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.SmartWidth = false;
            options.Web.Zoom   = 2;
            options.Crop       = new CropArea(180, 180, 40, 40);

            // Act
            var image = await ConvertAsync(options);

            // Assert: the red block ends at 200 pixels of the image
            AssertHeader(image, ImageFormat.Png, 40, 40);
            await AssertPixelsAsync(image, ImageFormat.Png, (10, 10, _red), (30, 30, _white), (30, 10, _white));
        }

        /// <summary>
        /// The scripts of the page see the final window during the loading: width in CSS pixels and device pixel ratio
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_Zoom_ScriptsSeeFinalWindow()
        {
            // Arrange
            var html    = "<!DOCTYPE html><html><body style=\"margin:0\"><script>document.body.style.background ="
                          + " window.innerWidth === 512 && window.devicePixelRatio === 2 ? 'rgb(0,0,255)' : 'rgb(255,0,0)';"
                          + "</script></body></html>";
            var options = new ImageOptions(HtmlSource.FromHtml(html));
            options.Height     = 100;
            options.SmartWidth = false;
            options.Web.Zoom   = 2;

            // Act
            var image = await ConvertAsync(options);

            // Assert
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _blue));
        }

        #endregion

        #region Support

        /// <summary>
        /// Converts with the shared browser collecting the warnings
        /// </summary>
        /// <param name="options">Options of the image</param>
        /// <param name="warnings">Receives the texts of the warnings</param>
        /// <returns>Content of the image</returns>
        private static Task<byte[]> ConvertCollectingWarningsAsync(ImageOptions options, List<string> warnings)
        {
            var converter = new ImageConverter(TestBrowser.GetHost());

            converter.Message += (sender, e) =>
            {
                if (e.Level == MessageLevel.Warning)
                {
                    lock (warnings)
                    {
                        warnings.Add(e.Message);
                    }
                }
            };

            return converter.ConvertAsync(options);
        }

        #endregion

        #endregion
    }
}
