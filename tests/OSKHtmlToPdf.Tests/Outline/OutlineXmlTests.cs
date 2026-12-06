using System;
using System.Linq;
using System.Xml.Linq;
using OSKHtmlToPdf.Outline;

namespace OSKHtmlToPdf.Tests.Outline
{
    /// <summary>
    /// Tests on the XML of the outline: declaration, namespace, nested items and their attributes, encoding of the titles
    /// </summary>
    [TestClass]
    public class OutlineXmlTests
    {
        #region Constants

        /// <summary>
        /// Namespace of the elements of the outline
        /// </summary>
        private const string NAMESPACE = "http://wkhtmltopdf.org/outline";

        /// <summary>
        /// Declaration expected at the start of the XML
        /// </summary>
        private const string DECLARATION = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";

        #endregion

        #region Methods

        /// <summary>
        /// The XML starts with the declaration of the encoding UTF-8 and has the root outline in the namespace of wkhtmltopdf
        /// </summary>
        [TestMethod]
        public void Write_Outline_HasDeclarationAndRootInNamespace()
        {
            // Arrange
            var outline = new DocumentOutline(new[] { new OutlineItem(0, "Page", 1, Array.Empty<OutlineItem>()) });

            // Act
            var result = OutlineXml.Write(outline);

            // Assert
            Assert.StartsWith(DECLARATION, result);
            var document = XDocument.Parse(result);
            Assert.AreEqual(XName.Get("outline", NAMESPACE), document.Root!.Name);
        }

        /// <summary>
        /// Each item is an element item in the namespace, with title, page, link and backLink, and its children nested
        /// </summary>
        [TestMethod]
        public void Write_NestedItems_WritesElementsWithAttributes()
        {
            // Arrange
            var chapter = new OutlineItem(1, "Chapter", 3, new[] { new OutlineItem(2, "Section", 4, Array.Empty<OutlineItem>()) });
            var outline = new DocumentOutline(new[]
            {
                new OutlineItem(0, "Book", 3, new[] { chapter }),
                new OutlineItem(3, "Appendix", 7, Array.Empty<OutlineItem>()),
            });

            // Act
            var result = XDocument.Parse(OutlineXml.Write(outline));

            // Assert
            var items = result.Root!.Elements().ToList();
            Assert.HasCount(2, items);
            Assert.IsTrue(result.Descendants().Skip(1).All(element => element.Name == XName.Get("item", NAMESPACE)));
            var section = items[0].Elements().Single().Elements().Single();
            Assert.AreEqual("Section", (string?)section.Attribute("title"));
            Assert.AreEqual("4", (string?)section.Attribute("page"));
            Assert.AreEqual("https://outline.oskhtmltopdf.invalid/2", (string?)section.Attribute("link"));
            Assert.AreEqual("oskhtmltopdf-outline-2", (string?)section.Attribute("backLink"));
            Assert.AreEqual("Appendix", (string?)items[1].Attribute("title"));
            Assert.AreEqual("oskhtmltopdf-outline-3", (string?)items[1].Attribute("backLink"));
        }

        /// <summary>
        /// The special characters of the titles are encoded and read back unchanged
        /// </summary>
        [TestMethod]
        [DataRow("A < B & C > D")]
        [DataRow("\"Quoted\" and 'apostrophes'")]
        [DataRow("Àccénti è ü 日本語 😀")]
        public void Write_TitleWithSpecialCharacters_IsReadBackUnchanged(string title)
        {
            // Arrange
            var outline = new DocumentOutline(new[] { new OutlineItem(0, title, 1, Array.Empty<OutlineItem>()) });

            // Act
            var result = XDocument.Parse(OutlineXml.Write(outline));

            // Assert
            Assert.AreEqual(title, (string?)result.Root!.Elements().Single().Attribute("title"));
        }

