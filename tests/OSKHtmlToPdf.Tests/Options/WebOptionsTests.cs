using System;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the rendering options: default values and validation of the zoom
    /// </summary>
    [TestClass]
    public class WebOptionsTests
    {
        #region Methods

        /// <summary>
        /// The defaults are JavaScript enabled, background printed, screen media type, zoom 1, no user style sheet
        /// </summary>
        [TestMethod]
        public void Constructor_Default_HasDefaultValues()
        {
            // Act
            var options = new WebOptions();

            // Assert
            Assert.IsTrue(options.EnableJavaScript);
            Assert.IsTrue(options.Background);
            Assert.AreEqual(MediaType.Screen, options.MediaType);
            Assert.AreEqual(1.0, options.Zoom);
            Assert.IsNull(options.UserStyleSheet);
        }

        /// <summary>
        /// The limits of the range accepted by Chromium are valid
        /// </summary>
        [TestMethod]
        [DataRow(WebOptions.MINIMUMZOOM)]
        [DataRow(WebOptions.MAXIMUMZOOM)]
        public void Validate_ZoomAtLimit_DoesNotThrow(double zoom)
        {
            // Arrange
            var options = new WebOptions();
            options.Zoom = zoom;

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// A zoom outside the range accepted by Chromium is rejected
        /// </summary>
        [TestMethod]
        [DataRow(0.09)]
        [DataRow(2.01)]
        [DataRow(0.0)]
        [DataRow(double.NaN)]
        public void Validate_ZoomOutOfRange_ThrowsArgumentException(double zoom)
        {
            // Arrange
            var options = new WebOptions();
            options.Zoom = zoom;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        #endregion
    }
}
