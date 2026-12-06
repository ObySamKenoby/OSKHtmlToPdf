using System;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.HeaderFooter;

namespace OSKHtmlToPdf.Tests.Composition
{
    /// <summary>
    /// Tests of the printed strips of an object: part and page of the PDF of the strip of each page of the object
    /// </summary>
    [TestClass]
    public class PrintedStripTests
    {
        #region Methods

        /// <summary>
        /// The strip of a page is in the last part that starts at the page or before it, at the page of its PDF that follows
        /// the first page of the part by as many pages
        /// </summary>
        /// <param name="pageIndex">Index of the page in the object</param>
        /// <param name="expectedPart">Expected index of the part</param>
        /// <param name="expectedPdfPage">Expected index of the page in the PDF of the part</param>
        [TestMethod]
        [DataRow(0, 0, 3)]
        [DataRow(4, 0, 7)]
        [DataRow(5, 1, 0)]
        [DataRow(9, 1, 4)]
        [DataRow(10, 2, 0)]
        [DataRow(12, 2, 2)]
        public void FindPart_PageOfObject_ReturnsPartAndPageOfStrip(int pageIndex, int expectedPart, int expectedPdfPage)
        {
            // Arrange: parts from the pages 0, 5 and 10 of the object, the first from the fourth page of its PDF
            var strip = new PrintedStrip(HeaderFooterPosition.Footer, new[]
            {
                new StripPart(new byte[1], 3, 0),
                new StripPart(new byte[1], 0, 5),
                new StripPart(new byte[1], 0, 10),
            }, 10, 0, false);

            // Act
            var part = strip.FindPart(pageIndex);

            // Assert
            Assert.AreEqual(expectedPart, part);
            Assert.AreEqual(expectedPdfPage, strip.Parts[part].GetPdfPage(pageIndex));
        }

        /// <summary>
        /// A strip without content has no parts
        /// </summary>
        [TestMethod]
        public void FindPart_StripWithoutContent_ReturnsNoPart()
        {
            // Arrange
            var strip = new PrintedStrip(HeaderFooterPosition.Header, Array.Empty<StripPart>(), 10, 0, true);

            // Act
            var part = strip.FindPart(0);

            // Assert
            Assert.IsEmpty(strip.Parts);
            Assert.AreEqual(-1, part);
        }

        #endregion
    }
}
