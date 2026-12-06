using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the margins: default values and constructors
    /// </summary>
    [TestClass]
    public class MarginsTests
    {
        #region Methods

        /// <summary>
        /// The default margins are 10 mm on every side, as in wkhtmltopdf without headers and footers
        /// </summary>
        [TestMethod]
        public void Constructor_Default_TenMillimetersOnEverySide()
        {
            // Arrange
            var expected = new Length(10, LengthUnit.Millimeter);

            // Act
            var margins = new Margins();

            // Assert
            Assert.AreEqual(expected, margins.Top);
            Assert.AreEqual(expected, margins.Right);
            Assert.AreEqual(expected, margins.Bottom);
            Assert.AreEqual(expected, margins.Left);
        }

        /// <summary>
        /// The values of the sides are assigned in the order of CSS: top, right, bottom, left
        /// </summary>
        [TestMethod]
        public void Constructor_FourSides_AssignedInCssOrder()
        {
            // Act
            var margins = new Margins(Length.Parse("1mm"), Length.Parse("2mm"), Length.Parse("3mm"), Length.Parse("4mm"));

            // Assert
            Assert.AreEqual(Length.Parse("1mm"), margins.Top);
            Assert.AreEqual(Length.Parse("2mm"), margins.Right);
            Assert.AreEqual(Length.Parse("3mm"), margins.Bottom);
            Assert.AreEqual(Length.Parse("4mm"), margins.Left);
        }

        #endregion
    }
}
