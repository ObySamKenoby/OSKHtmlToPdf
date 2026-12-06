using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Xsl;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Toc;

namespace OSKHtmlToPdf.Tests.Toc
{
    /// <summary>
    /// Tests on the generation of the tables of contents: HTML of the default style sheet with its parameters, custom style
    /// sheets with imports, parameters and version 2.0, functions disabled, errors with their position, titles (V6)
    /// </summary>
    [TestClass]
    public class TocGeneratorTests
    {
        #region Constants

        /// <summary>
        /// Folder of the test style sheets, in the output of the tests
        /// </summary>
        private const string STYLESHEETFOLDER = "Pages/Outline";

        /// <summary>
        /// Title of the tables of contents of the tests, with characters to encode
        /// </summary>
        private const string TITLE = "Contents <of> & more";

        #endregion

        #region Methods

        #region Default style sheet

        /// <summary>
        /// The default style sheet writes an HTML page with the title as title and heading and the entries under the items of
        /// the objects as nested lists, each entry a link with the placeholder URL, the identifier of the entry, the text and
        /// the page number; the HTML, without its style sheet, is the same on .NET Framework and .NET (V6)
        /// </summary>
        [TestMethod]
        public void Generate_DefaultStyleSheet_WritesNestedEntriesWithLinks()
        {
            // Arrange
            var expected = "<!DOCTYPE html SYSTEM \"about:legacy-compat\"><html><head>"
                + "<META http-equiv=\"Content-Type\" content=\"text/html; charset=utf-8\">"
                + "<title>Contents &lt;of&gt; &amp; more</title><style></style></head><body class=\"dotted\">"
                + "<h1>Contents &lt;of&gt; &amp; more</h1><ul>"
                + "<li><a class=\"entry\" href=\"https://outline.oskhtmltopdf.invalid/1\" id=\"oskhtmltopdf-outline-1\">"
                + "<span class=\"fill\"></span><span class=\"text\">Chapter &lt;1&gt; &amp; co</span><span class=\"page\">3</span></a>"
                + "<ul><li><a class=\"entry\" href=\"https://outline.oskhtmltopdf.invalid/2\" id=\"oskhtmltopdf-outline-2\">"
                + "<span class=\"fill\"></span><span class=\"text\">Section</span><span class=\"page\">4</span></a></li></ul></li>"
                + "<li><a class=\"entry\" href=\"https://outline.oskhtmltopdf.invalid/4\" id=\"oskhtmltopdf-outline-4\">"
                + "<span class=\"fill\"></span><span class=\"text\">Appendix</span><span class=\"page\">9</span></a></li>"
                + "</ul></body></html>";

            // Act
            var result = TocGenerator.Generate(new TableOfContentsOptions(), NoStyleSheets(), CreateOutlineXml(), TITLE);

            // Assert
            Assert.AreEqual(HtmlSourceKind.Html, result.Kind);
            Assert.IsNull(result.BaseUri);
            Assert.AreEqual(expected, Regex.Replace(result.Html!, "<style>.*</style>", "<style></style>", RegexOptions.Singleline));
        }

        /// <summary>
        /// The default style sheet writes the indentation in points and the text size shrink in the rule of the nested lists
        /// </summary>
        [TestMethod]
        public void Generate_DefaultStyleSheet_WritesIndentationAndShrink()
        {
            // Arrange
            var options = new TableOfContentsOptions { TextSizeShrink = 0.5, LevelIndentation = new Length(20, LengthUnit.Point) };

            // Act
            var result = TocGenerator.Generate(options, NoStyleSheets(), CreateOutlineXml(), TITLE).Html!;

            // Assert
            Assert.Contains("ul ul { margin-left: 20pt; font-size: 0.5em; }", result);
        }

        /// <summary>
        /// Without links the entries are elements with their identifier and without href; without dotted lines the body has no
        /// class
        /// </summary>
        [TestMethod]
        public void Generate_DefaultStyleSheetWithoutLinksAndDots_WritesEntriesWithoutLinks()
        {
            // Arrange
            var options = new TableOfContentsOptions { Links = false, DottedLines = false };

            // Act
            var result = TocGenerator.Generate(options, NoStyleSheets(), CreateOutlineXml(), TITLE).Html!;

            // Assert
            Assert.DoesNotContain("<a ", result);
            Assert.DoesNotContain("href=", result);
            Assert.Contains("<body><h1>", result);
            Assert.Contains("<div class=\"entry\" id=\"oskhtmltopdf-outline-1\">", result);
        }

