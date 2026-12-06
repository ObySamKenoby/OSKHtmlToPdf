using System;
using System.Globalization;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the options of headers and footers: default values, active header and validation
    /// </summary>
    [TestClass]
    public class HeaderFooterOptionsTests
    {
        #region Constants

        /// <summary>
        /// Name of the option passed to the validation, used in the messages
        /// </summary>
        private const string OPTIONNAME = "Header";

        #endregion

        #region Methods

        /// <summary>
        /// The defaults are no texts, Arial 12 pt, no line, spacing 0 mm and no HTML document: the header is not active
        /// </summary>
        [TestMethod]
        public void Constructor_Default_HasDefaultValuesAndIsNotActive()
        {
            // Act
            var header = new HeaderFooterOptions();

            // Assert
            Assert.IsNull(header.Left);
            Assert.IsNull(header.Center);
            Assert.IsNull(header.Right);
            Assert.AreEqual("Arial", header.FontName);
            Assert.AreEqual(12, header.FontSize);
            Assert.IsFalse(header.Line);
            Assert.AreEqual(new Length(0, LengthUnit.Millimeter), header.Spacing);
            Assert.IsNull(header.Html);
            Assert.IsFalse(header.HasText);
            Assert.IsFalse(header.IsActive);
        }

        /// <summary>
        /// A header with at least a text is active
        /// </summary>
        [TestMethod]
        [DataRow("left")]
        [DataRow("center")]
        [DataRow("right")]
        public void IsActive_OneText_ReturnsTrue(string zone)
        {
            // Arrange
            var header = new HeaderFooterOptions();
            SetText(header, zone, "[page]");

            // Act and assert
            Assert.IsTrue(header.HasText);
            Assert.IsTrue(header.IsActive);
        }

        /// <summary>
        /// Empty texts are not texts: the header stays inactive
        /// </summary>
        [TestMethod]
        public void IsActive_EmptyTexts_ReturnsFalse()
        {
            // Arrange
            var header = new HeaderFooterOptions { Left = string.Empty, Center = string.Empty, Right = string.Empty };

            // Act and assert
            Assert.IsFalse(header.HasText);
            Assert.IsFalse(header.IsActive);
        }

        /// <summary>
        /// A header with only the line is active
        /// </summary>
        [TestMethod]
        public void IsActive_OnlyLine_ReturnsTrue()
        {
            // Arrange
            var header = new HeaderFooterOptions { Line = true };

            // Act and assert
            Assert.IsTrue(header.IsActive);
        }

        /// <summary>
        /// A header with only an HTML document is active, without texts
        /// </summary>
        [TestMethod]
        public void IsActive_OnlyHtml_ReturnsTrue()
        {
            // Arrange
            var header = new HeaderFooterOptions { Html = HtmlSource.FromHtml("<p>Header</p>") };

            // Act and assert
            Assert.IsFalse(header.HasText);
            Assert.IsTrue(header.IsActive);
        }

        /// <summary>
        /// The default options are valid
        /// </summary>
        [TestMethod]
        public void Validate_Defaults_DoesNotThrow()
        {
            // Arrange
            var header = new HeaderFooterOptions();

            // Act and assert: no exception
            header.Validate(OPTIONNAME);
        }

        /// <summary>
        /// An HTML document with the line is valid: the line applies to HTML headers too
        /// </summary>
        [TestMethod]
        public void Validate_HtmlWithLine_DoesNotThrow()
        {
            // Arrange
            var header = new HeaderFooterOptions { Html = HtmlSource.FromHtml("<p>Header</p>"), Line = true };

            // Act and assert: no exception
            header.Validate(OPTIONNAME);
        }

        /// <summary>
        /// A text together with an HTML document is rejected, whichever the text, with the name of the option in the message
        /// </summary>
        [TestMethod]
        [DataRow("left")]
        [DataRow("center")]
        [DataRow("right")]
        public void Validate_TextAndHtml_ThrowsArgumentException(string zone)
        {
            // Arrange
            var header = new HeaderFooterOptions { Html = HtmlSource.FromHtml("<p>Header</p>") };
            SetText(header, zone, "Text");

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(() => header.Validate(OPTIONNAME));

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionHeaderFooterTextAndHtml, OPTIONNAME), exception.Message);
        }

        /// <summary>
        /// An empty text together with an HTML document is not a text, so it is valid
        /// </summary>
        [TestMethod]
        public void Validate_EmptyTextAndHtml_DoesNotThrow()
        {
            // Arrange
            var header = new HeaderFooterOptions { Html = HtmlSource.FromHtml("<p>Header</p>"), Left = string.Empty };

            // Act and assert: no exception
            header.Validate(OPTIONNAME);
        }

        /// <summary>
        /// A missing or blank font name is rejected
        /// </summary>
        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("  ")]
        public void Validate_BlankFontName_ThrowsArgumentException(string? fontName)
        {
            // Arrange
            var header = new HeaderFooterOptions { FontName = fontName! };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(() => header.Validate(OPTIONNAME));

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionFontNameEmpty, OPTIONNAME), exception.Message);
        }

        /// <summary>
        /// A font size that is not a number greater than zero is rejected
        /// </summary>
        [TestMethod]
        [DataRow(0d)]
        [DataRow(-1d)]
        [DataRow(double.NaN)]
        [DataRow(double.PositiveInfinity)]
        public void Validate_InvalidFontSize_ThrowsArgumentException(double fontSize)
        {
            // Arrange
            var header = new HeaderFooterOptions { FontSize = fontSize };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(() => header.Validate(OPTIONNAME));

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionFontSizeNotPositive, OPTIONNAME), exception.Message);
        }

        /// <summary>
        /// A spacing not set is rejected with the full name of the option
        /// </summary>
        [TestMethod]
        public void Validate_NullSpacing_ThrowsArgumentException()
        {
            // Arrange
            var header = new HeaderFooterOptions { Spacing = null! };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(() => header.Validate(OPTIONNAME));

            // Assert
            Assert.AreEqual(
                string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing, OPTIONNAME + ".Spacing"), exception.Message);
        }

        /// <summary>
        /// A negative spacing is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NegativeSpacing_ThrowsArgumentException()
        {
            // Arrange
            var header = new HeaderFooterOptions { Spacing = Length.Parse("-1mm") };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(() => header.Validate(OPTIONNAME));

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionSpacingNegative, OPTIONNAME), exception.Message);
        }

        /// <summary>
        /// A positive spacing is valid
        /// </summary>
        [TestMethod]
        public void Validate_PositiveSpacing_DoesNotThrow()
        {
            // Arrange
            var header = new HeaderFooterOptions { Spacing = Length.Parse("5mm") };

            // Act and assert: no exception
            header.Validate(OPTIONNAME);
        }

        /// <summary>
        /// Sets one of the three texts of a header
        /// </summary>
        /// <param name="header">Header to change</param>
        /// <param name="zone">Text to set: left, center or right</param>
        /// <param name="text">Value of the text</param>
        private static void SetText(HeaderFooterOptions header, string zone, string text)
        {
            switch (zone)
            {
                case "left":
                    header.Left = text;
                    break;

                case "center":
                    header.Center = text;
                    break;

                default:
                    header.Right = text;
                    break;
            }
        }

        #endregion
    }
}
