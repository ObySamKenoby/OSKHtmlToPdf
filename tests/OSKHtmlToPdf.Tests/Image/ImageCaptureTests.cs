using System.Collections.Generic;
using OSKHtmlToPdf.Image;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Image
{
    /// <summary>
    /// Tests on the parameters of the screenshot: format, quality, capture beyond the window and clip
    /// </summary>
    [TestClass]
    public class ImageCaptureTests
    {
        #region Methods

        /// <summary>
        /// The format is the name of the format; the quality is sent only for the lossy formats
        /// </summary>
        [TestMethod]
        [DataRow(0, "png", false)]
        [DataRow(1, "jpeg", true)]
        [DataRow(2, "webp", true)]
        public void CreateScreenshotParameters_Format_SendsQualityOnlyForLossyFormats(int formatId, string expectedFormat,
            bool expectedQuality)
        {
            // Arrange
            var options = new ImageOptions(HtmlSource.FromHtml("<p>Text</p>"));
            options.Format  = ImageFormat.FromId(formatId);
            options.Quality = 40;
            var area = CaptureArea.Calculate(100, 100, null, 1);

            // Act
            var parameters = ImageCapture.CreateScreenshotParameters(options, area);

            // Assert
            var found = parameters.TryGetValue("quality", out var quality);
            Assert.AreEqual(expectedFormat, parameters["format"]);
            Assert.AreEqual(expectedQuality, found);
            Assert.AreEqual(expectedQuality ? 40 : null, quality);
        }

        /// <summary>
        /// The capture is always beyond the window, with the clip of the area in CSS pixels and scale 1
        /// </summary>
        [TestMethod]
        public void CreateScreenshotParameters_Area_SendsClipInCssPixels()
        {
            // Arrange
            var options = new ImageOptions(HtmlSource.FromHtml("<p>Text</p>"));
            var area    = CaptureArea.Calculate(1000, 3000, new CropArea(100, 200, 300, 400), 2);

            // Act
            var parameters = ImageCapture.CreateScreenshotParameters(options, area);

            // Assert
            var clip = (IDictionary<string, object>)parameters["clip"];
            Assert.IsTrue((bool)parameters["captureBeyondViewport"]);
            Assert.AreEqual(50.0, clip["x"]);
            Assert.AreEqual(100.0, clip["y"]);
            Assert.AreEqual(150.0, clip["width"]);
            Assert.AreEqual(200.0, clip["height"]);
            Assert.AreEqual(1, clip["scale"]);
        }

        /// <summary>
        /// The window in CSS pixels is the window in pixels of the image divided by the zoom, rounded up; for the full page its
        /// height is the height of a screen
        /// </summary>
        [TestMethod]
        [DataRow(1024, null, 1.0, 1024, 768)]
        [DataRow(1024, null, 2.0, 512, 384)]
        [DataRow(800, 600, 0.5, 1600, 1200)]
        [DataRow(1024, 100, 0.3, 3414, 334)]
        public void GetWindow_Zoom_ReturnsWindowInCssPixels(int width, int? height, double zoom, int expectedWidth,
            int expectedHeight)
        {
            // Arrange
            var options = new ImageOptions(HtmlSource.FromHtml("<p>Text</p>"));
            options.Width    = width;
            options.Height   = height;
            options.Web.Zoom = zoom;

            // Act
            var window = ImageCapture.GetWindow(options);

            // Assert
            Assert.AreEqual(expectedWidth, window.Width);
            Assert.AreEqual(expectedHeight, window.Height);
        }

        #endregion
    }
}
