using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Cli.Tests.TestSupport;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;
using PdfSharp.Pdf.IO;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;

namespace OSKHtmlToPdf.Cli.Tests
{
    /// <summary>
    /// Tests of the program run in the process: help, version, errors of the command line, language, exit codes and, with the
    /// browser, conversions from file and standard input to file and standard output
    /// </summary>
    [TestClass]
    public class ProgramTests
    {
        #region Constants

        private const string ENGLISH = "en";
        private const string ITALIAN = "it";

        private const string PAGETOKEN = "PROGRAMTESTTOKEN";
        private const string PAGEHTML  = "<html><body><p>" + PAGETOKEN + " è</p></body></html>";
        private const string PDFTITLE  = "Titolo è €";

        private const string COVERTITLE = "Cover title";

        private const string FOOTERTOKEN = "FOOTERTOKEN";

        /// <summary>
        /// Namespace of the XML of the outline
        /// </summary>
        private const string OUTLINENAMESPACE = "http://wkhtmltopdf.org/outline";

        /// <summary>
        /// Page of the test server for the network options, with a style sheet, and its text
        /// </summary>
        private const string NETWORKPAGE      = "Network/page.html";
        private const string NETWORKPAGETOKEN = "NETWORKPAGETOKEN";

        /// <summary>
        /// Folder outside the folder of a local page, allowed with --allow
        /// </summary>
        private const string ALLOWEDFOLDER = "allowed";

        /// <summary>
        /// Image of the local pages
        /// </summary>
        private const string SVGIMAGE = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>";

        #endregion

        #region Methods

        #region Help, version and errors

        /// <summary>
        /// The help goes to the standard output, with exit code 0: the general help without a command, the help of the
        /// command with a command, also after the common options
        /// </summary>
        [TestMethod]
        [DataRow("--help",                         "--log-level")]
        [DataRow("-h",                             "--log-level")]
        [DataRow("pdf --help",                     "--page-size")]
        [DataRow("--language en pdf --help",       "--page-size")]
        [DataRow("image --help",                   "--crop-x")]
        [DataRow("install-browser -h",             BrowserInstaller.BUILDID)]
        [DataRow("--version --help",               "--log-level")]
        public void RunAsync_Help_WritesHelpOnStandardOutput(string commandLine, string expected)
        {
            // Act
            var result = ProgramRun.Run(commandLine.Split(' '));

            // Assert
            Assert.AreEqual(ExitCode.Success, result.ExitCode);
            StringAssert.Contains(result.OutputText, expected);
            Assert.IsEmpty(result.Output);
            Assert.AreEqual(string.Empty, result.Error);
        }

        /// <summary>
        /// --license writes the license of the program and the notices of the third party components on the standard output,
        /// with exit code 0, also after a command
        /// </summary>
        [TestMethod]
        [DataRow("--license")]
        [DataRow("pdf --license")]
        public void RunAsync_License_WritesLicenseAndNotices(string commandLine)
        {
            // Arrange
            var license       = LicenseWriter.ReadResource(LicenseWriter.LICENSERESOURCE).TrimEnd();
            var notices       = LicenseWriter.ReadResource(LicenseWriter.NOTICESRESOURCE).TrimEnd();
            var dotNetNotices = LicenseWriter.ReadResource(LicenseWriter.DOTNETNOTICESRESOURCE).TrimEnd();

            // Act
            var result = ProgramRun.Run(commandLine.Split(' '));

            // Assert
            Assert.AreEqual(ExitCode.Success, result.ExitCode);
            StringAssert.StartsWith(result.OutputText, license);
            StringAssert.Contains(result.OutputText, notices);
            StringAssert.EndsWith(result.OutputText.TrimEnd(), dotNetNotices);
            Assert.AreEqual(string.Empty, result.Error);
        }

        /// <summary>
        /// The command written after the common options is run: with an option of the command written before it, the error
        /// lists the commands that accept the option
        /// </summary>
        [TestMethod]
        public void RunAsync_CommandAfterCommonOptions_IsRun()
        {
            // Arrange
            var expected = string.Format(CultureInfo.InvariantCulture, GetMessage(nameof(CliMessages.OptionRequiresCommand), ITALIAN),
                "--page-size", "pdf");

            // Act
            var dump  = ProgramRun.Run("--language", ITALIAN, "-q", "pdf", "--dump-default-toc-xsl");
            var error = ProgramRun.Run("--language", ITALIAN, "--page-size", "A4", "pdf", "page.html", "page.pdf");

            // Assert
            Assert.AreEqual(ExitCode.Success, dump.ExitCode);
            StringAssert.Contains(dump.OutputText, "xsl:stylesheet");
            Assert.AreEqual(ExitCode.InvalidCommandLine, error.ExitCode);
            StringAssert.Contains(error.Error, expected);
        }

        /// <summary>
        /// The version names the pinned browser build
        /// </summary>
        [TestMethod]
        public void RunAsync_Version_WritesVersionWithBrowserBuild()
        {
            // Act
            var result = ProgramRun.Run("--version");

            // Assert
            Assert.AreEqual(ExitCode.Success, result.ExitCode);
            StringAssert.Contains(result.OutputText, BrowserInstaller.BUILDID);
        }

