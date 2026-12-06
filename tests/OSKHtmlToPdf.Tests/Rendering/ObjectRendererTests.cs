using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Tests.TestSupport;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Rendering
{
    /// <summary>
    /// Tests of the printing of a page: print options passed to the browser (unit) and produced PDFs read with PdfPig
    /// (integration): page size, orientation, margins, zoom, background, media type, number of pages and fonts
    /// </summary>
    [TestClass]
    public class ObjectRendererTests
    {
        #region Constants

        private const string PAGEFILE          = "page.html";
        private const string PAGESIZEFILE      = "page-size.html";
        private const string PAGESIZESTYLEFILE = "page-size-landscape.css";
        private const string TALLFILE          = "tall.html";
        private const string EMPTYFILE         = "empty.html";

        private const string ORIGINTOKEN   = "ORIGINTOKEN";
        private const string SCREENTOKEN   = "SCREENTOKEN";
        private const string PRINTTOKEN    = "PRINTTOKEN";
        private const string PAGESIZETOKEN = "PAGESIZETOKEN";

        /// <summary>
        /// Tolerance on the size of the pages, in points: Chromium rounds the page size passed in inches (V2)
        /// </summary>
        private const double PAGESIZETOLERANCE = 1;

        /// <summary>
        /// Tolerance on the size of the text, in points
        /// </summary>
        private const double TEXTTOLERANCE = 0.5;

        /// <summary>
        /// Tolerance on the effect of the margins, in points: Chromium truncates the margins to whole points and aligns the
        /// content to whole CSS pixels, with an error up to about 1.4 points
        /// </summary>
        private const double MARGINTOLERANCE = 1.5;

        /// <summary>
        /// Font size of the text of the test pages, in CSS pixels
        /// </summary>
        private const double FONTSIZEPIXELS = 20;

        /// <summary>
        /// Points in a CSS pixel (1/96 of an inch)
        /// </summary>
        private const double POINTSPERPIXEL = 0.75;

        /// <summary>
        /// Keys of the structure tree in the catalog and of the structure parent of a page or an annotation of a tagged PDF
        /// </summary>
        private const string STRUCTTREEROOT = "/StructTreeRoot";
        private const string STRUCTPARENT   = "/StructParent";

        #endregion

        #region Methods

        #region Print options

        /// <summary>
        /// The default document is printed on A4 with 10 mm margins, sizes in inches, no CSS page size, no header or footer, not
        /// tagged and without the outline of the browser
        /// </summary>
        [TestMethod]
        public void CreatePdfOptions_DefaultDocument_UsesA4InInches()
        {
            // Arrange
            var document = new PdfDocumentOptions();

            // Act
            var options = ObjectRenderer.CreatePdfOptions(document.GetPageWidth(), document.GetPageHeight(), document.Margins, new WebOptions());

            // Assert
            Assert.AreEqual("8.2677165354in", options.Width);
            Assert.AreEqual("11.6929133858in", options.Height);
            Assert.AreEqual("0.3937007874in", options.MarginOptions.Top);
            Assert.AreEqual("0.3937007874in", options.MarginOptions.Right);
            Assert.AreEqual("0.3937007874in", options.MarginOptions.Bottom);
            Assert.AreEqual("0.3937007874in", options.MarginOptions.Left);
            Assert.IsFalse(options.Landscape);
            Assert.IsFalse(options.PreferCSSPageSize);
            Assert.IsFalse(options.DisplayHeaderFooter);
            Assert.IsFalse(options.Tagged);
            Assert.IsFalse(options.Outline);
            Assert.AreEqual(0, options.Timeout);
        }

        /// <summary>
        /// The landscape orientation swaps width and height of the page
        /// </summary>
        [TestMethod]
        public void CreatePdfOptions_Landscape_SwapsDimensions()
        {
            // Arrange
            var document = new PdfDocumentOptions { PaperSize = PaperSize.Letter, Orientation = Orientation.Landscape };

            // Act
            var options = ObjectRenderer.CreatePdfOptions(document.GetPageWidth(), document.GetPageHeight(), document.Margins, new WebOptions());

            // Assert
            Assert.AreEqual("11in", options.Width);
            Assert.AreEqual("8.5in", options.Height);
            Assert.IsFalse(options.Landscape);
        }

        /// <summary>
        /// The custom page size and the margins of each side are converted to inches
        /// </summary>
        [TestMethod]
        public void CreatePdfOptions_CustomSizeAndMargins_ConvertsToInches()
        {
            // Arrange
            var document = new PdfDocumentOptions
            {
                PageWidth  = Length.Parse("2in"),
                PageHeight = Length.Parse("144pt"),
                Margins    = new Margins(Length.Parse("0.25in"), Length.Parse("9pt"), Length.Parse("0in"), Length.Parse("48px")),
            };

            // Act
            var options = ObjectRenderer.CreatePdfOptions(document.GetPageWidth(), document.GetPageHeight(), document.Margins, new WebOptions());

            // Assert
            Assert.AreEqual("2in", options.Width);
            Assert.AreEqual("2in", options.Height);
            Assert.AreEqual("0.25in", options.MarginOptions.Top);
            Assert.AreEqual("0.125in", options.MarginOptions.Right);
            Assert.AreEqual("0in", options.MarginOptions.Bottom);
            Assert.AreEqual("0.5in", options.MarginOptions.Left);
        }

        /// <summary>
        /// Background and zoom of the rendering options are passed to the browser
        /// </summary>
        [TestMethod]
        [DataRow(true, 1.0)]
        [DataRow(false, 0.5)]
        public void CreatePdfOptions_WebOptions_SetsBackgroundAndScale(bool background, double zoom)
        {
            // Arrange
            var web      = new WebOptions { Background = background, Zoom = zoom };
            var document = new PdfDocumentOptions();

            // Act
            var options = ObjectRenderer.CreatePdfOptions(document.GetPageWidth(), document.GetPageHeight(), document.Margins, web);

            // Assert
            Assert.AreEqual(background, options.PrintBackground);
            Assert.AreEqual((decimal)zoom, options.Scale);
        }

        /// <summary>
        /// The dimensions of the style sheet of the page size are points in plain decimal notation, whatever the culture
        /// </summary>
        /// <param name="length">Length</param>
        /// <param name="expected">Expected text</param>
        [TestMethod]
        [DataRow("210mm", "595.2756")]
        [DataRow("11in", "792")]
        [DataRow("0.001pt", "0.001")]
        [DataRow("100000mm", "283464.5669")]
        public void ToPointText_Length_ReturnsPointsInInvariantCulture(string length, string expected)
        {
            // Arrange
            var culture = CultureInfo.CurrentCulture;
            string text;

            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("it-IT");

                // Act
                text = ObjectRenderer.ToPointText(Length.Parse(length));
            }
            finally
            {
                CultureInfo.CurrentCulture = culture;
            }

            // Assert
            Assert.AreEqual(expected, text);
        }

        #endregion

        #region Page size and orientation

        /// <summary>
        /// A local file and a URL are printed on the standard page size, in both orientations
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("A4", Orientation.Portrait, false)]
        [DataRow("A4", Orientation.Portrait, true)]
        [DataRow("A4", Orientation.Landscape, false)]
        [DataRow("Letter", Orientation.Portrait, false)]
        [DataRow("Letter", Orientation.Portrait, true)]
        [DataRow("Letter", Orientation.Landscape, true)]
        public async Task PrintAsync_PaperSize_SetsPageSize(string paperSizeName, Orientation orientation, bool fromUrl)
        {
            // Arrange
            var paperSize = PaperSize.FromName(paperSizeName);
            var document  = TestPdf.CreateDocument(TestPdf.GetPageSource(PAGEFILE, fromUrl));
            var landscape = orientation == Orientation.Landscape;
            document.PaperSize   = paperSize;
            document.Orientation = orientation;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            AssertPageSize(pdf, landscape ? paperSize.Height : paperSize.Width, landscape ? paperSize.Width : paperSize.Height);
        }

        /// <summary>
        /// A local file and a URL are printed on a custom page size
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task PrintAsync_CustomSize_SetsPageSize(bool fromUrl)
        {
            // Arrange
            var document = TestPdf.CreateDocument(TestPdf.GetPageSource(PAGEFILE, fromUrl));
            document.PageWidth  = Length.Parse("100mm");
            document.PageHeight = Length.Parse("150mm");

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            AssertPageSize(pdf, document.PageWidth, document.PageHeight);
        }

        /// <summary>
        /// The page size and the orientation of the options prevail over @page { size } of the page: without the style sheet of
        /// the page size Chromium would take the orientation of the page, and "A3 landscape" would print A4 landscape
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_CssPageSize_UsesSizeAndOrientationOfOptions()
        {
            // Arrange
            var document = TestPdf.CreateDocument(TestPdf.GetPageSource(PAGESIZEFILE, false));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            AssertPageSize(pdf, PaperSize.A4.Width, PaperSize.A4.Height);
            StringAssert.Contains(TestPdf.GetText(pdf), PAGESIZETOKEN);
        }

        /// <summary>
        /// The orientation of the options prevails over the orientation of every page given by the style sheets of the page,
        /// also with more specific rules (first, left and right pages, named pages) and important declarations (V6)
        /// </summary>
        /// <param name="pageStyle">Style rules of the page</param>
        /// <param name="orientation">Orientation of the options</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("@page { size: A3 landscape; }", Orientation.Portrait)]
        [DataRow("@page { size: 400mm 300mm; }", Orientation.Portrait)]
        [DataRow("@page { size: landscape !important; }", Orientation.Portrait)]
        [DataRow("@page { size: portrait; } @page :first { size: landscape !important; }", Orientation.Portrait)]
        [DataRow("@page :left { size: landscape !important; } @page :right { size: landscape !important; }", Orientation.Portrait)]
        [DataRow("@page wide { size: landscape !important; } body { page: wide; }", Orientation.Portrait)]
        [DataRow("@page wide:first { size: landscape !important; } @page wide { size: landscape; } body { page: wide; }", Orientation.Portrait)]
        [DataRow("@page { size: A4 portrait !important; } @page :first { size: portrait !important; }", Orientation.Landscape)]
        [DataRow("@layer page { @page { size: landscape !important; } }", Orientation.Portrait)]
        public async Task PrintAsync_PageOrientationStyles_UseOrientationOfOptions(string pageStyle, Orientation orientation)
        {
            // Arrange
            var document = TestPdf.CreateDocument(HtmlSource.FromHtml(CreateTwoPageHtml(pageStyle, string.Empty)));
            document.Orientation = orientation;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            AssertTwoPageOrientation(pdf, orientation == Orientation.Landscape);
        }

        /// <summary>
        /// The rule of the page size prevails also with the JavaScript of the page disabled and with a Content Security Policy
        /// that blocks the style elements not written in the page: the rule is added at the end of the style sheet of the page,
        /// with a debug message
        /// </summary>
        /// <param name="pageStyle">Style rules of the page</param>
        /// <param name="enableJavaScript">JavaScript of the page enabled</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("@page { size: landscape !important; }", true)]
        [DataRow("@page { size: landscape !important; }", false)]
        [DataRow("@page { size: A3 landscape; } @page :first { size: landscape; }", true)]
        public async Task PrintAsync_ContentSecurityPolicy_UsesOrientationOfOptions(string pageStyle, bool enableJavaScript)
        {
            // Arrange
            var html     = CreateTwoPageHtml(pageStyle, CreateContentSecurityPolicy(string.Empty)).Replace("<style>", "<style nonce=\"page\">");
            var document = TestPdf.CreateDocument(HtmlSource.FromHtml(html));
            document.Objects[0].Web.EnableJavaScript = enableJavaScript;

            // Act
            var (pdf, messages) = await ConvertWithMessagesAsync(document, MessageLevel.Debug);

            // Assert
            AssertTwoPageOrientation(pdf, false);
            Assert.IsTrue(messages.Any(message => message.Contains("@page")), string.Join(Environment.NewLine, messages));
        }

        /// <summary>
        /// Limits of the rule of the page size with a Content Security Policy that blocks the style elements not written in the
        /// page (V6): an important rule still sets the orientation of the first page if it is more specific and in the same
        /// style sheet, of all the pages if it is in a style sheet of another origin, which cannot be changed
        /// </summary>
        /// <param name="otherOrigin">True for the style sheet of another origin, false for the more specific rule</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task PrintAsync_ContentSecurityPolicyAndUnreachableRule_UsesOrientationOfPage(bool otherOrigin)
        {
            // Arrange: the page is in memory with a local base folder, the style sheet of another origin on the test server
            var styleSheetUrl = TestPdf.GetPageUrl(PAGESIZESTYLEFILE);
            var head          = CreateContentSecurityPolicy(TestServer.GetInstance().BaseUrl)
                + (otherOrigin ? "<link rel=\"stylesheet\" href=\"" + styleSheetUrl + "\">" : string.Empty);
            var pageStyle     = otherOrigin ? string.Empty : "@page :first { size: landscape !important; }";
            var html          = CreateTwoPageHtml(pageStyle, head).Replace("<style>", "<style nonce=\"page\">");
            var baseFolder    = Path.GetDirectoryName(TestPdf.GetPagePath(PAGEFILE));
            var document      = TestPdf.CreateDocument(HtmlSource.FromHtml(html, baseFolder));

            // Act
            var (pdf, messages) = await ConvertWithMessagesAsync(document, MessageLevel.Debug);

            // Assert
            if (otherOrigin)
            {
                AssertTwoPageOrientation(pdf, true);
            }
            else
            {
                using (var reader = TestPdf.Open(pdf))
                {
                    Assert.IsGreaterThan(reader.GetPage(1).Height, reader.GetPage(1).Width);
                    Assert.IsLessThan(reader.GetPage(2).Height, reader.GetPage(2).Width);
                }
            }

            Assert.IsTrue(messages.Any(message => message.Contains("@page")), string.Join(Environment.NewLine, messages));
        }

        /// <summary>
        /// If the rule of the page size cannot be added the page is printed with a warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_PageSizeStyleFails_PrintsWithWarning()
        {
            // Arrange: a script of the page that removes the constructor of the style sheets makes the function fail
            var html     = CreateTwoPageHtml(string.Empty, "<script>window.CSSStyleSheet = undefined;</script>");
            var document = TestPdf.CreateDocument(HtmlSource.FromHtml(html));

            // Act
            var (pdf, warnings) = await ConvertWithMessagesAsync(document, MessageLevel.Warning);

            // Assert
            Assert.HasCount(1, warnings);
            Assert.Contains("CSSStyleSheet", warnings.Single());
            StringAssert.Contains(TestPdf.GetText(pdf), PAGESIZETOKEN);
        }

        /// <summary>
        /// A page taller than the printable area is printed on more pages
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_TallPage_PrintsTwoPages()
        {
            // Arrange
            var document = TestPdf.CreateDocument(TestPdf.GetPageSource(TALLFILE, false));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var reader = TestPdf.Open(pdf))
            {
                Assert.AreEqual(2, reader.NumberOfPages);
                StringAssert.Contains(reader.GetPage(1).Text, "FIRSTPAGETOKEN");
                StringAssert.Contains(reader.GetPage(2).Text, "LASTPAGETOKEN");
            }
        }

        #endregion

        #region Margins and zoom

        /// <summary>
        /// The margins move the content of the page by their difference, from a local file and from a URL
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task PrintAsync_Margins_MoveContent(bool fromUrl)
        {
            // Arrange
            var narrow = TestPdf.CreateDocument(TestPdf.GetPageSource(PAGEFILE, fromUrl));
            var wide   = TestPdf.CreateDocument(TestPdf.GetPageSource(PAGEFILE, fromUrl));
            wide.Margins = new Margins(Length.Parse("30mm"), Length.Parse("10mm"), Length.Parse("10mm"), Length.Parse("25mm"));

            // Act
            var narrowWord = await GetOriginWordAsync(narrow);
            var wideWord   = await GetOriginWordAsync(wide);

            // Assert: 15 mm more on the left, 20 mm more on the top (the y axis of the PDF goes up)
            Assert.AreEqual(15 * TestPdf.POINTSPERMILLIMETER, wideWord.Left - narrowWord.Left, MARGINTOLERANCE);
            Assert.AreEqual(20 * TestPdf.POINTSPERMILLIMETER, narrowWord.Top - wideWord.Top, MARGINTOLERANCE);
        }

        /// <summary>
        /// The zoom scales the text: a CSS pixel is 0.75 points multiplied by the zoom
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(1.0)]
        [DataRow(0.5)]
        [DataRow(2.0)]
        public async Task PrintAsync_Zoom_ScalesText(double zoom)
        {
            // Arrange
            var document = TestPdf.CreateDocument(TestPdf.GetPageSource(PAGEFILE, false));
            document.Objects[0].Web.Zoom = zoom;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var reader = TestPdf.Open(pdf))
            {
                var word = TestPdf.FindWord(reader.GetPage(1), ORIGINTOKEN);
                Assert.AreEqual(FONTSIZEPIXELS * POINTSPERPIXEL * zoom, word.Letters[0].PointSize, TEXTTOLERANCE);
            }
        }

        #endregion

        #region Background and media type

        /// <summary>
        /// The background of the page is printed only when requested
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task PrintAsync_Background_PrintsFilledPathsOnlyWhenRequested(bool background)
        {
            // Arrange
            var document = TestPdf.CreateDocument(TestPdf.GetPageSource(PAGEFILE, false));
            document.Objects[0].Web.Background = background;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var reader = TestPdf.Open(pdf))
            {
                var hasFilledPaths = reader.GetPage(1).Paths.Any(path => path.IsFilled);
                Assert.AreEqual(background, hasFilledPaths);
            }
        }

        /// <summary>
        /// The emulated media type decides which style rules apply when printing
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(MediaType.Screen, SCREENTOKEN, PRINTTOKEN)]
        [DataRow(MediaType.Print, PRINTTOKEN, SCREENTOKEN)]
        public async Task PrintAsync_MediaType_AppliesMatchingStyles(MediaType mediaType, string printedToken, string hiddenToken)
        {
            // Arrange
            var document = TestPdf.CreateDocument(TestPdf.GetPageSource(PAGEFILE, false));
            document.Objects[0].Web.MediaType = mediaType;

            // Act
            var text = TestPdf.GetText(await TestPdf.ConvertAsync(document));

            // Assert
            StringAssert.Contains(text, printedToken);
            Assert.DoesNotContain(hiddenToken, text);
        }

        #endregion

        #region Fonts

        /// <summary>
        /// The PDF of a page with text contains fonts
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ContainsFonts_PageWithText_ReturnsTrue()
        {
            // Arrange
            var pdf = await TestPdf.ConvertAsync(TestPdf.CreateDocument(TestPdf.GetPageSource(PAGEFILE, false)));

            // Act
            var containsFonts = ObjectRenderer.ContainsFonts(pdf);

            // Assert
            Assert.IsTrue(containsFonts);
        }

        /// <summary>
        /// The PDF of a page without text contains no fonts, as the PDF of a page with text on a system without fonts
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ContainsFonts_PageWithoutText_ReturnsFalse()
        {
            // Arrange
            var pdf = await TestPdf.ConvertAsync(TestPdf.CreateDocument(TestPdf.GetPageSource(EMPTYFILE, false)));

            // Act
            var containsFonts = ObjectRenderer.ContainsFonts(pdf);

            // Assert
            Assert.IsFalse(containsFonts);
        }

        /// <summary>
        /// Visible text is recognized from the text nodes and not from the layout, so the check works also on a system without
        /// fonts; blank text, text of scripts and styles and hidden text do not count
        /// </summary>
        /// <param name="body">Content of the body of the page</param>
        /// <param name="expected">Expected result</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("<p>VISIBLE</p>", true)]
        [DataRow("<div><span>  </span><b>VISIBLE</b></div>", true)]
        [DataRow("<div style=\"width: 10px; height: 10px\"></div>", false)]
        [DataRow("<p>  </p>", false)]
        [DataRow("<script>var text = 'HIDDEN';</script><style>p { color: red; }</style>", false)]
        [DataRow("<p style=\"display: none\">HIDDEN</p>", false)]
        [DataRow("<p style=\"visibility: hidden\">HIDDEN</p>", false)]
        public async Task HasVisibleTextAsync_Body_ReturnsExpected(string body, bool expected)
        {
            // Arrange
            var context = await TestBrowser.GetHost().CreateContextAsync();
            bool hasVisibleText;

            try
            {
                var page = await context.NewPageAsync();
                await page.SetContentAsync("<!DOCTYPE html><html><head><title>Text</title></head><body>" + body + "</body></html>");

                // Act
                hasVisibleText = await ObjectRenderer.HasVisibleTextAsync(page, "test", (level, message) => { }, CancellationToken.None);
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.AreEqual(expected, hasVisibleText);
        }

        #endregion

        #region Tagging

        /// <summary>
        /// The printed PDF is not tagged: no structure tree and no structure parents of the annotations, also with the markers
        /// of the headings; with the same page printed tagged the check finds both (V2)
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_PageWithMarkers_IsNotTagged()
        {
            // Arrange
            var document   = new PdfDocumentOptions();
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromFile(TestPdf.GetPagePath("Outline", "headings.html")));
            var context    = await TestBrowser.GetHost().CreateContextAsync();
            string printed;
            string tagged;

            try
            {
                var page = (await PageLoader.LoadAsync(context, document, pageObject, null, (level, message) => { }, CancellationToken.None))!;
                await ElementLocator.InsertMarkersAsync(page, 0, new[] { "target" }, true, "test", (level, message) => { },
                    CancellationToken.None);

                // Act
                var pdf     = await ObjectRenderer.PrintAsync(page, document, pageObject, document.Margins, (level, message) => { },
                    CancellationToken.None);
                var options = ObjectRenderer.CreatePdfOptions(document.GetPageWidth(), document.GetPageHeight(), document.Margins,
                    pageObject.Web);
                options.Tagged = true;
                printed = Encoding.ASCII.GetString(pdf);
                tagged  = Encoding.ASCII.GetString(await page.PdfDataAsync(options));
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            StringAssert.Contains(tagged, STRUCTTREEROOT);
            StringAssert.Contains(tagged, STRUCTPARENT);
            Assert.DoesNotContain(STRUCTTREEROOT, printed);
            Assert.DoesNotContain(STRUCTPARENT, printed);
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Creates a test page printed on two pages, with the token of the page size on the first
        /// </summary>
        /// <param name="pageStyle">Style rules added to the page</param>
        /// <param name="head">Elements added to the head before the style</param>
        /// <returns>HTML of the page</returns>
        private static string CreateTwoPageHtml(string pageStyle, string head)
            => "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Page size</title>" + head
                + "<style>html, body { margin: 0; padding: 0; } body { font: 20px/1 sans-serif; } div { height: 1500px; } "
                + pageStyle + "</style></head><body><div>" + PAGESIZETOKEN + "</div><p>LASTPAGETOKEN</p></body></html>";

        /// <summary>
        /// Creates the element of a Content Security Policy that allows only the style elements with the nonce "page" and the
        /// style sheets of the given origin
        /// </summary>
        /// <param name="styleOrigin">Allowed origin of the style sheets; empty for none</param>
        /// <returns>Meta element of the policy</returns>
        private static string CreateContentSecurityPolicy(string styleOrigin)
            => "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'nonce-page' " + styleOrigin + "\">";

        /// <summary>
        /// Converts the document collecting the messages of a level
        /// </summary>
        /// <param name="document">Document</param>
        /// <param name="level">Level of the messages to collect</param>
        /// <returns>Content of the PDF and messages of the level</returns>
        private static async Task<(byte[] Pdf, string[] Messages)> ConvertWithMessagesAsync(PdfDocumentOptions document,
            MessageLevel level)
        {
            var converter = new PdfConverter(TestBrowser.GetHost());
            var messages  = new ConcurrentQueue<string>();

            converter.Message += (sender, e) =>
            {
                if (e.Level == level)
                {
                    messages.Enqueue(e.Message);
                }
            };

            var pdf = await converter.ConvertAsync(document);

            return (pdf, messages.ToArray());
        }

        /// <summary>
        /// Checks that the PDF of the page of <see cref="CreateTwoPageHtml"/> is printed on A4 in the given orientation, on
        /// every page: two pages in portrait, three in landscape, where the printable area is shorter
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <param name="landscape">True for the landscape orientation</param>
        private static void AssertTwoPageOrientation(byte[] pdf, bool landscape)
        {
            var pageCount = landscape ? 3 : 2;
            var width     = landscape ? PaperSize.A4.Height : PaperSize.A4.Width;
            var height    = landscape ? PaperSize.A4.Width : PaperSize.A4.Height;

            Assert.IsNotNull(width);
            Assert.IsNotNull(height);

            using (var reader = TestPdf.Open(pdf))
            {
                Assert.AreEqual(pageCount, reader.NumberOfPages);

                for (var pageNumber = 1; pageNumber <= pageCount; pageNumber++)
                {
                    var page = reader.GetPage(pageNumber);

                    Assert.AreEqual(width.ToPoints(), page.Width, PAGESIZETOLERANCE, $"Width of page {pageNumber}: {page.Width}");
                    Assert.AreEqual(height.ToPoints(), page.Height, PAGESIZETOLERANCE, $"Height of page {pageNumber}: {page.Height}");
                }
            }
        }

        /// <summary>
        /// Checks that the PDF has a single page of the given size
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <param name="width">Expected width</param>
        /// <param name="height">Expected height</param>
        private static void AssertPageSize(byte[] pdf, Length? width, Length? height)
        {
            Assert.IsNotNull(width);
            Assert.IsNotNull(height);

            using (var reader = TestPdf.Open(pdf))
            {
                var page = reader.GetPage(1);

                Assert.AreEqual(1, reader.NumberOfPages);
                Assert.AreEqual(width.ToPoints(), page.Width, PAGESIZETOLERANCE, $"Width {page.Width}");
                Assert.AreEqual(height.ToPoints(), page.Height, PAGESIZETOLERANCE, $"Height {page.Height}");
            }
        }

        /// <summary>
        /// Converts the document and returns the bounding box of the first token of the test page
        /// </summary>
        /// <param name="document">Document of the test page</param>
        /// <returns>Bounding box of the token</returns>
        private static async Task<UglyToad.PdfPig.Core.PdfRectangle> GetOriginWordAsync(PdfDocumentOptions document)
        {
            UglyToad.PdfPig.Core.PdfRectangle result;
            var pdf = await TestPdf.ConvertAsync(document);

            using (var reader = TestPdf.Open(pdf))
            {
                result = TestPdf.FindWord(reader.GetPage(1), ORIGINTOKEN).BoundingBox;
            }

            return result;
        }

        #endregion

        #endregion
    }
}
