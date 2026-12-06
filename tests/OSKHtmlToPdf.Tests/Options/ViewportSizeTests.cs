using System;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the viewport size: reading from text and invalid values
    /// </summary>
    [TestClass]
    public class ViewportSizeTests
    {
        #region Methods

        /// <summary>
        /// Valid texts are read with width and height
        /// </summary>
        [TestMethod]
        [DataRow("1280x1024", 1280, 1024)]
        [DataRow("800X600", 800, 600)]
        [DataRow(" 1 x 1 ", 1, 1)]
        public void Parse_ValidText_ReturnsWidthAndHeight(string text, int expectedWidth, int expectedHeight)
        {
            // Act
            var size = ViewportSize.Parse(text);

            // Assert
            Assert.AreEqual(expectedWidth, size.Width);
            Assert.AreEqual(expectedHeight, size.Height);
        }

        /// <summary>
        /// Texts without two positive integers separated by "x" are rejected
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("1280")]
        [DataRow("1280x")]
        [DataRow("0x600")]
        [DataRow("800x0")]
        [DataRow("-800x600")]
        [DataRow("800.5x600")]
        [DataRow("800*600")]
        [DataRow("99999999999x600")]
        public void TryParse_InvalidText_ReturnsFalse(string text)
        {
            // Act
            var parsed = ViewportSize.TryParse(text, out var size);

            // Assert
            Assert.IsFalse(parsed);
            Assert.IsNull(size);
        }

        /// <summary>
        /// Parse reports an invalid text with a format exception
        /// </summary>
        [TestMethod]
        public void Parse_InvalidText_ThrowsFormatException()
        {
            // Act and assert
            Assert.ThrowsExactly<FormatException>(() => ViewportSize.Parse("800"));
        }

        /// <summary>
        /// Width and height must be greater than zero
        /// </summary>
        [TestMethod]
        [DataRow(0, 600)]
        [DataRow(800, -1)]
        public void Constructor_NotPositiveDimension_ThrowsArgumentOutOfRangeException(int width, int height)
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ViewportSize(width, height));
        }

        /// <summary>
        /// The text of a size is read back as the same size
        /// </summary>
        [TestMethod]
        public void ToString_Size_RoundTripsWithParse()
        {
            // Arrange
            var size = new ViewportSize(1920, 1080);

            // Act
            var text = size.ToString();

            // Assert
            Assert.AreEqual("1920x1080", text);
            Assert.AreEqual(size, ViewportSize.Parse(text));
        }

        #endregion
    }
}