        /// <summary>
        /// An outline without headings gives a page with the heading only
        /// </summary>
        [TestMethod]
        public void Generate_OutlineWithoutHeadings_WritesHeadingOnly()
        {
            // Arrange
            var outline = new DocumentOutline(new[] { new OutlineItem(0, "Page", 1, Array.Empty<OutlineItem>()) });

            // Act
            var result = TocGenerator.Generate(new TableOfContentsOptions(), NoStyleSheets(), outline.ToXml(), TITLE).Html!;

            // Assert
            Assert.Contains("<h1>Contents &lt;of&gt; &amp; more</h1></body>", result);
            Assert.DoesNotContain("<ul>", result);
        }

        /// <summary>
        /// The text of the default style sheet has the line ends \n on every platform and is the one of the options
        /// </summary>
        [TestMethod]
        public void DefaultStyleSheetText_Always_HasUnixLineEnds()
        {
            // Act
            var result = TocGenerator.DefaultStyleSheetText;

            // Assert
            Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n", result);
            Assert.DoesNotContain("\r", result);
            Assert.AreEqual(result, TableOfContentsOptions.DefaultStyleSheet);
        }

        #endregion

        #region Custom style sheets

        /// <summary>
        /// A custom style sheet imports a style sheet relative to its file and receives the parameters; the HTML has the folder
        /// of the style sheet as base location of its relative resources
        /// </summary>
        [TestMethod]
        public void Generate_CustomStyleSheet_UsesImportsParametersAndFolder()
        {
            // Arrange
            var path        = GetStyleSheetPath("toc-custom.xsl");
            var options     = new TableOfContentsOptions { StyleSheet = path, Links = false, TextSizeShrink = 0.75 };
            var document    = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.TableOfContents(options));
            var styleSheets = TocGenerator.LoadStyleSheets(document);

            // Act
            var result = TocGenerator.Generate(options, styleSheets, CreateOutlineXml(), TITLE);

            // Assert
            var html = Regex.Replace(result.Html!, @"\s+", " ");
            Assert.Contains("Custom Contents &lt;of&gt; &amp; more links=false dotted=true shrink=0.75 indentation=11.338", html);
            Assert.Contains("<a href=\"https://outline.oskhtmltopdf.invalid/2\">Imported Section page 4</a>", html);
            Assert.DoesNotContain("xmlns:o", html);
            Assert.AreEqual(new Uri(Path.GetDirectoryName(path) + Path.DirectorySeparatorChar), result.BaseUri);
        }

        /// <summary>
        /// The custom style sheets are compiled once for each path, and only for the tables of contents that have one
        /// </summary>
        [TestMethod]
        public void LoadStyleSheets_SamePathTwice_CompilesOnce()
        {
            // Arrange
            var path     = GetStyleSheetPath("toc-custom.xsl");
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Page</p>")));
            document.Objects.Add(PdfObjectOptions.TableOfContents(new TableOfContentsOptions { StyleSheet = path }));
            document.Objects.Add(PdfObjectOptions.TableOfContents());
            document.Objects.Add(PdfObjectOptions.TableOfContents(new TableOfContentsOptions { StyleSheet = path }));

            // Act
            var result = TocGenerator.LoadStyleSheets(document);

            // Assert
            CollectionAssert.AreEqual(new[] { path }, result.Keys.ToArray());
        }

        /// <summary>
        /// A style sheet that declares the version 2.0 and uses constructs of the version 1.0 works (V6)
        /// </summary>
        [TestMethod]
        public void Transform_Version2StyleSheetWithVersion1Constructs_Works()
        {
            // Arrange
            var styleSheet = TocGenerator.LoadStyleSheet(GetStyleSheetPath("toc-version2.xsl"));

            // Act
            var result = TocGenerator.Transform(styleSheet, CreateOutlineXml(), new TableOfContentsOptions(), TITLE, "version2");

            // Assert
            Assert.Contains("<p>Version2 Chapter &lt;1&gt; &amp; co</p>", result);
        }

        /// <summary>
        /// The function document() and the scripts are disabled: the transformation fails with the description of the style
        /// sheet and the position of the error (V6)
        /// </summary>
        /// <param name="fileName">Name of the style sheet</param>
        /// <param name="line">Line of the forbidden call</param>
        [TestMethod]
        [DataRow("toc-document.xsl", 6)]
        [DataRow("toc-script.xsl", 10)]
        public void Transform_ForbiddenFunction_ThrowsLoadFailed(string fileName, int line)
        {
            // Arrange
            var styleSheet = TocGenerator.LoadStyleSheet(GetStyleSheetPath(fileName));

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(
                () => TocGenerator.Transform(styleSheet, CreateOutlineXml(), new TableOfContentsOptions(), TITLE, fileName));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.Contains(fileName, exception.Message);
            Assert.MatchesRegex("\\(" + line + ", ?20\\)", exception.Message);
        }

