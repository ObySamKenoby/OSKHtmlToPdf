using System;
using System.Globalization;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the options of a table of contents: default values and validation
    /// </summary>
    [TestClass]
    public class TableOfContentsOptionsTests
    {
        #region Methods

        /// <summary>
        /// The default options have the default title, links, dotted lines, shrink 0.8, indentation 4 mm and the default style
        /// sheet
        /// </summary>
        [TestMethod]
        public void Constructor_Default_HasDefaultValues()
        {
            // Act
            var options = new TableOfContentsOptions();

            // Assert
            Assert.IsNull(options.Title);
            Assert.IsTrue(options.Links);
            Assert.IsTrue(options.DottedLines);
            Assert.AreEqual(0.8, options.TextSizeShrink);
            Assert.AreEqual(new Length(4, LengthUnit.Millimeter), options.LevelIndentation);
            Assert.IsNull(options.StyleSheet);
            options.Validate();
        }

        /// <summary>
        /// A text size shrink that is not a finite number greater than zero is rejected
        /// </summary>
        /// <param name="shrink">Text size shrink</param>
        [TestMethod]
        [DataRow(0.0)]
        [DataRow(-0.5)]
        [DataRow(double.NaN)]
        [DataRow(double.PositiveInfinity)]
        public void Validate_InvalidTextSizeShrink_ThrowsArgumentException(double shrink)
        {
            // Arrange
            var options = new TableOfContentsOptions { TextSizeShrink = shrink };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

            // Assert
            Assert.AreEqual(Messages.OptionTocTextSizeShrinkInvalid, exception.Message);
        }

        /// <summary>
        /// A text size shrink greater than 1 enlarges the levels and is accepted, as an indentation of zero
        /// </summary>
        [TestMethod]
        public void Validate_LargeShrinkAndZeroIndentation_DoesNotThrow()
        {
            // Arrange
            var options = new TableOfContentsOptions { TextSizeShrink = 1.2, LevelIndentation = new Length(0, LengthUnit.Point) };

            // Act and assert
            options.Validate();
        }

        /// <summary>
        /// A negative indentation is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NegativeIndentation_ThrowsArgumentException()
        {
            // Arrange
            var options = new TableOfContentsOptions { LevelIndentation = new Length(-1, LengthUnit.Millimeter) };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

            // Assert
            Assert.AreEqual(Messages.OptionTocLevelIndentationNegative, exception.Message);
        }

        /// <summary>
        /// A null indentation, possible for a caller without nullable analysis, is rejected with the name of the option
        /// </summary>
        [TestMethod]
        public void Validate_NullIndentation_ThrowsArgumentException()
        {
            // Arrange
            var options = new TableOfContentsOptions { LevelIndentation = null! };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing,
                "TableOfContentsOptions.LevelIndentation"), exception.Message);
        }

        /// <summary>
        /// An empty path of the style sheet is rejected; its existence is checked by the conversion
        /// </summary>
        /// <param name="path">Path of the style sheet</param>
        [TestMethod]
        [DataRow("")]
        [DataRow("  ")]
        public void Validate_EmptyStyleSheet_ThrowsArgumentException(string path)
        {
            // Arrange
            var options = new TableOfContentsOptions { StyleSheet = path };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

            // Assert
            Assert.AreEqual(Messages.OptionTocStyleSheetEmpty, exception.Message);
        }

        /// <summary>
        /// A missing style sheet is not checked by the validation
        /// </summary>
        [TestMethod]
        public void Validate_MissingStyleSheet_DoesNotThrow()
        {
            // Arrange
            var options = new TableOfContentsOptions { StyleSheet = "missing.xsl" };

            // Act and assert
            options.Validate();
        }

        #endregion
    }
}