        /// <summary>
        /// The characters that XML does not allow are removed from the titles, so the XML remains valid
        /// </summary>
        [TestMethod]
        public void Write_TitleWithControlCharacters_RemovesThem()
        {
            // Arrange
            var outline = new DocumentOutline(new[] { new OutlineItem(0, "A\u0001B\u001FC\uD800D", 1, Array.Empty<OutlineItem>()) });

            // Act
            var result = XDocument.Parse(OutlineXml.Write(outline));

            // Assert
            Assert.AreEqual("ABCD", (string?)result.Root!.Elements().Single().Attribute("title"));
        }

        /// <summary>
        /// The page numbers are written without separators, with the sign if negative
        /// </summary>
        [TestMethod]
        [DataRow(0L, "0")]
        [DataRow(-1L, "-1")]
        [DataRow(1234567L, "1234567")]
        [DataRow(3000000000L, "3000000000")]
        public void Write_PageNumber_WritesDigitsWithoutSeparators(long pageNumber, string expected)
        {
            // Arrange
            var outline = new DocumentOutline(new[] { new OutlineItem(0, "Page", pageNumber, Array.Empty<OutlineItem>()) });

            // Act
            var result = XDocument.Parse(OutlineXml.Write(outline));

            // Assert
            Assert.AreEqual(expected, (string?)result.Root!.Elements().Single().Attribute("page"));
        }

        /// <summary>
        /// An outline without items is an empty root element
        /// </summary>
        [TestMethod]
        public void Write_NoItems_WritesEmptyRoot()
        {
            // Arrange
            var outline = new DocumentOutline(Array.Empty<OutlineItem>());

            // Act
            var result = XDocument.Parse(OutlineXml.Write(outline));

            // Assert
            Assert.IsFalse(result.Root!.HasElements);
        }

        /// <summary>
        /// The link of an item is an absolute placeholder URL, its back link an HTML identifier
        /// </summary>
        [TestMethod]
        public void GetLink_Identifier_ReturnsPlaceholderUrlAndIdentifier()
        {
            // Act
            var link     = OutlineXml.GetLink(12);
            var backLink = OutlineXml.GetBackLink(12);

            // Assert
            Assert.AreEqual("https://outline.oskhtmltopdf.invalid/12", link);
            Assert.IsTrue(Uri.IsWellFormedUriString(link, UriKind.Absolute));
            Assert.AreEqual("oskhtmltopdf-outline-12", backLink);
        }

        /// <summary>
        /// A placeholder URL is recognized by its host, also in upper case; its path gives the identifier of the item only when
        /// it is a number
        /// </summary>
        /// <param name="uri">URI of a link</param>
        /// <param name="isLink">True if the URI is a placeholder URL</param>
        /// <param name="expectedId">Identifier expected; -1 if the URI is not the URL of an item</param>
        [TestMethod]
        [DataRow("https://outline.oskhtmltopdf.invalid/12", true, 12)]
        [DataRow("https://OUTLINE.oskhtmltopdf.invalid/0", true, 0)]
        [DataRow("https://outline.oskhtmltopdf.invalid/12#top", true, 12)]
        [DataRow("https://outline.oskhtmltopdf.invalid/", true, -1)]
        [DataRow("https://outline.oskhtmltopdf.invalid/x12", true, -1)]
        [DataRow("https://outline.oskhtmltopdf.invalid/-1", true, -1)]
        [DataRow("https://outline.oskhtmltopdf.invalid/1/2", true, -1)]
        [DataRow("https://marker.oskhtmltopdf.invalid/0/1", false, -1)]
        [DataRow("https://example.com/12", false, -1)]
        [DataRow("oskhtmltopdf-outline-12", false, -1)]
        [DataRow(null, false, -1)]
        public void TryGetLinkId_Uri_RecognizesPlaceholderUrls(string? uri, bool isLink, int expectedId)
        {
            // Act
            var link   = OutlineXml.IsLink(uri);
            var result = OutlineXml.TryGetLinkId(uri, out var id);

            // Assert
            Assert.AreEqual(isLink, link);
            Assert.AreEqual(expectedId >= 0, result);
            Assert.AreEqual(Math.Max(expectedId, 0), id);
        }

        #endregion
    }
}
