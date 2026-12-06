using OSKHtmlToPdf.Image;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Image
{
    /// <summary>
    /// Tests on the captured area: page without crop, crop inside, across and outside the page, missing dimensions, zoom and
    /// limit of the size
    /// </summary>
    [TestClass]
    public class CaptureAreaTests
    {
        #region Constants

        /// <summary>
        /// Size of the page of the tests, in pixels of the image
        /// </summary>
        private const int PAGEWIDTH  = 1024;
        private const int PAGEHEIGHT = 3000;

        /// <summary>
        /// Tolerance of the comparisons between CSS pixels
        /// </summary>
        private const double DELTA = 1e-9;

        #endregion

        #region Methods

        /// <summary>
        /// Without a crop the area is the whole page, from the top left corner
        /// </summary>
        [TestMethod]
        public void Calculate_NoCrop_ReturnsWholePage()
        {
            // Act
            var area = CaptureArea.Calculate(PAGEWIDTH, PAGEHEIGHT, null, 1);

            // Assert
            AssertArea(area, 0, 0, PAGEWIDTH, PAGEHEIGHT);
        }

        /// <summary>
        /// A crop inside the page is kept as it is
        /// </summary>
        [TestMethod]
        public void Calculate_CropInsidePage_ReturnsCrop()
        {
            // Arrange
            var crop = new CropArea(100, 200, 300, 400);

            // Act
            var area = CaptureArea.Calculate(PAGEWIDTH, PAGEHEIGHT, crop, 1);

            // Assert
            AssertArea(area, 100, 200, 300, 400);
        }

        /// <summary>
        /// A crop across the edges of the page is limited to the page
        /// </summary>
        [TestMethod]
        public void Calculate_CropAcrossPage_IsLimitedToPage()
        {
            // Arrange
            var crop = new CropArea(1000, 2900, 500, 500);

            // Act
            var area = CaptureArea.Calculate(PAGEWIDTH, PAGEHEIGHT, crop, 1);

            // Assert
            AssertArea(area, 1000, 2900, 24, 100);
        }

        /// <summary>
        /// The missing dimensions of the crop go to the edges of the page
        /// </summary>
        [TestMethod]
        [DataRow(null, null, 924, 2950)]
        [DataRow(50, null, 50, 2950)]
        [DataRow(null, 60, 924, 60)]
        public void Calculate_CropWithoutDimensions_GoesToEdges(int? width, int? height, int expectedWidth, int expectedHeight)
        {
            // Arrange
            var crop = new CropArea(100, 50, width, height);

            // Act
            var area = CaptureArea.Calculate(PAGEWIDTH, PAGEHEIGHT, crop, 1);

            // Assert
            AssertArea(area, 100, 50, expectedWidth, expectedHeight);
        }

        /// <summary>
        /// Very large dimensions of the crop do not overflow
        /// </summary>
        [TestMethod]
        public void Calculate_CropWithMaximumDimensions_IsLimitedToPage()
        {
            // Arrange
            var crop = new CropArea(10, 10, int.MaxValue, int.MaxValue);

            // Act
            var area = CaptureArea.Calculate(PAGEWIDTH, PAGEHEIGHT, crop, 1);

            // Assert
            AssertArea(area, 10, 10, PAGEWIDTH - 10, PAGEHEIGHT - 10);
        }

        /// <summary>
        /// A crop outside the page leaves an empty image: the capture fails
        /// </summary>
        [TestMethod]
        [DataRow(PAGEWIDTH, 0)]
        [DataRow(0, PAGEHEIGHT)]
        [DataRow(5000, 5000)]
        public void Calculate_CropOutsidePage_ThrowsCaptureFailed(int x, int y)
        {
            // Arrange
            var crop = new CropArea(x, y, null, null);

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => CaptureArea.Calculate(PAGEWIDTH, PAGEHEIGHT, crop, 1));

            // Assert
            Assert.AreEqual(ConversionError.CaptureFailed, exception.Error);
        }

        /// <summary>
        /// With a zoom the area stays in pixels of the image, and the CSS pixels are divided by the zoom
        /// </summary>
        [TestMethod]
        public void Calculate_Zoom_ConvertsToCssPixels()
        {
            // Arrange
            var crop = new CropArea(100, 50, 200, 300);

            // Act
            var area = CaptureArea.Calculate(PAGEWIDTH, PAGEHEIGHT, crop, 2);

            // Assert
            AssertArea(area, 100, 50, 200, 300);
            Assert.AreEqual(2.0, area.Scale);
            Assert.AreEqual(50.0, area.CssX, DELTA);
            Assert.AreEqual(25.0, area.CssY, DELTA);
            Assert.AreEqual(100.0, area.CssWidth, DELTA);
            Assert.AreEqual(150.0, area.CssHeight, DELTA);
        }

        /// <summary>
        /// An area up to the limit of the browser is accepted
        /// </summary>
        [TestMethod]
        public void Calculate_AreaAtLimit_ReturnsArea()
        {
            // Act
            var area = CaptureArea.Calculate(ImageOptions.MAXIMUMSIZE, ImageOptions.MAXIMUMSIZE, null, 1);

            // Assert
            AssertArea(area, 0, 0, ImageOptions.MAXIMUMSIZE, ImageOptions.MAXIMUMSIZE);
        }

        /// <summary>
        /// An area beyond the limit of the browser fails, unless the crop brings it within the limit
        /// </summary>
        [TestMethod]
        [DataRow(null, true)]
        [DataRow(ImageOptions.MAXIMUMSIZE, false)]
        public void Calculate_PageBeyondLimit_ThrowsUnlessCropped(int? cropHeight, bool expectedError)
        {
            // Arrange
            var crop  = new CropArea(0, 100, null, cropHeight);
            var error = (ConversionError?)null;

            // Act
            try
            {
                CaptureArea.Calculate(PAGEWIDTH, 40000, crop, 1);
            }
            catch (ConversionException ex)
            {
                error = ex.Error;
            }

            // Assert
            Assert.AreEqual(expectedError ? ConversionError.CaptureFailed : null, error);
        }

        /// <summary>
        /// The lengths of the page in CSS pixels become pixels of the image rounded up, without the errors of the floating
        /// point multiplication
        /// </summary>
        [TestMethod]
        [DataRow(3000.0, 1.0, 3000)]
        [DataRow(3000.2, 1.0, 3001)]
        [DataRow(1500.0, 2.0, 3000)]
        [DataRow(30.0, 0.1, 3)]
        [DataRow(1001.0, 1.5, 1502)]
        [DataRow(0.0, 1.0, 0)]
        public void ToImagePixels_CssLength_ReturnsRoundedUp(double cssPixels, double scale, int expected)
        {
            // Act
            var result = CaptureArea.ToImagePixels(cssPixels, scale);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The lengths in pixels of the image become whole CSS pixels rounded up, so the window covers the whole image, without
        /// the errors of the floating point division
        /// </summary>
        [TestMethod]
        [DataRow(1024, 1.0, 1024)]
        [DataRow(1024, 2.0, 512)]
        [DataRow(1024, 0.5, 2048)]
        [DataRow(1024, 0.3, 3414)]
        [DataRow(768, 0.7, 1098)]
        [DataRow(3, 0.1, 30)]
        [DataRow(1, 2.0, 1)]
        public void ToCssPixels_ImageLength_ReturnsRoundedUp(int imagePixels, double scale, int expected)
        {
            // Act
            var result = CaptureArea.ToCssPixels(imagePixels, scale);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The maximum length in CSS pixels is the limit of the size divided by the zoom, rounded down
        /// </summary>
        [TestMethod]
        [DataRow(1.0, ImageOptions.MAXIMUMSIZE)]
        [DataRow(2.0, 8192)]
        [DataRow(0.5, 32768)]
        [DataRow(0.3, 54613)]
        [DataRow(0.1, 163840)]
        public void GetMaximumCssPixels_Zoom_ReturnsLimitInCssPixels(double scale, int expected)
        {
            // Act
            var result = CaptureArea.GetMaximumCssPixels(scale);

            // Assert
            Assert.AreEqual(expected, result);
            Assert.IsLessThanOrEqualTo(ImageOptions.MAXIMUMSIZE, CaptureArea.ToImagePixels(result, scale));
        }

        /// <summary>
        /// Checks the rectangle of an area in pixels of the image
        /// </summary>
        /// <param name="area">Area to check</param>
        /// <param name="x">Expected left edge</param>
        /// <param name="y">Expected top edge</param>
        /// <param name="width">Expected width</param>
        /// <param name="height">Expected height</param>
        private static void AssertArea(CaptureArea area, int x, int y, int width, int height)
        {
            Assert.AreEqual(x, area.X);
            Assert.AreEqual(y, area.Y);
            Assert.AreEqual(width, area.Width);
            Assert.AreEqual(height, area.Height);
        }

        #endregion
    }
}
