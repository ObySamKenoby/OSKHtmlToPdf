using System;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the lengths: reading from text, conversions and invalid values
    /// </summary>
    [TestClass]
    public class LengthTests
    {
        #region Constants

        /// <summary>
        /// Tolerance of the comparisons between lengths
        /// </summary>
        private const double DELTA = 1e-9;

        #endregion

        #region Methods

        /// <summary>
        /// Valid texts are read with their value and unit; without a unit the value is in millimeters
        /// </summary>
        [TestMethod]
        [DataRow("10mm", 10.0, "mm")]
        [DataRow("1.5in", 1.5, "in")]
        [DataRow("20", 20.0, "mm")]
        [DataRow(" 2.54 CM ", 2.54, "cm")]
        [DataRow(".5pt", 0.5, "pt")]
        [DataRow("3.px", 3.0, "px")]
        [DataRow("-3mm", -3.0, "mm")]
        [DataRow("+4in", 4.0, "in")]
        public void Parse_ValidText_ReturnsValueAndUnit(string text, double expectedValue, string expectedSymbol)
        {
            // Act
            var length = Length.Parse(text);

            // Assert
            Assert.AreEqual(expectedValue, length.Value, DELTA);
            Assert.AreSame(LengthUnit.FromSymbol(expectedSymbol), length.Unit);
        }

        /// <summary>
        /// Texts that are not a number with a known unit are rejected, including the comma as decimal separator
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("   ")]
        [DataRow("mm")]
        [DataRow("abc")]
        [DataRow("10km")]
        [DataRow("1,5mm")]
        [DataRow("10mm5")]
        [DataRow("1e3mm")]
        [DataRow("10 mm mm")]
        public void TryParse_InvalidText_ReturnsFalse(string text)
        {
            // Act
            var parsed = Length.TryParse(text, out var length);

            // Assert
            Assert.IsFalse(parsed);
            Assert.IsNull(length);
        }

        /// <summary>
        /// A null text is not a length
        /// </summary>
        [TestMethod]
        public void TryParse_Null_ReturnsFalse()
        {
            // Act
            var parsed = Length.TryParse(null, out _);

            // Assert
            Assert.IsFalse(parsed);
        }

        /// <summary>
        /// A number too large for a double is rejected on every framework
        /// </summary>
        [TestMethod]
        public void TryParse_OverflowingNumber_ReturnsFalse()
        {
            // Arrange
            var text = new string('9', 400) + "mm";

            // Act
            var parsed = Length.TryParse(text, out _);

            // Assert
            Assert.IsFalse(parsed);
        }

        /// <summary>
        /// Parse reports an invalid text with a format exception
        /// </summary>
        [TestMethod]
        public void Parse_InvalidText_ThrowsFormatException()
        {
            // Act and assert
            Assert.ThrowsExactly<FormatException>(() => Length.Parse("10km"));
        }

        /// <summary>
        /// Lengths in different units convert to the same points when they are equal
        /// </summary>
        [TestMethod]
        [DataRow("25.4mm", 72.0)]
        [DataRow("2.54cm", 72.0)]
        [DataRow("1in", 72.0)]
        [DataRow("96px", 72.0)]
        [DataRow("10pt", 10.0)]
        public void ToPoints_Length_ReturnsPoints(string text, double expectedPoints)
        {
            // Arrange
            var length = Length.Parse(text);

            // Act
            var points = length.ToPoints();

            // Assert
            Assert.AreEqual(expectedPoints, points, DELTA);
        }

        /// <summary>
        /// The conversion to inches is the one used for the margins of the browser
        /// </summary>
        [TestMethod]
        public void ToInches_Millimeters_ReturnsInches()
        {
            // Arrange
            var length = new Length(50.8, LengthUnit.Millimeter);

            // Act
            var inches = length.ToInches();

            // Assert
            Assert.AreEqual(2.0, inches, DELTA);
        }

        /// <summary>
        /// A length that is not a finite number is rejected
        /// </summary>
        [TestMethod]
        [DataRow(double.NaN)]
        [DataRow(double.PositiveInfinity)]
        [DataRow(double.NegativeInfinity)]
        public void Constructor_NotFiniteValue_ThrowsArgumentOutOfRangeException(double value)
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Length(value, LengthUnit.Millimeter));
        }

        /// <summary>
        /// The text of a length is read back as the same length
        /// </summary>
        [TestMethod]
        public void ToString_Length_RoundTripsWithParse()
        {
            // Arrange
            var length = new Length(12.75, LengthUnit.Centimeter);

            // Act
            var text = length.ToString();

            // Assert
            Assert.AreEqual("12.75cm", text);
            Assert.AreEqual(length, Length.Parse(text));
        }

        #endregion
    }
}