        /// <summary>
        /// Without a command the program reports the error with the hint to the help
        /// </summary>
        [TestMethod]
        public void RunAsync_NoArguments_ReturnsInvalidCommandLine()
        {
            // Act
            var result = ProgramRun.Run("--language", ENGLISH);

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
            StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.CommandMissing), ENGLISH));
            StringAssert.Contains(result.Error, "--help");
        }

        /// <summary>
        /// The errors of the command line are in the language of --language, wherever it is written
        /// </summary>
        [TestMethod]
        public void RunAsync_ItalianLanguage_WritesItalianError()
        {
            // Arrange
            var expected = string.Format(CultureInfo.InvariantCulture, GetMessage(nameof(CliMessages.OptionUnknown), ITALIAN), "--zom");

            // Act
            var result = ProgramRun.Run("pdf", "--zom", "2", "--language", ITALIAN);

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
            StringAssert.Contains(result.Error, expected);
        }

        /// <summary>
        /// An unsupported language is an error of the command line
        /// </summary>
        [TestMethod]
        public void RunAsync_UnsupportedLanguage_ReturnsInvalidCommandLine()
        {
            // Act
            var result = ProgramRun.Run("--help", "--language", "de");

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
        }

        /// <summary>
        /// The program restores the UI culture of the caller after applying --language
        /// </summary>
        [TestMethod]
        public void RunAsync_Language_RestoresCulture()
        {
            // Arrange
            var previousCulture = CultureInfo.CurrentUICulture;

            // Act
            ProgramRun.Run("--help", "--language", previousCulture.TwoLetterISOLanguageName == ITALIAN ? ENGLISH : ITALIAN);

            // Assert
            Assert.AreEqual(previousCulture, CultureInfo.CurrentUICulture);
            Assert.IsNull(CultureInfo.DefaultThreadCurrentUICulture);
        }

        /// <summary>
        /// Options rejected by the validation of the library are errors of the command line, reported before the browser
        /// </summary>
        [TestMethod]
        public void RunAsync_IncompletePageSize_ReturnsInvalidCommandLine()
        {
            // Act
            var result = ProgramRun.Run("pdf", "--page-width", "100mm", "page.html", "page.pdf");

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
        }

        /// <summary>
        /// A number of copies lower than 1, rejected by the validation of the library, is an error of the command line
        /// </summary>
        [TestMethod]
        public void RunAsync_ZeroCopies_ReturnsInvalidCommandLine()
        {
            // Act
            var result = ProgramRun.Run("pdf", "--copies", "0", "page.html", "page.pdf");

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
        }

        /// <summary>
        /// The errors of the header and footer options are errors of the command line, reported before the browser: text and
        /// document in the same header, also when the text comes from --default-header, the standard input as document, a
        /// replacement with the name of a variable, and --replace without its value
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "pdf", "--header-left", "x", "--header-html", "header.html", "page.html", "page.pdf" })]
        [DataRow(new[] { "pdf", "--default-header", "page.html", "--header-html", "header.html", "page.pdf" })]
        [DataRow(new[] { "pdf", "--footer-html", "-", "page.html", "page.pdf" })]
        [DataRow(new[] { "pdf", "--replace", "topage", "9", "page.html", "page.pdf" })]
        [DataRow(new[] { "pdf", "page.html", "page.pdf", "--replace", "name" })]
        public void RunAsync_InvalidHeaderFooterOptions_ReturnsInvalidCommandLine(string[] args)
        {
            // Act
            var result = ProgramRun.Run(args);

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
            Assert.AreNotEqual(string.Empty, result.Error);
        }

        /// <summary>
        /// The errors of the table of contents options are errors of the command line, reported before the browser: an option
        /// of the table of contents outside it, toc in the position of the output, a document of tables of contents only
        /// (rejected by the library), an invalid factor and the standard output for the outline
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "pdf", "page.html", "--toc-header-text", "Index", "page.pdf" })]
        [DataRow(new[] { "pdf", "page.html", "toc" })]
        [DataRow(new[] { "pdf", "toc", "toc", "page.pdf" })]
        [DataRow(new[] { "pdf", "toc", "--toc-text-size-shrink", "0", "page.html", "page.pdf" })]
        [DataRow(new[] { "pdf", "--dump-outline", "-", "page.html", "page.pdf" })]
        public void RunAsync_InvalidTableOfContentsOptions_ReturnsInvalidCommandLine(string[] args)
        {
            // Act
            var result = ProgramRun.Run(args);

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
            Assert.AreNotEqual(string.Empty, result.Error);
        }

        /// <summary>
        /// --dump-default-toc-xsl writes the default style sheet on the standard output, without inputs and without browser
        /// </summary>
        [TestMethod]
        public void RunAsync_DumpDefaultTocXsl_WritesStyleSheet()
        {
            // Act
            var result = ProgramRun.Run("pdf", "--browser", Path.Combine(Path.GetTempPath(), "missing-browser.exe"), "--dump-default-toc-xsl");

            // Assert
            Assert.AreEqual(ExitCode.Success, result.ExitCode);
            Assert.AreEqual(Options.TableOfContentsOptions.DefaultStyleSheet, result.OutputText);
            Assert.IsEmpty(result.Output);
            Assert.AreEqual(string.Empty, result.Error);
        }

        /// <summary>
        /// A browser that does not exist gives the exit code of the unavailable browser; -q hides the message
        /// </summary>
        [TestMethod]
        public void RunAsync_MissingBrowserQuiet_ReturnsBrowserUnavailableWithoutMessages()
        {
            // Act
            var result = ProgramRun.Run("pdf", "-q", "--browser", Path.Combine(Path.GetTempPath(), "missing-browser.exe"), "page.html", "page.pdf");

            // Assert
            Assert.AreEqual(ExitCode.BrowserUnavailable, result.ExitCode);
            Assert.AreEqual(string.Empty, result.Error);
        }

        /// <summary>
        /// The errors of the browser give exit code 3, the other errors of the conversion exit code 1
        /// </summary>
        [TestMethod]
        [DataRow(ConversionError.BrowserNotFound, (int)ExitCode.BrowserUnavailable)]
        [DataRow(ConversionError.BrowserLaunchFailed, (int)ExitCode.BrowserUnavailable)]
        [DataRow(ConversionError.BrowserDownloadFailed, (int)ExitCode.BrowserUnavailable)]
        [DataRow(ConversionError.LoadFailed, (int)ExitCode.ConversionFailed)]
        [DataRow(ConversionError.Timeout, (int)ExitCode.ConversionFailed)]
        [DataRow(ConversionError.NoPageToPrint, (int)ExitCode.ConversionFailed)]
        [DataRow(ConversionError.PrintFailed, (int)ExitCode.ConversionFailed)]
        [DataRow(ConversionError.OutputFailed, (int)ExitCode.ConversionFailed)]
        [DataRow(ConversionError.CompositionFailed, (int)ExitCode.ConversionFailed)]
        [DataRow(ConversionError.CaptureFailed, (int)ExitCode.ConversionFailed)]
        [DataRow(ConversionError.BrowserDisconnected, (int)ExitCode.ConversionFailed)]
        public void GetExitCode_ConversionError_ReturnsExitCode(ConversionError error, int expected)
        {
            // Act
            var result = Program.GetExitCode(error);

            // Assert
            Assert.AreEqual((ExitCode)expected, result);
        }

        #endregion

        #region Conversions

        /// <summary>
        /// A local file is converted to a PDF file, with the phases and the browser among the messages
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_FileToFile_WritesPdfFile()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var input  = folder.GetFilePath("page.html");
                var output = folder.GetFilePath("page.pdf");
                File.WriteAllText(input, PAGEHTML);

                // Act
                var result = ProgramRun.Run("pdf", "--language", ENGLISH, "--browser", browser, input, output);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                Assert.StartsWith(ProgramRun.PDFHEADER, Encoding.ASCII.GetString(File.ReadAllBytes(output).Take(5).ToArray()));
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.PhaseLoadingPages), ENGLISH));
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.PhasePrintingPages), ENGLISH));
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.PhaseComposingDocument), ENGLISH));
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.ConversionDone), ENGLISH));
                StringAssert.Contains(result.Error, browser);
                Assert.IsEmpty(result.Output);
            }
        }

        /// <summary>
        /// The title of the command line is written in the PDF, also without compression
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_TitleWithoutCompression_WritesTitle()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var input  = folder.GetFilePath("page.html");
                var output = folder.GetFilePath("page.pdf");
                File.WriteAllText(input, PAGEHTML);

                // Act
                var result = ProgramRun.Run("pdf", "--browser", browser, "--title", PDFTITLE, "--no-pdf-compression", input, output);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);

                using (var document = PdfReader.Open(output, PdfDocumentOpenMode.Import))
                {
                    Assert.AreEqual(PDFTITLE, document.Info.Title);
                }
            }
        }

        /// <summary>
        /// A cover and two pages become one PDF with a page for each object, the title of the cover (the first object) and the
        /// progress of every phase with several objects among the messages
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_CoverAndTwoPages_WritesOnePdfWithProgress()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var cover  = folder.GetFilePath("cover.html");
                var first  = folder.GetFilePath("first.html");
                var second = folder.GetFilePath("second.html");
                var output = folder.GetFilePath("book.pdf");
                File.WriteAllText(cover, "<html><head><title>" + COVERTITLE + "</title></head><body><p>Cover</p></body></html>");
                File.WriteAllText(first, PAGEHTML);
                File.WriteAllText(second, PAGEHTML);

                // Act
                var result = ProgramRun.Run("pdf", "--language", ENGLISH, "--browser", browser, "cover", cover, first, second, output);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                StringAssert.Contains(result.Error, GetProgressMessage(nameof(CliMessages.PhaseLoadingPages), 3));
                StringAssert.Contains(result.Error, GetProgressMessage(nameof(CliMessages.PhaseResolvingLinks), 3));
                StringAssert.Contains(result.Error, GetProgressMessage(nameof(CliMessages.PhasePrintingPages), 3));

                using (var document = PdfReader.Open(output, PdfDocumentOpenMode.Import))
                {
                    Assert.AreEqual(3, document.PageCount);
                    Assert.AreEqual(COVERTITLE, document.Info.Title);
                }
            }
        }

        /// <summary>
        /// Two copies of a cover and a page without collation repeat every page for each copy before the next one
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_TwoCopiesNotCollated_RepeatsEveryPage()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var cover  = folder.GetFilePath("cover.html");
                var page   = folder.GetFilePath("page.html");
                var output = folder.GetFilePath("book.pdf");
                File.WriteAllText(cover, "<html><body><p>COVERTOKEN</p></body></html>");
                File.WriteAllText(page, "<html><body><p>PAGETOKEN</p></body></html>");

                // Act
                var result = ProgramRun.Run("pdf", "--browser", browser, "--copies", "2", "--no-collate", "cover", cover, page, output);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);

                using (var document = PdfDocument.Open(output))
                {
                    var texts = document.GetPages().Select(pdfPage => pdfPage.Text).ToArray();
                    CollectionAssert.AreEqual(new[] { "COVERTOKEN", "COVERTOKEN", "PAGETOKEN", "PAGETOKEN" }, texts);
                }
            }
        }

        /// <summary>
        /// With -g every page has a graphics state with the Saturation blend mode, and the text stays extractable
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_Grayscale_WritesBlendOnEveryPage()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var cover  = folder.GetFilePath("cover.html");
                var page   = folder.GetFilePath("page.html");
                var output = folder.GetFilePath("gray.pdf");
                File.WriteAllText(cover, "<html><body><p style=\"color: red\">COVERTOKEN</p></body></html>");
                File.WriteAllText(page, "<html><body><p style=\"background: blue; color: yellow\">PAGETOKEN</p></body></html>");

                // Act
                var result = ProgramRun.Run("pdf", "--browser", browser, "-g", "cover", cover, page, output);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);

                using (var document = PdfReader.Open(output, PdfDocumentOpenMode.Import))
                {
                    var blendModes = document.Pages.Cast<PdfSharp.Pdf.PdfPage>()
                        .Select(pdfPage => pdfPage.Resources.Elements.GetDictionary("/ExtGState")!)
                        .Select(states => states.Elements.Keys
                            .Select(key => states.Elements.GetDictionary(key)?.Elements.GetName("/BM"))
                            .Contains("/Saturation"))
                        .ToArray();
                    CollectionAssert.AreEqual(new[] { true, true }, blendModes);
                }

                using (var document = PdfDocument.Open(output))
                {
                    var texts = document.GetPages().Select(pdfPage => pdfPage.Text).ToArray();
                    CollectionAssert.AreEqual(new[] { "COVERTOKEN", "PAGETOKEN" }, texts);
                }
            }
        }

        /// <summary>
        /// A book of a cover and two chapters with title, two copies and the external links disabled: the links between the
        /// objects of every copy point to the pages of the same copy, and the external links are removed
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_BookWithLinksBetweenObjects_WritesLinksOfEveryCopy()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var cover  = folder.GetFilePath("cover.html");
                var first  = folder.GetFilePath("chapter1.html");
                var second = folder.GetFilePath("chapter2.html");
                var output = folder.GetFilePath("book.pdf");
                File.WriteAllText(cover, "<html><body><p>COVERTOKEN</p><p><a href=\"chapter2.html#section\">SECTION</a></p></body></html>");
                File.WriteAllText(first, "<html><body><p>FIRSTTOKEN</p><p><a href=\"chapter2.html\">CHAPTER</a></p>"
                    + "<p><a href=\"https://example.com/\">EXTERNAL</a></p></body></html>");
                File.WriteAllText(second, "<html><body><p>SECONDTOKEN</p><h2 id=\"section\">SECTIONTOKEN</h2></body></html>");

                // Act
                var result = ProgramRun.Run("pdf", "--browser", browser, "--title", "Book", "--copies", "2", "--disable-external-links",
                    "cover", cover, first, second, output);

                // Assert: pages cover, chapter 1, chapter 2, then the second copy
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);

                using (var document = PdfDocument.Open(output))
                {
                    var targets = new[] { 1, 2, 4, 5 }
                        .Select(pageNumber => document.GetPage(pageNumber).GetAnnotations().Single().Action)
                        .Cast<GoToAction>()
                        .Select(action => action.Destination.PageNumber)
                        .ToArray();
                    Assert.AreEqual(6, document.NumberOfPages);
                    Assert.AreEqual("Book", document.Information.Title);
                    CollectionAssert.AreEqual(new[] { 3, 3, 6, 6 }, targets);
                }
            }
        }

        /// <summary>
        /// A book of a cover and two chapters, the first of two sheets, with a text header, an HTML footer with a replacement
        /// and --page-offset -1: the cover has neither header nor footer but counts, so the chapters are numbered from 1, and
        /// the phases of the headers and footers are among the messages, with two documents shared by the chapters
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_BookWithHeaderAndFooter_NumbersPagesAfterCover()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var cover  = folder.GetFilePath("cover.html");
                var first  = folder.GetFilePath("chapter1.html");
                var second = folder.GetFilePath("chapter2.html");
                var footer = folder.GetFilePath("footer.html");
                var output = folder.GetFilePath("book.pdf");
                File.WriteAllText(cover, "<html><body><p>COVERTOKEN</p></body></html>");
                File.WriteAllText(first, "<html><body><p>FIRSTTOKEN</p><p style=\"break-before: page\">NEXTTOKEN</p></body></html>");
                File.WriteAllText(second, "<html><body><p>SECONDTOKEN</p></body></html>");
                File.WriteAllText(footer, "<html><body style=\"margin: 0\"><p style=\"margin: 0\">" + FOOTERTOKEN
                    + "<span class=\"sitepage\">0</span>OF<span class=\"sitepages\">0</span>-<span class=\"edition\">X</span></p></body></html>");

                // Act
                var result = ProgramRun.Run("pdf", "--language", ENGLISH, "--browser", browser, "--header-right", "[page]/[topage]",
                    "--footer-html", footer, "--replace", "edition", "ED7", "--page-offset", "-1", "cover", cover, first, second, output);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.PhaseLoadingHeadersAndFooters), ENGLISH));
                StringAssert.Contains(result.Error, GetProgressMessage(nameof(CliMessages.PhasePrintingHeadersAndFooters), 2));

                using (var document = PdfDocument.Open(output))
                {
                    var words = document.GetPages().Select(pdfPage => pdfPage.GetWords().Select(word => word.Text).ToList()).ToList();
                    Assert.HasCount(4, words);
                    CollectionAssert.AreEqual(new[] { "COVERTOKEN" }, words[0]);
                    CollectionAssert.AreEquivalent(new[] { "FIRSTTOKEN", "1/3", FOOTERTOKEN + "1OF2-ED7" }, words[1]);
                    CollectionAssert.AreEquivalent(new[] { "NEXTTOKEN", "2/3", FOOTERTOKEN + "2OF2-ED7" }, words[2]);
                    CollectionAssert.AreEquivalent(new[] { "SECONDTOKEN", "3/3", FOOTERTOKEN + "1OF1-ED7" }, words[3]);
                }
            }
        }

        /// <summary>
        /// --default-header writes the path of the input on the left and the page numbers on the right; a path that wraps on
        /// several lines of its column is measured before the printing and printed whole, with the page numbers (intervento 009)
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_DefaultHeader_WritesInputAndPageNumbers()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var input  = folder.GetFilePath("a-long-name-of-the-input-file-so-that-its-full-path-wraps-in-the-left-column.html");
                var output = folder.GetFilePath("page.pdf");
                File.WriteAllText(input, "<html><body><p>PAGETOKEN</p></body></html>");

                // Act: only warnings and errors, so the standard error is empty without the warning of a clipped header
                var result = ProgramRun.Run("pdf", "--browser", browser, "--log-level", "warn", "--default-header", input, output);

                // Assert: the path is split into words at the ends of its lines
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                Assert.AreEqual(string.Empty, result.Error);

                using (var document = PdfDocument.Open(output))
                {
                    var words = document.GetPage(1).GetWords().Select(word => word.Text).ToList();
                    CollectionAssert.Contains(words, "PAGETOKEN");
                    CollectionAssert.Contains(words, "1/1");
                    StringAssert.Contains(string.Concat(words), input.Replace(" ", string.Empty), string.Join(" ", words));
                }
            }
        }

        /// <summary>
        /// Exit criterion of the command line of phase 5: a book of a cover, a table of contents and two chapters, with the
        /// section in the header, the page numbers in the footer and the outline in a file. The table of contents counts in
        /// the numbering and lists itself and the headings of the chapters, the cover has no entries, the outline file has the
        /// page numbers of the table of contents, the bookmarks follow the headings and each page shows its section
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_BookWithTableOfContents_WritesTableOfContentsBookmarksAndOutline()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var cover   = folder.GetFilePath("cover.html");
                var first   = folder.GetFilePath("chapter1.html");
                var second  = folder.GetFilePath("chapter2.html");
                var outline = folder.GetFilePath("book.xml");
                var output  = folder.GetFilePath("book.pdf");
                File.WriteAllText(cover, "<html><head><title>Cover</title></head><body><h1>COVERTOKEN</h1></body></html>");
                File.WriteAllText(first, "<html><head><title>Chapter one</title></head><body><h1>Alpha</h1><p>FIRSTTOKEN</p>"
                    + "<h2>Delta</h2><h1 style=\"break-before: page\">Bravo</h1></body></html>");
                File.WriteAllText(second, "<html><head><title>Chapter two</title></head><body><h1>Charlie</h1></body></html>");

                // Act
                var result = ProgramRun.Run("pdf", "--language", ENGLISH, "--browser", browser, "--header-left", "[section]",
                    "--footer-right", "[page]/[topage]", "--dump-outline", outline, "cover", cover, "toc", first, second, output);

                // Assert: pages cover, table of contents, Alpha with Delta, Bravo, Charlie
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.PhasePrintingTableOfContents), ENGLISH));

                using (var document = PdfDocument.Open(output))
                {
                    var words = document.GetPages().Select(pdfPage => pdfPage.GetWords().Select(word => word.Text).ToList()).ToList();
                    Assert.HasCount(5, words);
                    CollectionAssert.AreEqual(new[] { "COVERTOKEN" }, words[0]);

                    // Table of contents: header, title and entry of the table of contents, entries of the chapters
                    Assert.AreEqual(3, words[1].Count(word => word == "Contents"), string.Join(" ", words[1]));
                    CollectionAssert.IsSubsetOf(new[] { "Alpha", "Delta", "Bravo", "Charlie", "2", "3", "4", "5", "2/5" }, words[1]);

                    // Chapters: section in the header and heading in the content
                    Assert.AreEqual(2, words[2].Count(word => word == "Alpha"), string.Join(" ", words[2]));
                    Assert.AreEqual(2, words[3].Count(word => word == "Bravo"), string.Join(" ", words[3]));
                    Assert.AreEqual(2, words[4].Count(word => word == "Charlie"), string.Join(" ", words[4]));
                    CollectionAssert.Contains(words[2], "3/5");
                    CollectionAssert.Contains(words[4], "5/5");

                    Assert.IsTrue(document.TryGetBookmarks(out var bookmarks));
                    CollectionAssert.AreEqual(new[] { "Table of Contents", "Alpha", "Bravo", "Charlie" },
                        bookmarks.Roots.Select(bookmark => bookmark.Title).ToList());
                    CollectionAssert.AreEqual(new[] { "Delta" }, bookmarks.Roots[1].Children.Select(bookmark => bookmark.Title).ToList());
                }

                // Outline file: UTF-8 without byte order mark, the objects on the first level, the headings with their pages
                var bytes    = File.ReadAllBytes(outline);
                var xml      = XDocument.Parse(Encoding.UTF8.GetString(bytes));
                var itemName = XNamespace.Get(OUTLINENAMESPACE) + "item";
                var items    = xml.Root!.Elements(itemName).ToList();
                Assert.AreEqual((byte)'<', bytes[0]);
                CollectionAssert.AreEqual(new[] { "Cover", "Table of Contents", "Chapter one", "Chapter two" },
                    items.Select(objectItem => (string)objectItem.Attribute("title")!).ToList());
                CollectionAssert.AreEqual(new[] { "Table of Contents 2", "Alpha 3", "Delta 3", "Bravo 4", "Charlie 5" },
                    items.SelectMany(objectItem => objectItem.Descendants(itemName))
                         .Select(heading => (string)heading.Attribute("title")! + " " + (string)heading.Attribute("page")!)
                         .ToList());
            }
        }

        /// <summary>
        /// The standard input is converted to the standard output, which receives only the PDF
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_StandardInputToStandardOutput_WritesOnlyPdf()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();
            var input   = new UTF8Encoding(false).GetBytes(PAGEHTML);

            // Act
            var result = ProgramRun.Run(input, CancellationToken.None, "pdf", "--browser", browser, "-", "-");

            // Assert
            Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
            Assert.IsTrue(result.OutputIsPdf);
            Assert.AreEqual(string.Empty, result.OutputText);
        }

        /// <summary>
        /// A missing input file is a failed conversion, with the messages in Italian
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_MissingFileItalian_ReturnsConversionFailed()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var output = folder.GetFilePath("page.pdf");

                // Act
                var result = ProgramRun.Run("pdf", "--language", ITALIAN, "--browser", browser, folder.GetFilePath("missing.html"), output);

                // Assert
                Assert.AreEqual(ExitCode.ConversionFailed, result.ExitCode);
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.PhaseLoadingPages), ITALIAN));
                Assert.IsFalse(File.Exists(output));
            }
        }

        /// <summary>
        /// A cancelled command (Ctrl+C) gives the exit code of the cancellation and writes no file
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_Cancelled_ReturnsCancelled()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            using (var cancellation = new CancellationTokenSource())
            {
                var input  = folder.GetFilePath("page.html");
                var output = folder.GetFilePath("page.pdf");
                File.WriteAllText(input, PAGEHTML);
                cancellation.Cancel();

                // Act
                var result = ProgramRun.Run(new byte[0], cancellation.Token, "pdf", "--browser", browser, input, output);

                // Assert
                Assert.AreEqual(ExitCode.Cancelled, result.ExitCode);
                Assert.IsFalse(File.Exists(output));
            }
        }

        /// <summary>
        /// With --log-path the messages of the conversion are also in the log file
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_LogPath_WritesMessagesToLogFile()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var input   = folder.GetFilePath("page.html");
                var logPath = folder.GetFilePath("logs");
                File.WriteAllText(input, PAGEHTML);

                // Act
                var result = ProgramRun.Run("pdf", "--language", ENGLISH, "--log-path", logPath, "--browser", browser, input,
                    folder.GetFilePath("page.pdf"));

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                var logText = string.Concat(Directory.GetFiles(logPath).Select(File.ReadAllText));
                StringAssert.Contains(logText, GetMessage(nameof(CliMessages.ConversionDone), ENGLISH));
            }
        }

        #endregion

        #region Network

        /// <summary>
        /// The POST fields of a local input are an error of the command line, reported before the browser is started
        /// </summary>
        [TestMethod]
        public void RunAsync_PostWithLocalInput_ReturnsInvalidCommandLine()
        {
            // Act
            var result = ProgramRun.Run("pdf", "--language", ENGLISH, "--browser", "missing-browser.exe", "page.html", "--post", "field",
                "value", "page.pdf");

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
            StringAssert.Contains(result.Error, "page.html");
        }

        /// <summary>
        /// The command of the exit criterion of phase 6: the cookie file is read before the conversion and written after it with
        /// the cookies of the server, the page receives the POST with the custom header and the credentials, and its
        /// resources do not receive the header without propagation
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_CookieJarHeaderCredentialsAndPost_SendsRequestAndWritesCookies()
        {
            // Arrange
            var browser  = ProgramRun.GetTestBrowser();
            var server   = TestServer.GetInstance();
            var query    = "?cli-network-" + Guid.NewGuid().ToString("N");
            var pagePath = TestServer.AUTHROUTE + "u/p/" + TestServer.SETCOOKIEROUTE + "server/xyz/" + NETWORKPAGE;
            var pageUrl  = server.GetUrl(pagePath + query);

            using (var folder = new TemporaryFolder())
            {
                var jar    = folder.GetFilePath("jar.txt");
                var output = folder.GetFilePath("out.pdf");
                CookieFile.Write(jar, new[] { new Cookie("initial", "abc", "/", "localhost") });

                // Act
                var result = ProgramRun.Run("pdf", "--language", ENGLISH, "--browser", browser, "--cookie-jar", jar, "--custom-header",
                    "X-Token", "abc", "--username", "u", "--password", "p", "--post", "campo", "valore", pageUrl, output);

                // Assert: the first POST is answered with the challenge, the second has the credentials
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                StringAssert.Contains(GetPdfText(output), NETWORKPAGETOKEN);

                var pageRequests = server.GetRequests(pagePath + query);
                Assert.IsNotEmpty(pageRequests);
                foreach (var request in pageRequests)
                {
                    Assert.AreEqual("POST", request.Method);
                    Assert.AreEqual("abc", request.GetHeader("X-Token"));
                    Assert.AreEqual("campo=valore", Encoding.UTF8.GetString(request.Body));
                    StringAssert.Contains(request.GetHeader("Cookie") ?? string.Empty, "initial=abc");
                }
                Assert.IsTrue(pageRequests.Any(request => request.GetHeader("Authorization") != null));

                var resources = server.GetRequestsFrom(pageUrl);
                Assert.IsNotEmpty(resources);
                Assert.IsTrue(resources.All(request => request.GetHeader("X-Token") == null), string.Join(Environment.NewLine, resources));

                var cookies = CookieFile.Read(jar);
                CollectionAssert.AreEquivalent(new[] { "initial", "server" }, cookies.Select(cookie => cookie.Name).ToList());
                Assert.IsTrue(cookies.Single(cookie => cookie.Name == "server").HttpOnly);
            }
        }

        /// <summary>
        /// The page and its resources go through the proxy of --proxy when --bypass-proxy-for contains &lt;-loopback&gt;,
        /// written before --proxy
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_Proxy_SendsRequestsThroughProxy()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();
            var server  = TestServer.GetInstance();
            var pageUrl = server.GetUrl(NETWORKPAGE + "?cli-proxy-" + Guid.NewGuid().ToString("N"));

            using (var proxy = new TestProxy())
            using (var folder = new TemporaryFolder())
            {
                // Act
                var result = ProgramRun.Run("pdf", "--language", ENGLISH, "--browser", browser, "--bypass-proxy-for", "<-loopback>",
                    "-p", proxy.GetServer("http").GetComponents(UriComponents.HostAndPort, UriFormat.UriEscaped), pageUrl,
                    folder.GetFilePath("out.pdf"));

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                var requests = proxy.Requests;
                Assert.IsTrue(requests.Any(request => request.Kind == TestProxy.HTTPKIND && request.Target == pageUrl),
                    string.Join(Environment.NewLine, requests));
            }
        }

        /// <summary>
        /// A local page reads the images of its folder without options; an image outside the folder is blocked with a warning
        /// and loaded with --allow or --enable-local-file-access
        /// </summary>
        /// <param name="options">Options of the local files</param>
        /// <param name="blocked">True if the image outside the folder is expected to be blocked</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(new string[0],                              true)]
        [DataRow(new[] { "--allow", ALLOWEDFOLDER },         false)]
        [DataRow(new[] { "--enable-local-file-access" },     false)]
        public void RunAsync_LocalFileOutsideFolder_BlockedUnlessAllowed(string[] options, bool blocked)
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var pageFolder = Path.Combine(folder.Path, "page");
                var outside    = Path.Combine(folder.Path, ALLOWEDFOLDER, "outside.svg");
                var inside     = Path.Combine(pageFolder, "inside.svg");
                var input      = Path.Combine(pageFolder, "page.html");
                Directory.CreateDirectory(pageFolder);
                Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
                File.WriteAllText(inside, SVGIMAGE);
                File.WriteAllText(outside, SVGIMAGE);
                File.WriteAllText(input, "<html><body><img src=\"inside.svg\"><img src=\"../" + ALLOWEDFOLDER + "/outside.svg\"><p>"
                    + PAGETOKEN + "</p></body></html>");
                var allowed = options.Select(option => option == ALLOWEDFOLDER ? Path.Combine(folder.Path, ALLOWEDFOLDER) : option);
                var args    = new[] { "pdf", "--language", ENGLISH, "--browser", browser, input }.Concat(allowed)
                    .Concat(new[] { folder.GetFilePath("page.pdf") }).ToArray();

                // Act
                var result = ProgramRun.Run(args);

                // Assert: Chromium writes the drive letter in upper case, so the paths are compared ignoring case
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                var error = result.Error.ToUpperInvariant();
                Assert.AreEqual(blocked, error.Contains(outside.ToUpperInvariant()), result.Error);
                Assert.IsFalse(error.Contains(inside.ToUpperInvariant()), result.Error);
            }
        }

        #endregion

        #region Image

        /// <summary>
        /// An option of the pdf command only is rejected by the image command with the message that names the command
        /// </summary>
        [TestMethod]
        public void RunAsync_ImagePdfOption_ReturnsInvalidCommandLine()
        {
            // Arrange
            var expected = string.Format(CultureInfo.InvariantCulture, GetMessage(nameof(CliMessages.OptionNotForCommand), ENGLISH),
                "--page-size", "image");

            // Act
            var result = ProgramRun.Run("image", "--language", ENGLISH, "--page-size", "A4", "page.html", "page.png");

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
            StringAssert.Contains(result.Error, expected);
        }

        /// <summary>
        /// A format that cannot be deduced from the output, or transparency with JPEG, is an error of the command line reported
        /// before the browser
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "image", "page.html", "page.bmp" })]
        [DataRow(new[] { "image", "--transparent", "page.html", "page.jpg" })]
        [DataRow(new[] { "image", "--width", "0", "page.html", "page.png" })]
        [DataRow(new[] { "image", "page.html" })]
        public void RunAsync_InvalidImageOptions_ReturnsInvalidCommandLine(string[] args)
        {
            // Act
            var result = ProgramRun.Run(args.Concat(new[] { "--browser", "missing-browser.exe" }).ToArray());

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode, result.Error);
        }

        /// <summary>
        /// The command of the exit criterion: a URL of the test server converted to a PNG file 1280 pixels wide, with the phase
        /// of the capture among the messages
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_ImageUrlToFile_WritesPngOfWidth()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();
            var url     = TestServer.GetInstance().GetUrl(NETWORKPAGE);

            using (var folder = new TemporaryFolder())
            {
                var output = folder.GetFilePath("page.png");

                // Act
                var result = ProgramRun.Run("image", "--language", ENGLISH, "--browser", browser, "--width", "1280", "--format", "png",
                    url, output);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                Assert.AreEqual((1280, 768), ProgramRun.ReadPngSize(File.ReadAllBytes(output)));
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.PhaseLoadingPages), ENGLISH));
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.PhaseCapturingImage), ENGLISH));
                StringAssert.Contains(result.Error, GetMessage(nameof(CliMessages.ConversionDone), ENGLISH));
                Assert.IsEmpty(result.Output);
            }
        }

        /// <summary>
        /// The same conversion towards the standard output, which receives only the PNG image, also without --format
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_ImageUrlToStandardOutput_WritesOnlyPng()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();
            var url     = TestServer.GetInstance().GetUrl(NETWORKPAGE);

            // Act
            var result = ProgramRun.Run("image", "--browser", browser, "--width", "1280", url, "-");

            // Assert
            Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
            Assert.AreEqual((1280, 768), ProgramRun.ReadPngSize(result.Output));
            Assert.AreEqual(string.Empty, result.OutputText);
        }

        /// <summary>
        /// A local file is converted to a JPEG image, the format of the extension, with the options written after the input;
        /// the standard input is converted as well
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_ImageFileAndStandardInput_WritesImages()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();
            var input   = new UTF8Encoding(false).GetBytes(PAGEHTML);

            using (var folder = new TemporaryFolder())
            {
                var page   = folder.GetFilePath("page.html");
                var output = folder.GetFilePath("page.jpg");
                File.WriteAllText(page, PAGEHTML);

                // Act
                var fileResult  = ProgramRun.Run("image", "--browser", browser, page, output, "--height", "300", "--quality", "50");
                var inputResult = ProgramRun.Run(input, CancellationToken.None, "image", "--browser", browser, "--width", "640",
                    "--height", "200", "-", "-");

                // Assert
                Assert.AreEqual(ExitCode.Success, fileResult.ExitCode, fileResult.Error);
                Assert.IsTrue(ProgramRun.IsJpeg(File.ReadAllBytes(output)));
                Assert.AreEqual(ExitCode.Success, inputResult.ExitCode, inputResult.Error);
                Assert.AreEqual((640, 200), ProgramRun.ReadPngSize(inputResult.Output));
            }
        }

        /// <summary>
        /// --quality with a PNG image gives a warning and the conversion completes
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_ImageQualityWithPng_WarnsAndConverts()
        {
            // Arrange
            var browser  = ProgramRun.GetTestBrowser();
            var input    = new UTF8Encoding(false).GetBytes(PAGEHTML);
            var expected = string.Format(CultureInfo.InvariantCulture, GetMessage(nameof(CliMessages.QualityIgnored), ENGLISH), "png");

            // Act
            var result = ProgramRun.Run(input, CancellationToken.None, "image", "--language", ENGLISH, "--browser", browser,
                "--quality", "50", "--height", "100", "-", "-");

            // Assert
            Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
            StringAssert.Contains(result.Error, expected);
            Assert.IsNotNull(ProgramRun.ReadPngSize(result.Output));
        }

        /// <summary>
        /// The cookie file of the image command is read before the conversion and written after it with the cookies of the
        /// server
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_ImageCookieJar_SendsAndWritesCookies()
        {
            // Arrange
            var browser  = ProgramRun.GetTestBrowser();
            var server   = TestServer.GetInstance();
            var query    = "?cli-image-" + Guid.NewGuid().ToString("N");
            var pagePath = TestServer.SETCOOKIEROUTE + "server/xyz/" + NETWORKPAGE;

            using (var folder = new TemporaryFolder())
            {
                var jar    = folder.GetFilePath("jar.txt");
                var output = folder.GetFilePath("page.webp");
                CookieFile.Write(jar, new[] { new Cookie("initial", "abc", "/", "localhost") });

                // Act
                var result = ProgramRun.Run("image", "--browser", browser, "--cookie-jar", jar, server.GetUrl(pagePath + query), output);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                Assert.IsTrue(File.Exists(output));
                var request = server.GetRequests(pagePath + query).First();
                StringAssert.Contains(request.GetHeader("Cookie") ?? string.Empty, "initial=abc");
                CollectionAssert.AreEquivalent(new[] { "initial", "server" }, CookieFile.Read(jar).Select(cookie => cookie.Name).ToList());
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Gets a message in a language
        /// </summary>
        /// <param name="key">Key of the message</param>
        /// <param name="language">Language of the message</param>
        /// <returns>Text of the message</returns>
        private static string GetMessage(string key, string language)
            => CliMessages.ResourceManager.GetString(key, new CultureInfo(language))!;

        /// <summary>
        /// Gets the text of the first page of a PDF file
        /// </summary>
        /// <param name="path">Path of the PDF file</param>
        /// <returns>Words of the page separated by spaces</returns>
        private static string GetPdfText(string path)
        {
            string result;

            using (var document = PdfDocument.Open(path))
            {
                result = string.Join(" ", document.GetPage(1).GetWords().Select(word => word.Text));
            }

            return result;
        }

        /// <summary>
        /// Gets the English progress message of a phase completed for all its objects, e.g. "Loading pages: 3 of 3"
        /// </summary>
        /// <param name="phaseKey">Key of the text of the phase</param>
        /// <param name="objectCount">Number of objects of the phase</param>
        /// <returns>Text of the message</returns>
        private static string GetProgressMessage(string phaseKey, int objectCount)
            => string.Format(CultureInfo.InvariantCulture, GetMessage(nameof(CliMessages.PhaseProgress), ENGLISH),
                GetMessage(phaseKey, ENGLISH), objectCount, objectCount);

        #endregion

        #endregion
    }
}
