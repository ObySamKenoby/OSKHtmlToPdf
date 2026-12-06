using OSKHtmlToPdf.Image;

namespace OSKHtmlToPdf.Tests.Image
{
    /// <summary>
    /// Tests on the choice of the widenings of the window of the smart width; the widening of the pages is tested in
    /// <see cref="ImageConverterTests"/>
    /// </summary>
    [TestClass]
    public class SmartWidthTests
    {
        #region Constants

        /// <summary>
        /// Maximum width of the window of the tests, in CSS pixels
        /// </summary>
        private const int MAXIMUMWIDTH = 16384;

        #endregion

        #region Methods

        /// <summary>
        /// Content that fits in the window needs no widening
        /// </summary>
        [TestMethod]
        [DataRow(1024, 1000)]
        [DataRow(1024, 1024)]
        public void GetNextWidth_ContentFits_ReturnsNull(int windowWidth, int contentWidth)
        {
            // Act
            var result = SmartWidth.GetNextWidth(windowWidth, contentWidth, MAXIMUMWIDTH);

            // Assert
            Assert.IsNull(result);
        }

        /// <summary>
        /// Content wider than the window widens the window to the content, up to the maximum
        /// </summary>
        [TestMethod]
        [DataRow(1024, 1500, 1500)]
        [DataRow(1024, 20000, MAXIMUMWIDTH)]
        [DataRow(MAXIMUMWIDTH - 1, 20000, MAXIMUMWIDTH)]
        public void GetNextWidth_ContentWider_ReturnsContentWidthWithinMaximum(int windowWidth, int contentWidth, int expected)
        {
            // Act
            var result = SmartWidth.GetNextWidth(windowWidth, contentWidth, MAXIMUMWIDTH);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// A window already at the maximum is not widened, also with wider content
        /// </summary>
        [TestMethod]
        [DataRow(MAXIMUMWIDTH)]
        [DataRow(MAXIMUMWIDTH + 1)]
        public void GetNextWidth_WindowAtMaximum_ReturnsNull(int windowWidth)
        {
            // Act
            var result = SmartWidth.GetNextWidth(windowWidth, 20000, MAXIMUMWIDTH);

            // Assert
            Assert.IsNull(result);
        }

        #endregion
    }
}
