using System;
using System.Collections.Generic;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.HeaderFooter
{
    /// <summary>
    /// Tests on the HTML document of text headers and footers: columns and their alignment, encoding, variables, replacements,
    /// known values, font and variables of the texts
    /// </summary>
    [TestClass]
    public class HeaderFooterTemplateTests
    {
        #region Methods

        /// <summary>
        /// The three texts stand in their columns, in the order left, center, right
        /// </summary>
        [TestMethod]
        public void Create_ThreeTexts_WritesColumnsInOrder()
        {
            // Arrange
            var header = new HeaderFooterOptions { Left = "L", Center = "C", Right = "R" };

            // Act
            var html = CreateHeader(header);

            // Assert
            Assert.Contains("<div data-zone=\"left\">L</div><div data-zone=\"center\">C</div><div data-zone=\"right\">R</div>", html);
        }

        /// <summary>
        /// The columns without text are written empty, so the other texts keep their column and alignment
        /// </summary>
        [TestMethod]
        public void Create_OnlyRightText_WritesEmptyColumns()
        {
            // Arrange
            var header = new HeaderFooterOptions { Right = "R" };

            // Act
            var html = CreateHeader(header);

            // Assert
            Assert.Contains("<div data-zone=\"left\"></div><div data-zone=\"center\"></div><div data-zone=\"right\">R</div>", html);
        }

        /// <summary>
        /// The style aligns the columns of a three-column grid and keeps the spaces of the texts
        /// </summary>
        [TestMethod]
        public void Create_Style_AlignsColumnsOfGrid()
        {
            // Act
            var html = CreateHeader(new HeaderFooterOptions());

            // Assert
            Assert.Contains("grid-template-columns: repeat(3, minmax(0, 1fr))", html);
            Assert.Contains("[data-zone=left] { text-align: left; }", html);
            Assert.Contains("[data-zone=center] { text-align: center; }", html);
            Assert.Contains("[data-zone=right] { text-align: right; }", html);
            Assert.Contains("white-space: pre-wrap", html);
            Assert.Contains("<meta charset=\"utf-8\">", html);
        }

        /// <summary>
        /// The columns are aligned towards the content of the page: at the bottom in a header, at the top in a footer
        /// </summary>
        /// <param name="isHeader">True for a header, false for a footer</param>
        /// <param name="expected">Expected vertical alignment of the columns</param>
        [TestMethod]
        [DataRow(true, "align-items: end;")]
        [DataRow(false, "align-items: start;")]
        public void Create_Position_AlignsColumnsTowardsContent(bool isHeader, string expected)
        {
            // Arrange
            var position = isHeader ? HeaderFooterPosition.Header : HeaderFooterPosition.Footer;

            // Act
            var html = HeaderFooterTemplate.Create(new HeaderFooterOptions { Left = "L" }, position, Array.Empty<string>(),
                new Dictionary<string, string>());

            // Assert
            Assert.Contains("[data-zones] { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); " + expected + " }", html);
        }

        /// <summary>
        /// The texts are encoded for HTML
        /// </summary>
        [TestMethod]
        public void Create_TextWithMarkup_EncodesText()
        {
            // Arrange
            var header = new HeaderFooterOptions { Left = "<b>Tom & \"Jerry\"</b>" };

            // Act
            var html = CreateHeader(header);

            // Assert
            Assert.Contains("<div data-zone=\"left\">&lt;b&gt;Tom &amp; &quot;Jerry&quot;&lt;/b&gt;</div>", html);
            Assert.DoesNotContain("<b>", html);
        }

        /// <summary>
        /// The variables become elements with their class in lower case, without distinction between upper and lower case
        /// </summary>
        [TestMethod]
        public void Create_VariablesInAnyCase_WritesElementsWithClass()
        {
            // Arrange
            var header = new HeaderFooterOptions { Right = "Page [Page] of [toPage]" };

            // Act
            var html = CreateHeader(header);

            // Assert
            Assert.Contains(
                "<div data-zone=\"right\">Page <span class=\"page\">page</span> of <span class=\"topage\">topage</span></div>", html);
        }

        /// <summary>
        /// Adjacent variables and text around them are kept in order
        /// </summary>
        [TestMethod]
        public void Create_AdjacentVariables_KeepsTextBetween()
        {
            // Arrange
            var header = new HeaderFooterOptions { Center = "[page]/[topage]" };

            // Act
            var html = CreateHeader(header);

            // Assert
            Assert.Contains("<div data-zone=\"center\"><span class=\"page\">page</span>/<span class=\"topage\">topage</span></div>", html);
        }

        /// <summary>
        /// An unknown name, or a name with spaces, stays text with its brackets
        /// </summary>
        [TestMethod]
        [DataRow("[unknown]")]
        [DataRow("[ page ]")]
        [DataRow("[]")]
        public void Create_UnknownName_KeepsText(string text)
        {
            // Arrange
            var header = new HeaderFooterOptions { Left = text };

            // Act
            var html = CreateHeader(header);

            // Assert
            Assert.Contains("<div data-zone=\"left\">" + text + "</div>", html);
            Assert.DoesNotContain("<span", html);
        }

        /// <summary>
        /// A variable inside additional brackets becomes an element, and the outer brackets stay text
        /// </summary>
        [TestMethod]
        public void Create_DoubleBrackets_KeepsOuterBrackets()
        {
            // Arrange
            var header = new HeaderFooterOptions { Left = "[[page]]" };

            // Act
            var html = CreateHeader(header);

            // Assert
            Assert.Contains("<div data-zone=\"left\">[<span class=\"page\">page</span>]</div>", html);
        }

        /// <summary>
        /// A replacement becomes an element with the class of its name as defined, written in any case
        /// </summary>
        [TestMethod]
        public void Create_ReplacementInOtherCase_WritesElementWithNameOfReplacement()
        {
            // Arrange
            var header = new HeaderFooterOptions { Left = "By [AUTHOR]" };

            // Act
            var html = CreateHeader(header, "Author");

            // Assert
            Assert.Contains("<div data-zone=\"left\">By <span class=\"Author\">Author</span></div>", html);
        }

        /// <summary>
        /// The name of a replacement with HTML characters is encoded in the class and in the text
        /// </summary>
        [TestMethod]
        public void Create_ReplacementWithHtmlCharacters_EncodesName()
        {
            // Arrange
            var header = new HeaderFooterOptions { Left = "[a\"<b]" };

            // Act
            var html = CreateHeader(header, "a\"<b");

            // Assert
            Assert.Contains("<span class=\"a&quot;&lt;b\">a&quot;&lt;b</span>", html);
        }

        /// <summary>
        /// The values known before the printing, of variables and replacements, are written encoded in place of the names; the
        /// variables without a known value keep their name; the classes keep the names
        /// </summary>
        [TestMethod]
        public void Create_KnownValues_WritesValuesInPlaceOfNames()
        {
            // Arrange
            var header      = new HeaderFooterOptions { Left = "[WebPage] [author]", Right = "[page]/[topage]" };
            var knownValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["webpage"] = "C:\\Docs\\a&b.html",
                ["Author"]  = "<Tom>",
            };

            // Act
            var html = HeaderFooterTemplate.Create(header, HeaderFooterPosition.Header, new[] { "Author" }, knownValues);

            // Assert
            Assert.Contains("<div data-zone=\"left\"><span class=\"webpage\">C:\\Docs\\a&amp;b.html</span> "
                + "<span class=\"Author\">&lt;Tom&gt;</span></div>", html);
            Assert.Contains("<div data-zone=\"right\"><span class=\"page\">page</span>/<span class=\"topage\">topage</span></div>", html);
        }

        /// <summary>
        /// The font of the options is used, with the generic sans-serif font as fallback, and its size in points
        /// </summary>
        [TestMethod]
        public void Create_Font_WritesFamilyWithFallbackAndSize()
        {
            // Arrange
            var header = new HeaderFooterOptions { FontName = "Times New Roman", FontSize = 9.5 };

            // Act
            var html = CreateHeader(header);

            // Assert
            Assert.Contains("font-family: \"Times New Roman\", sans-serif; font-size: 9.5pt;", html);
        }

        /// <summary>
        /// The default font is Arial 12 pt, in black
        /// </summary>
        [TestMethod]
        public void Create_DefaultFont_WritesArialTwelvePointsBlack()
        {
            // Act
            var html = CreateHeader(new HeaderFooterOptions());

            // Assert
            Assert.Contains("body { color: #000; font-family: \"Arial\", sans-serif; font-size: 12pt; }", html);
        }

        /// <summary>
        /// A font name with quotes, backslashes, line breaks or "&lt;" cannot close the CSS string or the style element
        /// </summary>
        [TestMethod]
        public void Create_FontNameWithSpecialCharacters_EscapesName()
        {
            // Arrange
            var header = new HeaderFooterOptions { FontName = "a\"b\\c\n</style>" };

            // Act
            var html = CreateHeader(header);

            // Assert
            Assert.Contains("font-family: \"a\\22 b\\5c c\\a \\3c /style>\", sans-serif;", html);
            Assert.AreEqual(html.IndexOf("</style>", StringComparison.Ordinal), html.LastIndexOf("</style>", StringComparison.Ordinal));
        }

        /// <summary>
        /// A section variable in any text of the model, in any case, is found; other variables, unknown names and words without
        /// brackets are not section variables
        /// </summary>
        /// <param name="left">Left text</param>
        /// <param name="center">Center text</param>
        /// <param name="right">Right text</param>
        /// <param name="expected">Expected result</param>
        [TestMethod]
        [DataRow("[Section]", null, null, true)]
        [DataRow(null, "Page [page] of [topage]", "[SUBSUBSECTION]", true)]
        [DataRow(null, "[subsection]", null, true)]
        [DataRow("[page]/[topage]", "[title]", "section", false)]
        [DataRow("[sections]", "[[section ]]", null, false)]
        [DataRow(null, null, null, false)]
        public void ContainsAnyVariable_Texts_FindsSectionVariables(string? left, string? center, string? right, bool expected)
        {
            // Arrange
            var header = new HeaderFooterOptions { Left = left, Center = center, Right = right };

            // Act
            var result = HeaderFooterTemplate.ContainsAnyVariable(header, PageVariables.SectionNames);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The texts of a header with an HTML document are not used, so its variables are not found
        /// </summary>
        [TestMethod]
        public void ContainsAnyVariable_HtmlDocument_ReturnsFalse()
        {
            // Arrange
            var header = new HeaderFooterOptions { Left = "[section]", Html = HtmlSource.FromHtml("<p>[section]</p>") };

            // Act
            var result = HeaderFooterTemplate.ContainsAnyVariable(header, PageVariables.SectionNames);

            // Assert
            Assert.IsFalse(result);
        }

        #region Helper methods

        /// <summary>
        /// Creates the document of a header without known values, so the variables keep their names
        /// </summary>
        /// <param name="options">Options of the header</param>
        /// <param name="replacementNames">Names of the replacements of the object</param>
        /// <returns>HTML document</returns>
        private static string CreateHeader(HeaderFooterOptions options, params string[] replacementNames)
            => HeaderFooterTemplate.Create(options, HeaderFooterPosition.Header, replacementNames, new Dictionary<string, string>());

        #endregion

        #endregion
    }
}
