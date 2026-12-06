using System;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the crop area: default values and validation
    /// </summary>
    [TestClass]
    public class CropAreaTests
    {
        #region Methods

        /// <summary>
        /// The default crop area keeps the whole page: from the top left corner to the edges of the page
        /// </summary>
        [TestMethod]
        public void Constructor_Default_KeepsWholePage()
        {
            // Act
            var crop = new CropArea();

            // Assert
            Assert.AreEqual(0, crop.X);
            Assert.AreEqual(0, crop.Y);
            Assert.IsNull(crop.Width);
            Assert.IsNull(crop.Height);
        }

        /// <summary>
        /// Coordinates not negative and positive or missing dimensions are valid
        /// </summary>
        [TestMethod]
        [DataRow(0, 0, null, null)]
        [DataRow(10, 20, 1, 1)]
        [DataRow(5, 0, 100, null)]
        [DataRow(0, 5, null, 100)]
        public void Validate_ValidArea_DoesNotThrow(int x, int y, int? width, int? height)
        {
            // Arrange
            var crop = new CropArea(x, y, width, height);

            // Act and assert: no exception
            crop.Validate();
        }

        /// <summary>
        /// Negative coordinates and dimensions not greater than zero are rejected
        /// </summary>
        [TestMethod]
        [DataRow(-1, 0, null, null)]
        [DataRow(0, -1, null, null)]
        [DataRow(0, 0, 0, null)]
        [DataRow(0, 0, null, 0)]
        [DataRow(0, 0, -5, 10)]
        public void Validate_InvalidArea_ThrowsArgumentException(int x, int y, int? width, int? height)
        {
            // Arrange
            var crop = new CropArea(x, y, width, height);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(crop.Validate);
        }

        #endregion
    }
}
