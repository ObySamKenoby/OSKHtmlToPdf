using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of integration of the conversion to image: formats, full page and fixed height, crop, transparency, quality,
    /// outputs and events
    /// </summary>
    /// <remarks>
    /// The test pages are in Pages/Image: <c>blocks.html</c> is a page 3000 pixels high with blocks of 100 × 100 pixels at
    /// (0, 0) red, (500, 1000) blue and (900, 2900) green; <c>viewport.html</c> has a red section 100vh high, a blue element
    /// fixed at the top right corner and green content; <c>background.html</c> has a yellow background declared by the page.
    /// </remarks>
    [TestClass]
    public partial class ImageConverterTests
    {
        #region Constants

        /// <summary>
        /// Folder of the test pages of the images, relative to the pages and to the server
        /// </summary>
        private const string IMAGEFOLDER = "Image";

        /// <summary>
        /// Test pages
        /// </summary>
        private const string BLOCKSFILE     = "blocks.html";
        private const string VIEWPORTFILE   = "viewport.html";
        private const string BACKGROUNDFILE = "background.html";

        /// <summary>
        /// Default width of the image, and height of the page of the blocks
        /// </summary>
        private const int DEFAULTWIDTH = 1024;
        private const int BLOCKSHEIGHT = 3000;

        /// <summary>
        /// Height of the window for the layout of the full page
        /// </summary>
        private const int FULLPAGEWINDOWHEIGHT = 768;

        /// <summary>
        /// Maximum difference of each component of the colors in the lossy formats
        /// </summary>
        private const int LOSSYTOLERANCE = 24;

        #endregion

        #region Fields

        private static readonly ImagePixel _red    = new(255, 0, 0);
        private static readonly ImagePixel _blue   = new(0, 0, 255);
        private static readonly ImagePixel _green  = new(0, 128, 0);
        private static readonly ImagePixel _yellow = new(255, 255, 0);
        private static readonly ImagePixel _white  = new(255, 255, 255);

        #endregion

        #region Methods

        #region Formats and size

        /// <summary>
        /// The local page of the blocks becomes a full page image in the three formats, with the blocks in their positions
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(2)]
        public async Task ConvertAsync_LocalPage_ReturnsFullPageInFormat(int formatId)
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Format = ImageFormat.FromId(formatId);

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, options.Format, DEFAULTWIDTH, BLOCKSHEIGHT);
            await AssertPixelsAsync(image, options.Format,
                (50, 50, _red), (550, 1050, _blue), (950, 2950, _green), (1010, 50, _white), (50, 2990, _white));
        }

        /// <summary>
        /// A page of the test server becomes an image like the local page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_PageUrl_ReturnsFullPage()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, true);

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH, BLOCKSHEIGHT);
            await AssertPixelsAsync(image, ImageFormat.Png, (550, 1050, _blue), (950, 2950, _green));
        }

        /// <summary>
        /// With a fixed height the image is the window from the top of the page, with the width of the options
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_FixedHeight_ReturnsWindowFromTop()
        {
            // Arrange: without the smart width, which would widen the window to the 1000 pixels of the page
            var options = CreateOptions(BLOCKSFILE, false);
            options.Width      = 800;
            options.Height     = 500;
            options.SmartWidth = false;

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, 800, 500);
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _red), (790, 490, _white));
        }

        /// <summary>
        /// A page shorter than the window gives a full page image as high as the window
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ShortPage_ReturnsWindowHeight()
        {
            // Arrange
            var options = new ImageOptions(HtmlSource.FromHtml("<p>Short</p>"));

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH, FULLPAGEWINDOWHEIGHT);
        }

        /// <summary>
        /// The full page is captured beyond the window without a new layout: 100vh stays the height of the window, and the
        /// element fixed at the top appears once, at the top of the page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_FullPageWithViewportUnits_KeepsLayoutOfWindow()
        {
            // Arrange
            var options = CreateOptions(VIEWPORTFILE, false);

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH, FULLPAGEWINDOWHEIGHT + 2000);
            await AssertPixelsAsync(image, ImageFormat.Png,
                (10, FULLPAGEWINDOWHEIGHT - 5, _red), (10, FULLPAGEWINDOWHEIGHT + 5, _green), (1010, 10, _blue),
                (1010, FULLPAGEWINDOWHEIGHT + 10, _green), (1010, FULLPAGEWINDOWHEIGHT + 1990, _green));
        }

        /// <summary>
        /// A page scrolled by a script is captured from the top of the page all the same
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ScrolledPage_CapturesFromTopOfPage()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Height = 400;
            options.Load.RunScripts.Add("window.scrollTo(0, 1000)");

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH, 400);
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _red));
        }

        /// <summary>
        /// Without the smart width the content wider than the window is cut at the width of the options
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ContentWiderThanWindow_IsCutAtWidth()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Width      = 600;
            options.Height     = 300;
            options.SmartWidth = false;

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, 600, 300);
        }

        /// <summary>
        /// A full page higher than the limit of the browser fails, and the same page cropped within the limit is captured
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_PageHigherThanLimit_ThrowsCaptureFailedUnlessCropped()
        {
            // Arrange
            var html    = "<!DOCTYPE html><html><body style=\"margin:0\"><div style=\"height:20000px\"></div>"
                          + "<div style=\"height:100px;background:rgb(0,0,255)\"></div></body></html>";
            var options = new ImageOptions(HtmlSource.FromHtml(html));
            var cropped = new ImageOptions(HtmlSource.FromHtml(html));
            cropped.Crop = new CropArea(0, 19900, 100, 200);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => ConvertAsync(options));
            var image     = await ConvertAsync(cropped);

            // Assert
            Assert.AreEqual(ConversionError.CaptureFailed, exception.Error);
            StringAssert.Contains(exception.Message, ImageOptions.MAXIMUMSIZE.ToString());
            AssertHeader(image, ImageFormat.Png, 100, 200);
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _white), (50, 150, _blue));
        }

        #endregion

        #region Crop

        /// <summary>
        /// A crop inside the page gives the rectangle of the page: the blue block in its own position
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_CropInsidePage_ReturnsRectangle()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Crop = new CropArea(450, 950, 200, 150);

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, 200, 150);
            await AssertPixelsAsync(image, ImageFormat.Png, (10, 10, _white), (60, 60, _blue), (140, 140, _blue), (160, 60, _white));
        }

        /// <summary>
        /// A crop across the bottom right corner of the page is limited to the page; the missing dimensions go to the edges
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_CropAcrossPage_IsLimitedToPage()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Crop = new CropArea(900, 2900, null, 500);

            // Act
            var image = await ConvertAsync(options);

            // Assert
            AssertHeader(image, ImageFormat.Png, DEFAULTWIDTH - 900, 100);
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _green));
        }

        /// <summary>
        /// A crop outside the page fails because the image would be empty
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_CropOutsidePage_ThrowsCaptureFailed()
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Crop = new CropArea(0, BLOCKSHEIGHT, null, null);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => ConvertAsync(options));

            // Assert
            Assert.AreEqual(ConversionError.CaptureFailed, exception.Error);
        }

        #endregion

        #region Background and quality

        /// <summary>
        /// With the transparency the default background has alpha 0 in PNG and WebP, and the page keeps its colors
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(0)]
        [DataRow(2)]
        public async Task ConvertAsync_Transparent_DefaultBackgroundHasNoAlpha(int formatId)
        {
            // Arrange
            var options = CreateOptions(BLOCKSFILE, false);
            options.Format      = ImageFormat.FromId(formatId);
            options.Transparent = true;

            // Act
            var image = await ConvertAsync(options);

            // Assert
            var pixels = await ImageProbe.ReadPixelsAsync(image, (50, 50), (300, 300));
            Assert.IsTrue(pixels[0].IsCloseTo(_red, ToleranceOf(options.Format)), pixels[0].ToString());
            Assert.AreEqual(0, pixels[1].Alpha);
        }

        /// <summary>
        /// The background declared by the page stays also with the transparency
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TransparentWithPageBackground_KeepsPageBackground()
        {
            // Arrange
            var options = CreateOptions(BACKGROUNDFILE, false);
            options.Transparent = true;

            // Act
            var image = await ConvertAsync(options);

            // Assert
            await AssertPixelsAsync(image, ImageFormat.Png, (50, 50, _red), (300, 300, _yellow));
        }

        /// <summary>
        /// With the dark color scheme the default background of the page is dark, as in a browser, and the transparency makes
        /// it transparent like the white one
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_DarkColorScheme_HasDarkDefaultBackgroundUnlessTransparent()
        {
            // Arrange
            var html        = "<!DOCTYPE html><html><head><meta name=\"color-scheme\" content=\"dark\"></head><body></body></html>";
            var options     = new ImageOptions(HtmlSource.FromHtml(html));
            var transparent = new ImageOptions(HtmlSource.FromHtml(html));
            transparent.Transparent = true;

            // Act
            var image            = await ConvertAsync(options);
            var transparentImage = await ConvertAsync(transparent);

            // Assert
            await AssertPixelsAsync(image, ImageFormat.Png, (300, 300, new ImagePixel(18, 18, 18)));
            Assert.AreEqual(0, (await ImageProbe.ReadPixelsAsync(transparentImage, (300, 300)))[0].Alpha);
        }

        /// <summary>
        /// A lower quality gives a smaller image in the lossy formats
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(1)]
        [DataRow(2)]
        public async Task ConvertAsync_LowQuality_ReturnsSmallerImage(int formatId)
        {
            // Arrange
            var low  = CreateGradientOptions(ImageFormat.FromId(formatId), 10);
            var high = CreateGradientOptions(ImageFormat.FromId(formatId), 94);

            // Act
            var lowImage  = await ConvertAsync(low);
            var highImage = await ConvertAsync(high);

            // Assert
            AssertHeader(lowImage, low.Format, 600, 400);
            Assert.IsLessThan(highImage.Length, lowImage.Length);
        }

        #endregion

        #region Outputs and events

        /// <summary>
        /// With the host already disposed the conversion fails with the error of the browser no longer running
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_DisposedHost_ThrowsBrowserDisconnected()
        {
            // Arrange
            var host = TestBrowser.LaunchNewHost();
            await host.DisposeAsync();
            var converter = new ImageConverter(host);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(
                () => converter.ConvertAsync(CreateOptions(BLOCKSFILE, false)));

            // Assert
            Assert.AreEqual(ConversionError.BrowserDisconnected, exception.Error);
        }

        /// <summary>
        /// The image is written to a stream, which stays open
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_Stream_WritesImage()
        {
            // Arrange
            var converter = new ImageConverter(TestBrowser.GetHost());
            var options   = CreateOptions(BLOCKSFILE, false);
            options.Height = 200;

            using (var stream = new MemoryStream())
            {
                // Act
                await converter.ConvertAsync(options, stream);

                // Assert
                Assert.IsTrue(stream.CanWrite);
                AssertHeader(stream.ToArray(), ImageFormat.Png, DEFAULTWIDTH, 200);
            }
        }

        /// <summary>
        /// The synchronous counterpart writes the image to a file, in the format of the options whatever the extension
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void Convert_File_WritesImageInFormatOfOptions()
        {
            // Arrange
            var converter = new ImageConverter(TestBrowser.GetHost());
            var options   = CreateOptions(BLOCKSFILE, false);
            var path      = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
            options.Format = ImageFormat.Jpeg;
            options.Height = 200;

            try
            {
                // Act
                converter.Convert(options, path);

                // Assert
                AssertHeader(File.ReadAllBytes(path), ImageFormat.Jpeg, DEFAULTWIDTH, 200);
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// A file that cannot be created fails with an output error, after the conversion
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_FileInMissingFolder_ThrowsOutputFailed()
        {
            // Arrange
            var converter = new ImageConverter(TestBrowser.GetHost());
            var options   = CreateOptions(BLOCKSFILE, false);
            var path      = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "image.png");
            options.Height = 100;

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(options, path));

            // Assert
            Assert.AreEqual(ConversionError.OutputFailed, exception.Error);
            Assert.IsFalse(File.Exists(path));
        }

        /// <summary>
        /// The conversion reports the loading and the capture, each with one step of progress
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_Events_ReportsLoadingAndCapture()
        {
            // Arrange
            var converter = new ImageConverter(TestBrowser.GetHost());
            var options   = CreateOptions(BLOCKSFILE, false);
            var phases    = new List<ConversionPhase>();
            var progress  = new List<string>();
            options.Height = 100;
            converter.PhaseChanged    += (sender, e) => phases.Add(e.Phase);
            converter.ProgressChanged += (sender, e) => progress.Add(e.Phase + " " + e.CompletedObjects + "/" + e.TotalObjects);

            // Act
            await converter.ConvertAsync(options);

            // Assert
            CollectionAssert.AreEqual(new[] { ConversionPhase.LoadingPages, ConversionPhase.CapturingImage }, phases);
            CollectionAssert.AreEqual(new[] { "LoadingPages 0/1", "LoadingPages 1/1", "CapturingImage 0/1", "CapturingImage 1/1" },
                progress);
        }

        /// <summary>
        /// The options are validated before the conversion starts
        /// </summary>
        [TestMethod]
        public async Task ConvertAsync_InvalidOptions_ThrowsArgumentException()
        {
            // Arrange
            var options = new ImageOptions(HtmlSource.FromHtml("<p>Text</p>"));
            options.Format      = ImageFormat.Jpeg;
            options.Transparent = true;

            // Act and assert: the host is not used, so a disposed host is enough
            var host = TestBrowser.LaunchNewHost();
            await host.DisposeAsync();
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => new ImageConverter(host).ConvertAsync(options));
        }

        #endregion

        #region Support

        /// <summary>
        /// Creates the options of a test page of the images
        /// </summary>
        /// <param name="fileName">Name of the page in the folder of the images</param>
        /// <param name="fromUrl">True for the URL of the test server, false for the local file</param>
        /// <returns>Options with the default values</returns>
        private static ImageOptions CreateOptions(string fileName, bool fromUrl)
        {
            var source = fromUrl
                ? HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(IMAGEFOLDER + "/" + fileName))
                : HtmlSource.FromFile(TestPdf.GetPagePath(IMAGEFOLDER, fileName));

            return new ImageOptions(source);
        }

        /// <summary>
        /// Creates the options of a page with gradients and text, where the quality changes the size of the image
        /// </summary>
        /// <param name="format">Lossy format</param>
        /// <param name="quality">Quality</param>
        /// <returns>Options of an image of 600 × 400 pixels</returns>
        private static ImageOptions CreateGradientOptions(ImageFormat format, int quality)
        {
            var html   = "<!DOCTYPE html><html><body style=\"margin:0\">"
                         + "<div style=\"height:300px;background:linear-gradient(45deg,red,blue,green,yellow)\"></div>"
                         + "<p style=\"font-size:30px\">Quality of the lossy formats</p></body></html>";
            var result = new ImageOptions(HtmlSource.FromHtml(html));
            result.Format  = format;
            result.Quality = quality;
            result.Width   = 600;
            result.Height  = 400;

            return result;
        }

        /// <summary>
        /// Converts with the shared browser
        /// </summary>
        /// <param name="options">Options of the image</param>
        /// <returns>Content of the image</returns>
        private static Task<byte[]> ConvertAsync(ImageOptions options)
            => new ImageConverter(TestBrowser.GetHost()).ConvertAsync(options);

        /// <summary>
        /// Gets the tolerance of the comparisons of the colors of a format
        /// </summary>
        /// <param name="format">Format of the image</param>
        /// <returns>0 for the lossless formats</returns>
        private static int ToleranceOf(ImageFormat format)
            => format.SupportsQuality ? LOSSYTOLERANCE : 0;

        /// <summary>
        /// Checks format and size of an image
        /// </summary>
        /// <param name="image">Content of the image</param>
        /// <param name="format">Expected format</param>
        /// <param name="width">Expected width</param>
        /// <param name="height">Expected height</param>
        private static void AssertHeader(byte[] image, ImageFormat format, int width, int height)
        {
            var header = ImageProbe.ReadHeader(image);

            Assert.IsNotNull(header);
            Assert.AreSame(format, header.Value.Format);
            Assert.AreEqual(width, header.Value.Width);
            Assert.AreEqual(height, header.Value.Height);
        }

        /// <summary>
        /// Checks the colors of some pixels of an image
        /// </summary>
        /// <param name="image">Content of the image</param>
        /// <param name="format">Format of the image, for the tolerance</param>
        /// <param name="expected">Coordinates and expected colors</param>
        /// <returns>Task completed when the pixels are checked</returns>
        private static async Task AssertPixelsAsync(byte[] image, ImageFormat format, params (int X, int Y, ImagePixel Color)[] expected)
        {
            var pixels    = await ImageProbe.ReadPixelsAsync(image, expected.Select(point => (point.X, point.Y)).ToArray());
            var tolerance = ToleranceOf(format);

            for (var index = 0; index < expected.Length; index++)
            {
                Assert.IsTrue(pixels[index].IsCloseTo(expected[index].Color, tolerance),
                    "Pixel (" + expected[index].X + ", " + expected[index].Y + "): expected " + expected[index].Color
                    + ", read " + pixels[index]);
            }
        }

        #endregion

        #endregion
    }
}