        /// <summary>
        /// A style sheet that does not compile is a load error with its path and the position of the error
        /// </summary>
        [TestMethod]
        public void LoadStyleSheet_InvalidElement_ThrowsLoadFailedWithPosition()
        {
            // Arrange
            var path = GetStyleSheetPath("toc-invalid.xsl");

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => TocGenerator.LoadStyleSheet(path));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.Contains(path, exception.Message);
            Assert.Contains("xsl:unknown-instruction", exception.Message);
            Assert.Contains("(5,6)", exception.Message);
        }

        /// <summary>
        /// A style sheet that is not well-formed XML is a load error with its path and the message of the error of the reader,
        /// which already contains the position: the position is not repeated in the form (line,column)
        /// </summary>
        [TestMethod]
        public void LoadStyleSheet_NotWellFormed_ThrowsLoadFailedWithPositionOnce()
        {
            // Arrange
            var path = GetStyleSheetPath("toc-malformed.xsl");

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => TocGenerator.LoadStyleSheet(path));

            // Assert
            var xsltError = Assert.IsInstanceOfType<XsltException>(exception.InnerException);
            var xmlError  = Assert.IsInstanceOfType<System.Xml.XmlException>(xsltError.InnerException);
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.AreEqual(5, xmlError.LineNumber);
            Assert.Contains(path, exception.Message);
            Assert.Contains(xmlError.Message, exception.Message);
            Assert.DoesNotMatchRegex(@"\(\d+, ?\d+\)", exception.Message);
        }

        /// <summary>
        /// A style sheet with a DTD is refused, with the cause of the error of the reader
        /// </summary>
        [TestMethod]
        public void LoadStyleSheet_Dtd_ThrowsLoadFailedWithCause()
        {
            // Arrange
            var path = GetStyleSheetPath("toc-dtd.xsl");

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => TocGenerator.LoadStyleSheet(path));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.Contains("DTD", exception.Message);
        }

        /// <summary>
        /// A missing style sheet is a load error with its path
        /// </summary>
        [TestMethod]
        public void LoadStyleSheets_MissingFile_ThrowsLoadFailed()
        {
            // Arrange
            var path     = GetStyleSheetPath("missing.xsl");
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.TableOfContents(new TableOfContentsOptions { StyleSheet = path }));

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => TocGenerator.LoadStyleSheets(document));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.Contains(path, exception.Message);
        }

        #endregion

        #region Titles

        /// <summary>
        /// The default title follows the given user interface culture; the title of the options prevails
        /// </summary>
        /// <param name="cultureName">Name of the culture</param>
        /// <param name="title">Title of the options</param>
        /// <param name="expected">Title expected</param>
        [TestMethod]
        [DataRow("en-US", null, "Table of Contents")]
        [DataRow("it-IT", null, "Sommario")]
        [DataRow("it-IT", "Indice", "Indice")]
        [DataRow("en-US", "", "")]
        public void GetTitle_Culture_ReturnsTitle(string cultureName, string? title, string expected)
        {
            // Arrange
            var options = new TableOfContentsOptions { Title = title };

            // Act
            var result = TocGenerator.GetTitle(options, new CultureInfo(cultureName));

            // Assert
            Assert.AreEqual(expected, result);
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Creates the XML of an outline of two objects: a book with a chapter, its section and an appendix, and a page
        /// without headings
        /// </summary>
        /// <returns>XML of the outline</returns>
        private static string CreateOutlineXml()
            => new DocumentOutline(new[]
            {
                new OutlineItem(0, "Book", 1, new[]
                {
                    new OutlineItem(1, "Chapter <1> & co", 3, new[] { new OutlineItem(2, "Section", 4, Array.Empty<OutlineItem>()) }),
                }),
                new OutlineItem(3, "Last", 9, new[] { new OutlineItem(4, "Appendix", 9, Array.Empty<OutlineItem>()) }),
            }).ToXml();

        /// <summary>
        /// Returns no custom style sheet
        /// </summary>
        /// <returns>Empty dictionary</returns>
        private static IReadOnlyDictionary<string, XslCompiledTransform> NoStyleSheets()
            => new Dictionary<string, XslCompiledTransform>();

        /// <summary>
        /// Returns the full path of a test style sheet
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Full path</returns>
        private static string GetStyleSheetPath(string fileName)
            => Path.Combine(AppContext.BaseDirectory, STYLESHEETFOLDER, fileName).Replace('/', Path.DirectorySeparatorChar);

        #endregion

        #endregion
    }
}
