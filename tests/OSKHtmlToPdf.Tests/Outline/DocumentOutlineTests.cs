using System;
using OSKHtmlToPdf.Outline;

namespace OSKHtmlToPdf.Tests.Outline
{
    /// <summary>
    /// Tests on the public outline of a document
    /// </summary>
    [TestClass]
    public class DocumentOutlineTests
    {
        #region Methods

        /// <summary>
        /// The XML of the outline has the indented format of the dump, with the same end of line on every platform
        /// </summary>
        [TestMethod]
        public void ToXml_Outline_WritesIndentedXml()
        {
            // Arrange
            var outline = new DocumentOutline(new[]
            {
                new OutlineItem(0, "Book", 1, new[] { new OutlineItem(1, "Chapter 1", 2, Array.Empty<OutlineItem>()) }),
            });

            // Act
            var result = outline.ToXml();

            // Assert
            var expected = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n"
                + "<outline xmlns=\"http://wkhtmltopdf.org/outline\">\n"
                + "  <item title=\"Book\" page=\"1\" link=\"https://outline.oskhtmltopdf.invalid/0\" backLink=\"oskhtmltopdf-outline-0\">\n"
                + "    <item title=\"Chapter 1\" page=\"2\" link=\"https://outline.oskhtmltopdf.invalid/1\" backLink=\"oskhtmltopdf-outline-1\" />\n"
                + "  </item>\n"
                + "</outline>";
            Assert.AreEqual(expected, result);
        }

        #endregion
    }
}
