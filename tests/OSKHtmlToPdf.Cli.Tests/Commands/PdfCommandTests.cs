using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using OSKHelpers.Logging;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Commands;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Cli.Tests.TestSupport;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.Tests.Commands
{
    /// <summary>
    /// Tests of the pdf command without browser: output, options of the document and of the objects built from the command
    /// line, origins of the inputs
    /// </summary>
    [TestClass]
    public class PdfCommandTests
    {
        #region Constants

        private const string INPUTFILE  = "in.html";
        private const string OUTPUTFILE = "out.pdf";

        /// <summary>
        /// Tolerance on the lengths converted to points
        /// </summary>
        private const double POINTSTOLERANCE = 0.001;

        /// <summary>
        /// HTML with accented letters, to check the decoding of the standard input
        /// </summary>
        private const string ACCENTEDHTML = "<p>Città è</p>";

        #endregion

        #region Methods

        #region Output

        /// <summary>
        /// The output is the last positional argument
        /// </summary>
        [TestMethod]
        public void GetOutput_InputAndOutput_ReturnsLast()
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", INPUTFILE, OUTPUTFILE });

            // Act
            var result = PdfCommand.GetOutput(commandLine);

            // Assert
            Assert.AreEqual(OUTPUTFILE, result);
        }

        /// <summary>
        /// Input and output are both required
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "pdf" })]
        [DataRow(new[] { "pdf", INPUTFILE })]
        public void GetOutput_MissingPositionals_ThrowsCommandLineException(string[] args)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(args);

            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => PdfCommand.GetOutput(commandLine));
        }

        /// <summary>
        /// Page options after the output would belong to no object
        /// </summary>
        [TestMethod]
        public void GetOutput_PageOptionsAfterOutput_ThrowsCommandLineException()
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", INPUTFILE, OUTPUTFILE, "--zoom", "2" });

            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => PdfCommand.GetOutput(commandLine));
        }

        /// <summary>
        /// The last argument written after a keyword is an input, so the output is missing
        /// </summary>
        [TestMethod]
        [DataRow("page")]
        [DataRow("cover")]
        public void GetOutput_LastArgumentAfterKeyword_ThrowsCommandLineException(string keyword)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", INPUTFILE, keyword, OUTPUTFILE });

            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => PdfCommand.GetOutput(commandLine));
        }

        /// <summary>
        /// The keyword toc as last argument adds a table of contents, so the output is missing
        /// </summary>
        [TestMethod]
        public void GetOutput_TableOfContentsAsLast_ThrowsCommandLineException()
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", INPUTFILE, "toc" });

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => PdfCommand.GetOutput(commandLine));

            // Assert
            Assert.AreEqual(CliMessages.OutputMissingAfterToc, exception.Message);
        }

        #endregion

        #region Objects

        /// <summary>
        /// Every input becomes an object in order: a cover after the keyword cover, otherwise a page
        /// </summary>
        [TestMethod]
        public void AddObjects_CoverAndPages_CreatesObjectsInOrder()
        {
            // Act
            var objects = BuildSettings("pdf", "cover", "cover.html", "first.html", "page", "second.html", OUTPUTFILE).Document.Objects;

            // Assert
            CollectionAssert.AreEqual(new[] { PdfObjectKind.Cover, PdfObjectKind.Page, PdfObjectKind.Page },
                objects.Select(documentObject => documentObject.Kind).ToList());
            CollectionAssert.AreEqual(new[] { "cover.html", "first.html", "second.html" },
                objects.Select(documentObject => Path.GetFileName(documentObject.Source!.FilePath)).ToList());
        }

        /// <summary>
        /// The default page options apply to the cover too, followed by its own
        /// </summary>
        [TestMethod]
        public void AddObjects_CoverWithOptions_ObjectOptionsFollowDefaults()
        {
            // Act
            var objects = BuildSettings("pdf", "--zoom", "0.5", "cover", "cover.html", "--zoom", "2", INPUTFILE, OUTPUTFILE)
                .Document.Objects;

            // Assert
            Assert.AreEqual(2, objects[0].Web.Zoom);
            Assert.AreEqual(0.5, objects[1].Web.Zoom);
        }

        /// <summary>
        /// The standard input can be read only once, so it cannot be the input of two objects
        /// </summary>
        [TestMethod]
        public void AddObjects_StandardInputTwice_ThrowsCommandLineException()
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", "-", "cover", "-", OUTPUTFILE });

            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => BuildSettings(commandLine, Stream.Null));
        }

        /// <summary>
        /// The standard input as input and the standard output as output are accepted together
        /// </summary>
        [TestMethod]
        public void AddObjects_StandardInputAndOutput_CreatesOneObject()
        {
            // Act
            var objects = BuildSettings("pdf", "-", "-").Document.Objects;

            // Assert
            Assert.AreEqual(HtmlSourceKind.Html, objects.Single().Source!.Kind);
        }

        #endregion

        #region Options

        /// <summary>
        /// The global options set the document and the browser
        /// </summary>
        [TestMethod]
        public void CreateSettings_GlobalOptions_SetDocumentAndBrowser()
        {
            // Arrange
            var args = new[]
            {
                "pdf", "-s", "letter", "-O", "landscape", "-T", "5mm", "-B", "6mm", "-L", "0.5in", "-R", "8",
                "--viewport-size", "1280x1024", "--timeout", "30", "--browser", "browser.exe", "--no-sandbox", INPUTFILE, OUTPUTFILE,
            };

            // Act
            var result = BuildSettings(args);

            // Assert
            Assert.AreSame(PaperSize.Letter, result.Document.PaperSize);
            Assert.AreEqual(Orientation.Landscape, result.Document.Orientation);
            Assert.AreEqual(new Length(5, LengthUnit.Millimeter), result.Document.Margins.Top);
            Assert.AreEqual(new Length(6, LengthUnit.Millimeter), result.Document.Margins.Bottom);
            Assert.AreEqual(36, result.Document.Margins.Left.ToPoints(), POINTSTOLERANCE);
            Assert.AreEqual(new Length(8, LengthUnit.Millimeter), result.Document.Margins.Right);
            Assert.AreEqual(new ViewportSize(1280, 1024), result.Document.ViewportSize);
            Assert.AreEqual(TimeSpan.FromSeconds(30), result.Document.Timeout);
            Assert.AreEqual("browser.exe", result.Browser.ExecutablePath);
            Assert.IsFalse(result.Browser.Sandbox);
        }

        /// <summary>
        /// The custom page size and a timeout of zero (no limit)
        /// </summary>
        [TestMethod]
        public void CreateSettings_CustomSizeAndZeroTimeout_SetDocument()
        {
            // Act
            var result = BuildSettings("pdf", "--page-width", "100mm", "--page-height", "5in", "--timeout", "0", INPUTFILE, OUTPUTFILE);

            // Assert
            Assert.AreEqual(new Length(100, LengthUnit.Millimeter), result.Document.PageWidth);
            Assert.AreEqual(new Length(5, LengthUnit.Inch), result.Document.PageHeight);
            Assert.AreEqual(Timeout.InfiniteTimeSpan, result.Document.Timeout);
        }

        /// <summary>
        /// The title and the compression of the document
        /// </summary>
        [TestMethod]
        public void CreateSettings_TitleAndNoPdfCompression_SetDocument()
        {
            // Act
            var result = BuildSettings("pdf", "--title", "Città e mare", "--no-pdf-compression", INPUTFILE, OUTPUTFILE);

            // Assert
            Assert.AreEqual("Città e mare", result.Document.Title);
            Assert.IsFalse(result.Document.Compression);
        }

        /// <summary>
        /// The number of copies and the collation of the document; the last of --collate and --no-collate prevails
        /// </summary>
        [TestMethod]
        [DataRow("--no-collate", false)]
        [DataRow("--collate", true)]
        public void CreateSettings_CopiesAndCollation_SetDocument(string lastCollation, bool expectedCollate)
        {
            // Act
            var result = BuildSettings("pdf", "--copies", "3", "--no-collate", "--collate", lastCollation, INPUTFILE, OUTPUTFILE);

            // Assert
            Assert.AreEqual(3, result.Document.Copies);
            Assert.AreEqual(expectedCollate, result.Document.Collate);
        }

        /// <summary>
        /// The grayscale of the document, with the long and the short name
        /// </summary>
        [TestMethod]
        [DataRow("--grayscale")]
        [DataRow("-g")]
        public void CreateSettings_Grayscale_SetsDocument(string option)
        {
            // Act
            var result = BuildSettings("pdf", option, INPUTFILE, OUTPUTFILE);

            // Assert
            Assert.IsTrue(result.Document.Grayscale);
        }

        /// <summary>
        /// Without options the document has the defaults of the library and one page object for the input
        /// </summary>
        [TestMethod]
        public void AddObjects_NoOptions_KeepsLibraryDefaults()
        {
            // Arrange
            var defaults = new PdfDocumentOptions();
            var page     = PdfObjectOptions.Page(HtmlSource.FromFile(INPUTFILE));

            // Act
            var result = BuildSettings("pdf", INPUTFILE, OUTPUTFILE);

            // Assert
            Assert.AreSame(defaults.PaperSize, result.Document.PaperSize);
            Assert.AreEqual(defaults.Timeout, result.Document.Timeout);
            Assert.IsNull(result.Document.Title);
            Assert.IsTrue(result.Document.Compression);
            Assert.AreEqual(defaults.Copies, result.Document.Copies);
            Assert.AreEqual(defaults.Collate, result.Document.Collate);
            Assert.IsFalse(result.Document.Grayscale);
            Assert.IsTrue(result.Browser.Sandbox);
            Assert.HasCount(1, result.Document.Objects);
            Assert.AreEqual(page.Web.Zoom, result.Document.Objects[0].Web.Zoom);
            Assert.AreEqual(page.Load.JavaScriptDelay, result.Document.Objects[0].Load.JavaScriptDelay);
            Assert.AreEqual(page.ExternalLinks, result.Document.Objects[0].ExternalLinks);
            Assert.AreEqual(page.InternalLinks, result.Document.Objects[0].InternalLinks);
        }

        /// <summary>
        /// The link options are page options: the defaults written before the inputs apply to every object, followed by the
        /// options of the object
        /// </summary>
        [TestMethod]
        public void AddObjects_LinkOptions_SetEveryObject()
        {
            // Act
            var objects = BuildSettings("pdf", "--disable-external-links", "cover", "cover.html", "--disable-internal-links",
                INPUTFILE, "--enable-external-links", "--enable-internal-links", OUTPUTFILE).Document.Objects;

            // Assert
            Assert.IsFalse(objects[0].ExternalLinks);
            Assert.IsFalse(objects[0].InternalLinks);
            Assert.IsTrue(objects[1].ExternalLinks);
            Assert.IsTrue(objects[1].InternalLinks);
        }

        /// <summary>
        /// The page options of the object follow the defaults written before the input, so they prevail
        /// </summary>
        [TestMethod]
        public void AddObjects_PageOptions_ObjectOptionsFollowDefaults()
        {
            // Arrange
            var args = new[]
            {
                "pdf", "--zoom", "0.5", "--no-background", INPUTFILE, "--zoom", "1.5", "-n", "--print-media-type",
                "--javascript-delay", "500", "--window-status", "ready", "--run-script", "a()", "--run-script", "b()",
                "--debug-javascript", "--load-error-handling", "ignore", "--user-style-sheet", "style.css", OUTPUTFILE,
            };

            // Act
            var page = BuildSettings(args).Document.Objects.Single();

            // Assert
            Assert.AreEqual(1.5, page.Web.Zoom);
            Assert.IsFalse(page.Web.Background);
            Assert.IsFalse(page.Web.EnableJavaScript);
            Assert.AreEqual(MediaType.Print, page.Web.MediaType);
            Assert.AreEqual("style.css", page.Web.UserStyleSheet);
            Assert.AreEqual(TimeSpan.FromMilliseconds(500), page.Load.JavaScriptDelay);
            Assert.AreEqual("ready", page.Load.WindowStatus);
            CollectionAssert.AreEqual(new[] { "a()", "b()" }, page.Load.RunScripts.ToList());
            Assert.IsTrue(page.Load.DebugJavaScript);
            Assert.AreEqual(LoadErrorHandling.Ignore, page.Load.ErrorHandling);
        }

        /// <summary>
        /// The options that turn a setting off and back on apply in order
        /// </summary>
        [TestMethod]
        public void AddObjects_OppositeOptions_LastPrevails()
        {
            // Act
            var page = BuildSettings("pdf", "-n", "--no-background", "--debug-javascript", INPUTFILE, "--enable-javascript",
                "--background", "--no-debug-javascript", "--print-media-type", "--no-print-media-type", OUTPUTFILE).Document.Objects.Single();

            // Assert
            Assert.IsTrue(page.Web.EnableJavaScript);
            Assert.IsTrue(page.Web.Background);
            Assert.IsFalse(page.Load.DebugJavaScript);
            Assert.AreEqual(MediaType.Screen, page.Web.MediaType);
        }

        /// <summary>
        /// An invalid value of a global option is an error of the command line that names the option
        /// </summary>
        [TestMethod]
        [DataRow("-T", "abc")]
        [DataRow("-s", "A11")]
        [DataRow("-O", "diagonal")]
        [DataRow("--viewport-size", "800")]
        [DataRow("--timeout", "soon")]
        [DataRow("--copies", "2.5")]
        [DataRow("--page-offset", "1.5")]
        [DataRow("--outline-depth", "deep")]
        [DataRow("--load-concurrency", "many")]
        public void CreateSettings_InvalidValue_ThrowsCommandLineException(string option, string value)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", option, value, INPUTFILE, OUTPUTFILE });

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => PdfCommand.CreateSettings(commandLine));

            // Assert
            StringAssert.Contains(exception.Message, value);
            StringAssert.Contains(exception.Message, commandLine.Options.Single().Definition.DisplayName);
        }

        /// <summary>
        /// An invalid value of a page option is an error of the command line that names the option
        /// </summary>
        [TestMethod]
        [DataRow("--zoom", "abc")]
        [DataRow("--javascript-delay", "1.5")]
        [DataRow("--encoding", "not-an-encoding")]
        [DataRow("--load-error-handling", "stop")]
        [DataRow("--header-font-size", "big")]
        [DataRow("--footer-font-size", "1,5")]
        [DataRow("--header-spacing", "far")]
        [DataRow("--footer-spacing", "5km")]
        public void AddObjects_InvalidValue_ThrowsCommandLineException(string option, string value)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", option, value, INPUTFILE, OUTPUTFILE });

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BuildSettings(commandLine, Stream.Null));

            // Assert
            StringAssert.Contains(exception.Message, value);
        }

        #endregion

        #region Headers and footers

        /// <summary>
        /// The text options set the header and the footer of the object, with the spacing in millimeters without unit
        /// </summary>
        [TestMethod]
        public void AddObjects_HeaderFooterTextOptions_SetObject()
        {
            // Arrange
            var args = new[]
            {
                "pdf", "--header-left", "[title]", "--header-center", "Center", "--header-right", "[page]/[topage]",
                "--header-font-name", "Courier New", "--header-font-size", "9.5", "--header-line", "--header-spacing", "3",
                "--footer-left", "[date]", "--footer-center", "[webpage]", "--footer-right", "[sitepage]",
                "--footer-font-name", "Times New Roman", "--footer-font-size", "8", "--footer-line", "--footer-spacing", "0.5cm",
                INPUTFILE, OUTPUTFILE,
            };

            // Act
            var page = BuildSettings(args).Document.Objects.Single();

            // Assert
            Assert.AreEqual("[title]", page.Header.Left);
            Assert.AreEqual("Center", page.Header.Center);
            Assert.AreEqual("[page]/[topage]", page.Header.Right);
            Assert.AreEqual("Courier New", page.Header.FontName);
            Assert.AreEqual(9.5, page.Header.FontSize);
            Assert.IsTrue(page.Header.Line);
            Assert.AreEqual(new Length(3, LengthUnit.Millimeter), page.Header.Spacing);
            Assert.IsNull(page.Header.Html);
            Assert.AreEqual("[date]", page.Footer.Left);
            Assert.AreEqual("[webpage]", page.Footer.Center);
            Assert.AreEqual("[sitepage]", page.Footer.Right);
            Assert.AreEqual("Times New Roman", page.Footer.FontName);
            Assert.AreEqual(8, page.Footer.FontSize);
            Assert.IsTrue(page.Footer.Line);
            Assert.AreEqual(new Length(0.5, LengthUnit.Centimeter), page.Footer.Spacing);
            Assert.IsNull(page.Footer.Html);
        }

        /// <summary>
        /// The options of the line apply in order, and those of the object follow the defaults
        /// </summary>
        [TestMethod]
        public void AddObjects_HeaderFooterLines_LastPrevails()
        {
            // Act
            var objects = BuildSettings("pdf", "--header-line", "--no-footer-line", "cover", "cover.html", "--footer-line", INPUTFILE,
                "--no-header-line", OUTPUTFILE).Document.Objects;

            // Assert
            Assert.IsTrue(objects[0].Header.Line);
            Assert.IsTrue(objects[0].Footer.Line);
            Assert.IsFalse(objects[1].Header.Line);
            Assert.IsFalse(objects[1].Footer.Line);
        }

        /// <summary>
        /// Without header and footer options the object keeps the empty header and footer of the library
        /// </summary>
        [TestMethod]
        public void AddObjects_NoHeaderFooterOptions_KeepsLibraryDefaults()
        {
            // Arrange
            var defaults = new HeaderFooterOptions();

            // Act
            var result = BuildSettings("pdf", INPUTFILE, OUTPUTFILE);

            // Assert
            var page = result.Document.Objects.Single();
            Assert.AreEqual(0, result.Document.PageOffset);
            Assert.IsEmpty(page.Replacements);

            foreach (var headerFooter in new[] { page.Header, page.Footer })
            {
                Assert.IsNull(headerFooter.Left);
                Assert.IsNull(headerFooter.Center);
                Assert.IsNull(headerFooter.Right);
                Assert.AreEqual(defaults.FontName, headerFooter.FontName);
                Assert.AreEqual(defaults.FontSize, headerFooter.FontSize);
                Assert.IsFalse(headerFooter.Line);
                Assert.AreEqual(defaults.Spacing, headerFooter.Spacing);
                Assert.IsNull(headerFooter.Html);
            }
        }

        /// <summary>
        /// --default-header writes the input on the left, the page numbers on the right and the line, without changing the
        /// top margin; a text written after it replaces its text
        /// </summary>
        [TestMethod]
        public void AddObjects_DefaultHeader_SetsTextsAndLine()
        {
            // Arrange
            var defaults = new PdfDocumentOptions();

            // Act
            var result = BuildSettings("pdf", "--default-header", INPUTFILE, "--header-left", "Book", OUTPUTFILE);

            // Assert
            var header = result.Document.Objects.Single().Header;
            Assert.AreEqual("Book", header.Left);
            Assert.IsNull(header.Center);
            Assert.AreEqual("[page]/[topage]", header.Right);
            Assert.IsTrue(header.Line);
            Assert.AreEqual(defaults.Margins.Top, result.Document.Margins.Top);
        }

        /// <summary>
        /// The replacements of the defaults and of the object are added to the object; a name written again, also with other
        /// letter case, takes the last value
        /// </summary>
        [TestMethod]
        public void AddObjects_Replace_SetsReplacements()
        {
            // Act
            var objects = BuildSettings("pdf", "--replace", "author", "Rossi", "--replace", "edition", "1", "cover", "cover.html",
                INPUTFILE, "--replace", "EDITION", "2", "--replace", "empty", "", OUTPUTFILE).Document.Objects;

            // Assert
            Assert.HasCount(2, objects[0].Replacements);
            Assert.AreEqual("Rossi", objects[0].Replacements["author"]);
            Assert.AreEqual("1", objects[0].Replacements["edition"]);
            Assert.HasCount(3, objects[1].Replacements);
            Assert.AreEqual("Rossi", objects[1].Replacements["author"]);
            Assert.AreEqual("2", objects[1].Replacements["edition"]);
            Assert.AreEqual(string.Empty, objects[1].Replacements["empty"]);
        }

        /// <summary>
        /// The page offset is a global option, also negative and written after the inputs
        /// </summary>
        [TestMethod]
        [DataRow("-1", -1)]
        [DataRow("5", 5)]
        public void CreateSettings_PageOffset_SetsDocument(string value, int expected)
        {
            // Act
            var result = BuildSettings("pdf", INPUTFILE, "--page-offset", value, OUTPUTFILE);

            // Assert
            Assert.AreEqual(expected, result.Document.PageOffset);
        }

        /// <summary>
        /// The number of documents loaded at the same time is a global option, also written after the inputs
        /// </summary>
        [TestMethod]
        public void CreateSettings_LoadConcurrency_SetsDocument()
        {
            // Act
            var result = BuildSettings("pdf", INPUTFILE, "--load-concurrency", "1", OUTPUTFILE);

            // Assert
            Assert.AreEqual(1, result.Document.LoadConcurrency);
        }

        /// <summary>
        /// The header and footer documents are files resolved against the current folder, read with the encoding of the object,
        /// or URLs, which ignore it
        /// </summary>
        [TestMethod]
        public void AddObjects_HeaderFooterHtml_CreatesSources()
        {
            // Act
            var page = BuildSettings("pdf", "--encoding", "iso-8859-1", "--header-html", "header.html", "--footer-html",
                "https://example.com/footer.html", INPUTFILE, OUTPUTFILE).Document.Objects.Single();

            // Assert
            Assert.AreEqual(HtmlSourceKind.File, page.Header.Html!.Kind);
            Assert.AreEqual(Path.GetFullPath("header.html"), page.Header.Html.FilePath);
            Assert.AreEqual(28591, page.Header.Html.Encoding!.CodePage);
            Assert.AreEqual(HtmlSourceKind.Url, page.Footer.Html!.Kind);
            Assert.AreEqual(new Uri("https://example.com/footer.html"), page.Footer.Html.Url);
        }

        /// <summary>
        /// A header document written after an input belongs to that object, and replaces the default one
        /// </summary>
        [TestMethod]
        public void AddObjects_HeaderHtmlOfObject_ReplacesDefault()
        {
            // Act
            var objects = BuildSettings("pdf", "--header-html", "header.html", "first.html", "second.html", "--header-html",
                "other.html", OUTPUTFILE).Document.Objects;

            // Assert
            Assert.AreEqual(Path.GetFullPath("header.html"), objects[0].Header.Html!.FilePath);
            Assert.AreEqual(Path.GetFullPath("other.html"), objects[1].Header.Html!.FilePath);
            Assert.IsNull(objects[1].Footer.Html);
        }

        /// <summary>
        /// The standard input cannot be a header or footer document, also when an object reads it
        /// </summary>
        [TestMethod]
        [DataRow("--header-html")]
        [DataRow("--footer-html")]
        public void AddObjects_HeaderFooterHtmlStandardInput_ThrowsCommandLineException(string option)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", option, "-", "-", OUTPUTFILE });

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BuildSettings(commandLine, Stream.Null));

            // Assert
            StringAssert.Contains(exception.Message, option);
        }

        /// <summary>
        /// A text of the defaults and a document of the object in the same header are rejected by the validation of the library,
        /// before the browser is started
        /// </summary>
        [TestMethod]
        public void AddObjects_HeaderTextAndHtml_FailsValidation()
        {
            // Arrange
            var settings = BuildSettings("pdf", "--default-header", INPUTFILE, "--header-html", "header.html", OUTPUTFILE);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => settings.Document.Validate());
        }

        /// <summary>
        /// A replacement with the name of a variable is rejected by the validation of the library
        /// </summary>
        [TestMethod]
        public void AddObjects_ReplaceVariable_FailsValidation()
        {
            // Arrange
            var settings = BuildSettings("pdf", "--replace", "Page", "1", INPUTFILE, OUTPUTFILE);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => settings.Document.Validate());
        }

        #endregion

        #region Outline and table of contents

        /// <summary>
        /// The keyword toc adds a table of contents without origin, in the order of the command line, also more than once
        /// </summary>
        [TestMethod]
        public void AddObjects_TableOfContents_CreatesObjectsInOrder()
        {
            // Act
            var objects = BuildSettings("pdf", "cover", "cover.html", "toc", INPUTFILE, "toc", "page", "toc", OUTPUTFILE).Document.Objects;

            // Assert: the file named toc after the keyword page is a page
            CollectionAssert.AreEqual(
                new[] { PdfObjectKind.Cover, PdfObjectKind.TableOfContents, PdfObjectKind.Page, PdfObjectKind.TableOfContents, PdfObjectKind.Page },
                objects.Select(documentObject => documentObject.Kind).ToList());
            Assert.IsNull(objects[1].Source);
            Assert.IsNotNull(objects[1].TableOfContentsOptions);
            Assert.AreEqual(Path.GetFullPath("toc"), objects[4].Source!.FilePath);
        }

        /// <summary>
        /// A table of contents receives the default page options followed by its page and table of contents options; the page
        /// after it does not receive them
        /// </summary>
        [TestMethod]
        public void AddObjects_TableOfContentsOptions_SetTableOfContents()
        {
            // Arrange
            var args = new[]
            {
                "pdf", "--zoom", "0.5", "--header-left", "[section]", "toc", "--toc-header-text", "Indice", "--toc-level-indentation", "6",
                "--toc-text-size-shrink", "0.9", "--disable-dotted-lines", "--disable-toc-links", "--xsl-style-sheet", "toc.xsl",
                "--zoom", "1.5", "--exclude-from-outline", INPUTFILE, OUTPUTFILE,
            };

            // Act
            var objects = BuildSettings(args).Document.Objects;

            // Assert
            var options = objects[0].TableOfContentsOptions!;
            Assert.AreEqual("Indice", options.Title);
            Assert.AreEqual(new Length(6, LengthUnit.Millimeter), options.LevelIndentation);
            Assert.AreEqual(0.9, options.TextSizeShrink);
            Assert.IsFalse(options.DottedLines);
            Assert.IsFalse(options.Links);
            Assert.AreEqual(Path.GetFullPath("toc.xsl"), options.StyleSheet);
            Assert.AreEqual(1.5, objects[0].Web.Zoom);
            Assert.AreEqual("[section]", objects[0].Header.Left);
            Assert.IsFalse(objects[0].IncludeInOutline);
            Assert.AreEqual(0.5, objects[1].Web.Zoom);
            Assert.AreEqual("[section]", objects[1].Header.Left);
            Assert.IsTrue(objects[1].IncludeInOutline);
        }

        /// <summary>
        /// Without options a table of contents has the defaults of the library
        /// </summary>
        [TestMethod]
        public void AddObjects_TableOfContentsWithoutOptions_KeepsLibraryDefaults()
        {
            // Arrange
            var defaults = new TableOfContentsOptions();

            // Act
            var options = BuildSettings("pdf", "toc", INPUTFILE, OUTPUTFILE).Document.Objects[0].TableOfContentsOptions!;

            // Assert
            Assert.IsNull(options.Title);
            Assert.AreEqual(defaults.LevelIndentation, options.LevelIndentation);
            Assert.AreEqual(defaults.TextSizeShrink, options.TextSizeShrink);
            Assert.IsTrue(options.DottedLines);
            Assert.IsTrue(options.Links);
            Assert.IsNull(options.StyleSheet);
        }

        /// <summary>
        /// The encoding of a table of contents applies to its header document, which is a file
        /// </summary>
        [TestMethod]
        public void AddObjects_TableOfContentsWithHeaderHtml_CreatesSource()
        {
            // Act
            var tableOfContents = BuildSettings("pdf", "toc", "--encoding", "iso-8859-1", "--header-html", "header.html", INPUTFILE, OUTPUTFILE)
                .Document.Objects[0];

            // Assert
            Assert.AreEqual(Path.GetFullPath("header.html"), tableOfContents.Header.Html!.FilePath);
            Assert.AreEqual(28591, tableOfContents.Header.Html.Encoding!.CodePage);
        }

        /// <summary>
        /// An invalid value of a table of contents option is an error of the command line that names the option
        /// </summary>
        [TestMethod]
        [DataRow("--toc-text-size-shrink", "small")]
        [DataRow("--toc-level-indentation", "1em")]
        public void AddObjects_InvalidTableOfContentsValue_ThrowsCommandLineException(string option, string value)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", "toc", option, value, INPUTFILE, OUTPUTFILE });

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BuildSettings(commandLine, Stream.Null));

            // Assert
            StringAssert.Contains(exception.Message, option);
            StringAssert.Contains(exception.Message, value);
        }

        /// <summary>
        /// The outline and back link options are page options, the last one prevails
        /// </summary>
        [TestMethod]
        public void AddObjects_OutlinePageOptions_SetObjects()
        {
            // Act
            var objects = BuildSettings("pdf", "--exclude-from-outline", "--enable-toc-back-links", "first.html", "second.html",
                "--include-in-outline", "--disable-toc-back-links", OUTPUTFILE).Document.Objects;

            // Assert
            Assert.IsFalse(objects[0].IncludeInOutline);
            Assert.IsTrue(objects[0].TableOfContentsBackLinks);
            Assert.IsTrue(objects[1].IncludeInOutline);
            Assert.IsFalse(objects[1].TableOfContentsBackLinks);
        }

        /// <summary>
        /// The outline options are global options: bookmarks, depth and outline file with its full path
        /// </summary>
        [TestMethod]
        [DataRow("--no-outline", false)]
        [DataRow("--outline", true)]
        public void CreateSettings_OutlineOptions_SetDocument(string lastOutline, bool expectedOutline)
        {
            // Act
            var result = BuildSettings("pdf", INPUTFILE, "--outline", "--no-outline", lastOutline, "--outline-depth", "2",
                "--dump-outline", "outline.xml", OUTPUTFILE);

            // Assert
            Assert.AreEqual(expectedOutline, result.Document.Outline);
            Assert.AreEqual(2, result.Document.OutlineDepth);
            Assert.AreEqual(Path.GetFullPath("outline.xml"), result.DumpOutline);
            Assert.IsFalse(result.DumpDefaultTocStyleSheet);
        }

        /// <summary>
        /// Without outline options the document has the defaults of the library and no outline file is written
        /// </summary>
        [TestMethod]
        public void CreateSettings_NoOutlineOptions_KeepsLibraryDefaults()
        {
            // Arrange
            var defaults = new PdfDocumentOptions();

            // Act
            var result = BuildSettings("pdf", INPUTFILE, OUTPUTFILE);

            // Assert
            Assert.AreEqual(defaults.Outline, result.Document.Outline);
            Assert.AreEqual(defaults.OutlineDepth, result.Document.OutlineDepth);
            Assert.IsNull(result.DumpOutline);
        }

        /// <summary>
        /// The standard output is reserved for the PDF, so it cannot receive the outline
        /// </summary>
        [TestMethod]
        public void CreateSettings_DumpOutlineStandardOutput_ThrowsCommandLineException()
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", "--dump-outline", "-", INPUTFILE, OUTPUTFILE });

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => PdfCommand.CreateSettings(commandLine));

            // Assert
            StringAssert.Contains(exception.Message, CliMessages.ValueStandardOutputNotAccepted);
        }

        /// <summary>
        /// --dump-default-toc-xsl needs neither inputs nor output
        /// </summary>
        [TestMethod]
        public void CreateSettings_DumpDefaultTocXsl_SetsSettings()
        {
            // Act
            var result = PdfCommand.CreateSettings(CommandLineParser.Parse(new[] { "pdf", "--dump-default-toc-xsl" }));

            // Assert
            Assert.IsTrue(result.DumpDefaultTocStyleSheet);
        }

        /// <summary>
        /// The outline is written in UTF-8 without byte order mark, as declared by its XML
        /// </summary>
        [TestMethod]
        public void WriteOutline_PathAndXml_WritesUtf8File()
        {
            // Arrange
            const string OUTLINEXML = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<outline title=\"Città\" />";

            using (var folder = new TemporaryFolder())
            {
                var path  = folder.GetFilePath("outline.xml");
                var error = new StringWriter();

                // Act
                var result = PdfCommand.WriteOutline(path, OUTLINEXML, new MessageWriter(error, LogLevel.Info, null));

                // Assert
                Assert.AreEqual(ExitCode.Success, result);
                CollectionAssert.AreEqual(new UTF8Encoding(false).GetBytes(OUTLINEXML), File.ReadAllBytes(path));
                Assert.AreEqual(string.Empty, error.ToString());
            }
        }

        /// <summary>
        /// A file that cannot be written is an error with its path, and a failed conversion
        /// </summary>
        [TestMethod]
        public void WriteOutline_MissingFolder_ReturnsConversionFailed()
        {
            using (var folder = new TemporaryFolder())
            {
                // Arrange
                var path  = Path.Combine(folder.GetFilePath("missing"), "outline.xml");
                var error = new StringWriter();

                // Act
                var result = PdfCommand.WriteOutline(path, "<outline />", new MessageWriter(error, LogLevel.Info, null));

                // Assert
                Assert.AreEqual(ExitCode.ConversionFailed, result);
                StringAssert.Contains(error.ToString(), path);
                Assert.IsFalse(File.Exists(path));
            }
        }

        /// <summary>
        /// Without --dump-outline nothing is written
        /// </summary>
        [TestMethod]
        public void WriteOutline_NoPath_ReturnsSuccess()
        {
            // Arrange
            var error = new StringWriter();

            // Act
            var result = PdfCommand.WriteOutline(null, "<outline />", new MessageWriter(error, LogLevel.Info, null));

            // Assert
            Assert.AreEqual(ExitCode.Success, result);
            Assert.AreEqual(string.Empty, error.ToString());
        }

        #endregion

        #region Inputs

        /// <summary>
        /// A path is a local file resolved against the current folder, read with the given encoding
        /// </summary>
        [TestMethod]
        public void AddObjects_FileInputWithEncoding_CreatesFileSource()
        {
            // Act
            var source = BuildSettings("pdf", "--encoding", "iso-8859-1", INPUTFILE, OUTPUTFILE).Document.Objects.Single().Source!;

            // Assert
            Assert.AreEqual(HtmlSourceKind.File, source.Kind);
            Assert.AreEqual(Path.GetFullPath(INPUTFILE), source.FilePath);
            Assert.AreEqual(28591, source.Encoding!.CodePage);
        }

        /// <summary>
        /// The http, https and file schemes make a URL, ignoring case
        /// </summary>
        [TestMethod]
        [DataRow("http://localhost/page.html")]
        [DataRow("HTTPS://example.com/")]
        [DataRow("file:///C:/folder/page.html")]
        public void AddObjects_UrlInput_CreatesUrlSource(string url)
        {
            // Act
            var source = BuildSettings("pdf", url, OUTPUTFILE).Document.Objects.Single().Source!;

            // Assert
            Assert.AreEqual(HtmlSourceKind.Url, source.Kind);
        }

        /// <summary>
        /// A text without scheme is a file, even if it looks like a host name
        /// </summary>
        [TestMethod]
        public void AddObjects_HostWithoutScheme_CreatesFileSource()
        {
            // Act
            var source = BuildSettings("pdf", "www.example.com", OUTPUTFILE).Document.Objects.Single().Source!;

            // Assert
            Assert.AreEqual(HtmlSourceKind.File, source.Kind);
        }

        /// <summary>
        /// The encoding cannot be applied to a URL
        /// </summary>
        [TestMethod]
        public void AddObjects_UrlWithEncoding_ThrowsCommandLineException()
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", "--encoding", "utf-8", "https://example.com/", OUTPUTFILE });

            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => BuildSettings(commandLine, Stream.Null));
        }

        /// <summary>
        /// The standard input is read whole as UTF-8, with the current folder as base of the relative resources
        /// </summary>
        [TestMethod]
        public void AddObjects_StandardInput_ReadsUtf8Text()
        {
            // Act
            var source = BuildSettings(new UTF8Encoding(false).GetBytes(ACCENTEDHTML), "pdf", "-", OUTPUTFILE).Document.Objects.Single().Source!;

            // Assert
            Assert.AreEqual(HtmlSourceKind.Html, source.Kind);
            Assert.AreEqual(ACCENTEDHTML, source.Html);
            Assert.AreEqual(new Uri(Path.GetFullPath(".") + Path.DirectorySeparatorChar), source.BaseUri);
        }

        /// <summary>
        /// The standard input is decoded with the given encoding
        /// </summary>
        [TestMethod]
        public void AddObjects_StandardInputWithEncoding_DecodesText()
        {
            // Act
            var source = BuildSettings(Encoding.GetEncoding("iso-8859-1").GetBytes(ACCENTEDHTML), "pdf", "--encoding", "iso-8859-1", "-", OUTPUTFILE)
                .Document.Objects.Single().Source!;

            // Assert
            Assert.AreEqual(ACCENTEDHTML, source.Html);
        }

        /// <summary>
        /// Without encoding a byte order mark tells the encoding of the standard input
        /// </summary>
        [TestMethod]
        public void AddObjects_StandardInputWithUtf16Bom_DecodesText()
        {
            // Arrange
            var encoding = new UnicodeEncoding(false, true);
            var bytes    = encoding.GetPreamble().Concat(encoding.GetBytes(ACCENTEDHTML)).ToArray();

            // Act
            var source = BuildSettings(bytes, "pdf", "-", OUTPUTFILE).Document.Objects.Single().Source!;

            // Assert
            Assert.AreEqual(ACCENTEDHTML, source.Html);
        }

        #endregion

        #region Network

        /// <summary>
        /// The global network options set the network of the document and the browser; the exceptions of the proxy are
        /// added also when written before --proxy, and a cookie has no domain
        /// </summary>
        [TestMethod]
        public void CreateSettings_NetworkOptions_SetDocumentAndBrowser()
        {
            // Arrange
            var args = new[]
            {
                "pdf", "--bypass-proxy-for", "<-loopback>", "-p", "user:secret@proxy.example.com:3128", INPUTFILE,
                "--bypass-proxy-for", "*.example.com", "--cookie", "session", "a%20b", "--cookie-jar", "cookies.txt",
                "--ignore-certificate-errors", "--allow-local-network-access", OUTPUTFILE,
            };

            // Act
            var result = BuildSettings(args);

            // Assert
            var proxy = result.Document.Network.Proxy!;
            Assert.AreEqual(new Uri("http://proxy.example.com:3128"), proxy.Server);
            Assert.AreEqual("user", proxy.UserName);
            Assert.AreEqual("secret", proxy.Password);
            CollectionAssert.AreEqual(new[] { "<-loopback>", "*.example.com" }, proxy.BypassList.ToList());
            var cookie = result.Document.Network.Cookies.Single();
            Assert.AreEqual("session", cookie.Name);
            Assert.AreEqual("a%20b", cookie.Value);
            Assert.AreEqual(string.Empty, cookie.Domain);
            Assert.AreEqual(Path.GetFullPath("cookies.txt"), result.CookieJar);
            Assert.IsTrue(result.Document.Network.IgnoreCertificateErrors);
            Assert.IsTrue(result.Browser.AllowLocalNetworkAccess);
        }

        /// <summary>
        /// Without network options the defaults of the library are kept: proxy of the system, no cookies and no cookie file
        /// </summary>
        [TestMethod]
        public void CreateSettings_NoNetworkOptions_KeepsLibraryDefaults()
        {
            // Act
            var result = BuildSettings("pdf", INPUTFILE, OUTPUTFILE);

            // Assert
            Assert.IsNull(result.Document.Network.Proxy);
            Assert.IsEmpty(result.Document.Network.Cookies);
            Assert.IsFalse(result.Document.Network.IgnoreCertificateErrors);
            Assert.IsFalse(result.Browser.AllowLocalNetworkAccess);
            Assert.IsNull(result.CookieJar);
        }

        /// <summary>
        /// --proxy none is the direct connection, which accepts exceptions as well
        /// </summary>
        [TestMethod]
        public void CreateSettings_ProxyNone_SetsDirectConnection()
        {
            // Act
            var result = BuildSettings("pdf", "--proxy", "none", "--bypass-proxy-for", "localhost", INPUTFILE, OUTPUTFILE);

            // Assert
            Assert.IsNotNull(result.Document.Network.Proxy);
            Assert.IsNull(result.Document.Network.Proxy.Server);
            CollectionAssert.AreEqual(new[] { "localhost" }, result.Document.Network.Proxy.BypassList.ToList());
        }

        /// <summary>
        /// Exceptions without --proxy are an error of the command line: the proxy of the system has its own
        /// </summary>
        [TestMethod]
        public void CreateSettings_BypassWithoutProxy_ThrowsCommandLineException()
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf", "--bypass-proxy-for", "localhost", INPUTFILE, OUTPUTFILE });

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => PdfCommand.CreateSettings(commandLine));

            // Assert
            StringAssert.Contains(exception.Message, "--bypass-proxy-for");
        }

        /// <summary>
        /// An invalid proxy, cookie name or cookie file is an error of the command line that names the option
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "--proxy", "@proxy.example.com" },  "@proxy.example.com")]
        [DataRow(new[] { "--cookie", "a;b", "value" },        "a;b value")]
        [DataRow(new[] { "--cookie", "", "value" },           " value")]
        [DataRow(new[] { "--cookie-jar", "-" },               "-")]
        public void CreateSettings_InvalidNetworkValue_ThrowsCommandLineException(string[] option, string value)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf" }.Concat(option).Concat(new[] { INPUTFILE, OUTPUTFILE }).ToArray());

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => PdfCommand.CreateSettings(commandLine));

            // Assert
            StringAssert.Contains(exception.Message, option[0]);
            StringAssert.Contains(exception.Message, value);
        }

        /// <summary>
        /// The page options of the requests set every object after the defaults: headers, POST fields with text and file,
        /// credentials, local files, images and resource errors
        /// </summary>
        [TestMethod]
        public void AddObjects_RequestOptions_SetObjects()
        {
            // Arrange
            var args = new[]
            {
                "pdf", "--custom-header", "X-Token", "abc", "--custom-header-propagation", "--username", "user", "--no-images",
                "--load-media-error-handling", "abort", "--disable-local-file-access", "--allow", "images",
                "https://example.com/form", "--post", "field", "value", "--post-file", "upload", "data.bin", "--password", "secret",
                "--custom-header", "x-token", "def", "--no-custom-header-propagation",
                INPUTFILE, "--enable-local-file-access", "--images", "--load-media-error-handling", "skip", OUTPUTFILE,
            };

            // Act
            var objects = BuildSettings(args).Document.Objects;

            // Assert: the header with the same name ignoring case replaces the default
            var first = objects[0].Requests;
            Assert.AreEqual("def", first.Headers.Single().Value);
            Assert.IsFalse(first.PropagateHeaders);
            Assert.AreEqual(2, first.PostFields.Count);
            Assert.AreEqual("field", first.PostFields[0].Name);
            Assert.AreEqual("value", first.PostFields[0].Value);
            Assert.IsFalse(first.PostFields[0].IsFile);
            Assert.AreEqual("upload", first.PostFields[1].Name);
            Assert.AreEqual(Path.GetFullPath("data.bin"), first.PostFields[1].Value);
            Assert.IsTrue(first.PostFields[1].IsFile);
            Assert.AreEqual("user", first.UserName);
            Assert.AreEqual("secret", first.Password);
            Assert.IsFalse(first.LoadImages);
            Assert.IsFalse(first.LocalFileAccess);
            CollectionAssert.AreEqual(new[] { Path.GetFullPath("images") }, first.AllowedPaths.ToList());
            Assert.AreEqual(LoadErrorHandling.Abort, objects[0].Load.ResourceErrorHandling);

            var second = objects[1].Requests;
            Assert.AreEqual("abc", second.Headers["X-Token"]);
            Assert.IsTrue(second.PropagateHeaders);
            Assert.IsEmpty(second.PostFields);
            Assert.AreEqual("user", second.UserName);
            Assert.IsNull(second.Password);
            Assert.IsTrue(second.LoadImages);
            Assert.IsTrue(second.LocalFileAccess);
            Assert.AreEqual(LoadErrorHandling.Skip, objects[1].Load.ResourceErrorHandling);
        }

        /// <summary>
        /// Without the request options the objects keep the defaults of the library
        /// </summary>
        [TestMethod]
        public void AddObjects_NoRequestOptions_KeepsLibraryDefaults()
        {
            // Arrange
            var defaults = new RequestOptions();

            // Act
            var documentObject = BuildSettings("pdf", INPUTFILE, OUTPUTFILE).Document.Objects.Single();

            // Assert
            Assert.IsEmpty(documentObject.Requests.Headers);
            Assert.AreEqual(defaults.PropagateHeaders, documentObject.Requests.PropagateHeaders);
            Assert.IsEmpty(documentObject.Requests.PostFields);
            Assert.IsNull(documentObject.Requests.UserName);
            Assert.AreEqual(defaults.LocalFileAccess, documentObject.Requests.LocalFileAccess);
            Assert.IsEmpty(documentObject.Requests.AllowedPaths);
            Assert.AreEqual(defaults.LoadImages, documentObject.Requests.LoadImages);
            Assert.AreEqual(new LoadOptions().ResourceErrorHandling, documentObject.Load.ResourceErrorHandling);
        }

        /// <summary>
        /// An invalid value of a request option is an error of the command line that names the option
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "--post", "", "value" },             "--post")]
        [DataRow(new[] { "--post-file", "field", "" },        "--post-file")]
        [DataRow(new[] { "--load-media-error-handling", "x" }, "--load-media-error-handling")]
        public void AddObjects_InvalidRequestValue_ThrowsCommandLineException(string[] option, string name)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "pdf" }.Concat(option).Concat(new[] { INPUTFILE, OUTPUTFILE }).ToArray());

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BuildSettings(commandLine, Stream.Null));

            // Assert
            StringAssert.Contains(exception.Message, name);
        }

        /// <summary>
        /// The POST fields of a local input are rejected by the validation of the library, before the browser
        /// </summary>
        [TestMethod]
        public void Validate_PostWithLocalInput_ThrowsArgumentException()
        {
            // Arrange
            var settings = BuildSettings("pdf", INPUTFILE, "--post", "field", "value", OUTPUTFILE);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => settings.Document.Validate());
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Builds the settings of a command line with an empty standard input
        /// </summary>
        /// <param name="args">Command line arguments</param>
        /// <returns>Settings of the pdf command</returns>
        private static PdfCommandSettings BuildSettings(params string[] args)
            => BuildSettings(Array.Empty<byte>(), args);

        /// <summary>
        /// Builds the settings of a command line with the given standard input
        /// </summary>
        /// <param name="input">Bytes of the standard input</param>
        /// <param name="args">Command line arguments</param>
        /// <returns>Settings of the pdf command</returns>
        private static PdfCommandSettings BuildSettings(byte[] input, params string[] args)
        {
            PdfCommandSettings result;

            using (var stream = new MemoryStream(input))
            {
                result = BuildSettings(CommandLineParser.Parse(args), stream);
            }

            return result;
        }

        /// <summary>
        /// Builds the settings of a command line as the conversion does: global options, then the objects
        /// </summary>
        /// <param name="commandLine">Command line of the pdf command</param>
        /// <param name="input">Standard input</param>
        /// <returns>Settings of the pdf command with the objects</returns>
        private static PdfCommandSettings BuildSettings(ParsedCommandLine commandLine, Stream input)
        {
            var result = PdfCommand.CreateSettings(commandLine);

            PdfCommand.AddObjects(commandLine, result, input);

            return result;
        }

        #endregion

        #endregion
    }
}
