using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading.Tasks;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Annotations;
using UglyToad.PdfPig.Content;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of the headers and footers in the conversion: phases of loading and printing, margins of the objects grown for
    /// headers and footers, covers without headers, pages without space for the content, @page rules of the page (V5),
    /// numbering with page offset and copies in text and HTML headers, position of the strips (V4), alignment and font of the
    /// text headers (V9), load errors of the HTML headers, links of the HTML headers (V8)
    /// </summary>
    public partial class PdfConverterTests
    {
        #region Constants

        /// <summary>
        /// Folder of the test pages of the headers and footers
        /// </summary>
        private const string HEADERFOOTERFOLDER = "HeaderFooter";

        /// <summary>
        /// HTML footer with page, number of pages and title
        /// </summary>
        private const string FOOTERFILE = "footer.html";

        /// <summary>
        /// Beginning of the word of the numbers of the HTML footer, e.g. FOOTER2OF4
        /// </summary>
        private const string HTMLFOOTERTOKEN = "FOOTER";

        /// <summary>
        /// HTML header with links to the test pages of the links between objects, to a URL and to an element of its own
        /// </summary>
        private const string LINKSHEADERFILE = "links.html";

        /// <summary>
        /// URL of the external link of the header with links, as written in its document
        /// </summary>
        private const string HEADEREXTERNALURL = "https://example.com/header?x=1&y=%C3%A8";

        /// <summary>
        /// Font size of the text headers of the tests, in points
        /// </summary>
        private const double HEADERFONTSIZE = 12;

        /// <summary>
        /// Maximum ratio between the line height of the text headers and their font size: the normal line height of Arial and
        /// Liberation Sans is about 1.15
        /// </summary>
        private const double MAXIMUMLINERATIO = 1.3;

        /// <summary>
        /// Tolerance on the position of the content, in points: Chromium truncates the margins to whole points and aligns the
        /// content to whole CSS pixels
        /// </summary>
        private const double CONTENTTOLERANCE = 1.5;

        /// <summary>
        /// Tolerance on the position of strips and texts, in points (V4)
        /// </summary>
        private const double POSITIONTOLERANCE = 1;

        /// <summary>
        /// Tolerance on the font size of the texts, in points
        /// </summary>
        private const double FONTSIZETOLERANCE = 0.1;

        /// <summary>
        /// Thickness of the lines of headers and footers, in points
        /// </summary>
        private const double LINETHICKNESS = HeaderFooterRenderer.LINETHICKNESS;

        /// <summary>
        /// Height of a page whose content fills the first A4 page with the default margins, in CSS pixels: 1000 pixels of
        /// block and a line of 20 pixels, in a printable area of 1046.9 pixels
        /// </summary>
        private const string FULLPAGEHTML =
            "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Full</title><style>html, body { margin: 0; padding: 0; }"
            + " body { font: 20px/1 sans-serif; } div { height: 1000px; } p { margin: 0; }</style></head>"
            + "<body><div></div><p>LASTTOKEN</p></body></html>";

        #endregion

        #region Methods

        #region Headers and footers

        /// <summary>
        /// A header that does not fit in the top margin makes it grow to the height of the header plus its spacing: the
        /// content moves down, with a debug message
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HeaderLargerThanMargin_MovesContentDown()
        {
            // Arrange
            var plain     = CreateDocument();
            var headed    = CreateDocument();
            var header    = headed.Objects[0].Header;
            var converter = new PdfConverter(TestBrowser.GetHost());
            var debug     = new ConcurrentQueue<string>();
            header.Right    = "[page]/[topage]";
            header.FontSize = HEADERFONTSIZE;
            header.Spacing  = Length.Parse("20mm");
            converter.Message += (sender, e) =>
            {
                if (e.Level == MessageLevel.Debug)
                {
                    debug.Enqueue(e.Message);
                }
            };

            // Act
            var plainTop  = GetTokenTop(await TestPdf.ConvertAsync(plain), 1, ORIGINTOKEN);
            var headedTop = GetTokenTop(await converter.ConvertAsync(headed), 1, ORIGINTOKEN);

            // Assert: the margin grows from 10 mm to one line of text plus 20 mm
            var shift = plainTop - headedTop - 10 * TestPdf.POINTSPERMILLIMETER;
            Assert.IsTrue(shift > HEADERFONTSIZE - CONTENTTOLERANCE && shift < HEADERFONTSIZE * MAXIMUMLINERATIO + CONTENTTOLERANCE,
                $"Height of the header: {shift}");
            Assert.AreEqual(1, debug.Count(message => message.Contains(headed.Objects[0].Description)));
        }

        /// <summary>
        /// A header that fits in the top margin leaves the content where the margin puts it
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HeaderWithinMargin_KeepsContentPosition()
        {
            // Arrange
            var plain  = CreateDocument();
            var headed = CreateDocument();
            plain.Margins.Top  = Length.Parse("50mm");
            headed.Margins.Top = Length.Parse("50mm");
            headed.Objects[0].Header.Center  = "[title]";
            headed.Objects[0].Header.Line    = true;
            headed.Objects[0].Header.Spacing = Length.Parse("5mm");

            // Act
            var plainTop  = GetTokenTop(await TestPdf.ConvertAsync(plain), 1, ORIGINTOKEN);
            var headedTop = GetTokenTop(await TestPdf.ConvertAsync(headed), 1, ORIGINTOKEN);

            // Assert
            Assert.AreEqual(plainTop, headedTop, ORDINATETOLERANCE);
        }

        /// <summary>
        /// A footer that does not fit in the bottom margin makes it grow: the content that filled the first page continues on
        /// a second page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_FooterLargerThanMargin_ReducesContentOfPage()
        {
            // Arrange
            var plain  = TestPdf.CreateDocument(HtmlSource.FromHtml(FULLPAGEHTML));
            var footed = TestPdf.CreateDocument(HtmlSource.FromHtml(FULLPAGEHTML));
            footed.Objects[0].Footer.Left    = "[webpage]";
            footed.Objects[0].Footer.Right   = "[page]";
            footed.Objects[0].Footer.Spacing = Length.Parse("30mm");

            // Act
            var plainPages  = CountPages(await TestPdf.ConvertAsync(plain));
            var footedPages = CountPages(await TestPdf.ConvertAsync(footed));

            // Assert
            Assert.AreEqual(1, plainPages);
            Assert.AreEqual(2, footedPages);
        }

        /// <summary>
        /// The header of a cover is ignored: no document is loaded and the cover keeps the margins of the options, also when
        /// the following page has a header of its own
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_CoverWithHeader_IgnoresHeader()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var cover    = PdfObjectOptions.Cover(TestPdf.GetPageSource(PAGEFILE, false));
            cover.Header.Right   = "[page]";
            cover.Header.Spacing = Length.Parse("50mm");
            document.Objects.Add(cover);
            document.Objects.Add(PdfObjectOptions.Page(TestPdf.GetPageSource(PAGEFILE, false)));
            var converter = new PdfConverter(TestBrowser.GetHost());
            var phases    = new ConcurrentQueue<string>();
            converter.PhaseChanged += (sender, e) => phases.Enqueue(e.Phase.ToString());

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            Assert.DoesNotContain("LoadingHeadersAndFooters", phases.ToArray());
            Assert.DoesNotContain("PrintingHeadersAndFooters", phases.ToArray());
            Assert.AreEqual(GetTokenTop(pdf, 2, ORIGINTOKEN), GetTokenTop(pdf, 1, ORIGINTOKEN), ORDINATETOLERANCE);
        }

        /// <summary>
        /// The documents of the headers and footers are loaded in their own phase, after the pages and before the links, and
        /// their strips printed in their own phase, after the pages, with the progress on the distinct documents: the two
        /// objects share the text header, which has the same text
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ObjectsWithHeadersAndFooters_RaisesPhasesOnDocuments()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var first    = PdfObjectOptions.Page(TestPdf.GetPageSource(PAGEFILE, false));
            var second   = PdfObjectOptions.Page(TestPdf.GetPageSource(PAGEFILE, false));
            first.Header.Right  = "[page]";
            second.Header.Right = "[page]";
            second.Footer.Line  = true;
            document.Objects.Add(first);
            document.Objects.Add(second);
            var converter = new PdfConverter(TestBrowser.GetHost());
            var events    = new ConcurrentQueue<string>();
            converter.PhaseChanged    += (sender, e) => events.Enqueue(e.Phase.ToString());
            converter.ProgressChanged += (sender, e) => events.Enqueue($"{e.Phase} {e.CompletedObjects}/{e.TotalObjects}");

            // Act
            await converter.ConvertAsync(document);

            // Assert
            var expected = new[]
            {
                "LoadingPages", "LoadingPages 0/2", "LoadingPages 1/2", "LoadingPages 2/2",
                "LoadingHeadersAndFooters", "LoadingHeadersAndFooters 0/2", "LoadingHeadersAndFooters 1/2",
                "LoadingHeadersAndFooters 2/2",
                "ResolvingLinks", "ResolvingLinks 0/2", "ResolvingLinks 1/2", "ResolvingLinks 2/2",
                "PrintingPages", "PrintingPages 0/2", "PrintingPages 1/2", "PrintingPages 2/2",
                "PrintingHeadersAndFooters", "PrintingHeadersAndFooters 0/2", "PrintingHeadersAndFooters 1/2",
                "PrintingHeadersAndFooters 2/2",
                "ComposingDocument", "ComposingDocument 0/1", "ComposingDocument 1/1",
            };
            CollectionAssert.AreEqual(expected, events.ToArray());
        }

        /// <summary>
        /// Header and footer that leave no space for the content stop the conversion with PrintFailed, and no browser process
        /// stays active
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HeaderAndFooterWithoutSpaceForContent_ThrowsPrintFailed()
        {
            // Arrange
            var document = CreateDocument();
            document.Objects[0].Header.Right   = "[page]";
            document.Objects[0].Header.Spacing = Length.Parse("150mm");
            document.Objects[0].Footer.Right   = "[page]";
            document.Objects[0].Footer.Spacing = Length.Parse("150mm");

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => TestPdf.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.PrintFailed, exception.Error);
        }

        /// <summary>
        /// V5: a rule @page { margin } of the page does not move the content from the margins of the object, with and without
        /// a header that makes the top margin grow
        /// </summary>
        /// <param name="pageStyle">Rule @page of the page</param>
        /// <param name="withHeader">True to add a header larger than the top margin</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("@page { margin: 50mm 40mm; }", false)]
        [DataRow("@page { margin: 50mm 40mm !important; }", false)]
        [DataRow("@page :first { margin: 50mm 40mm !important; }", true)]
        public async Task ConvertAsync_PageMarginRule_KeepsMarginsOfObject(string pageStyle, bool withHeader)
        {
            // Arrange
            var plain = CreateMarginRuleDocument(string.Empty, withHeader);
            var ruled = CreateMarginRuleDocument(pageStyle, withHeader);

            // Act
            var plainWord = GetTokenBox(await TestPdf.ConvertAsync(plain), 1, ORIGINTOKEN);
            var ruledWord = GetTokenBox(await TestPdf.ConvertAsync(ruled), 1, ORIGINTOKEN);

            // Assert
            Assert.AreEqual(plainWord.Top, ruledWord.Top, CONTENTTOLERANCE);
            Assert.AreEqual(plainWord.Left, ruledWord.Left, CONTENTTOLERANCE);
        }

        /// <summary>
        /// The text header and the HTML footer number every page of the document, the cover included but without header and
        /// footer, with the page offset; the footer shows also the title of the object of each page
        /// </summary>
        /// <param name="pageOffset">Number added to the position of each page</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(0)]
        [DataRow(5)]
        [DataRow(-1)]
        public async Task ConvertAsync_CoverAndPagesWithHeaderAndFooter_NumbersEveryPage(int pageOffset)
        {
            // Arrange: cover of one page, page of two pages and page of one page
            var document = CreateNumberedDocument(TestPdf.GetPageSource(PAGEFILE, false), TestPdf.GetPageSource(TALLPAGEFILE, false),
                TestPdf.GetPageSource(PAGEFILE, false));
            document.PageOffset = pageOffset;
            var lastPage = 4 + pageOffset;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var reader = TestPdf.Open(pdf))
            {
                var pages = reader.GetPages().ToList();
                Assert.HasCount(4, pages);
                Assert.IsFalse(pages[0].GetWords().Any(word => word.Text.Contains("/") || word.Text.StartsWith(HTMLFOOTERTOKEN)),
                    "The cover has a header or a footer: " + pages[0].Text);

                for (var pageIndex = 1; pageIndex < pages.Count; pageIndex++)
                {
                    var words = pages[pageIndex].GetWords().Select(word => word.Text).ToList();
                    Assert.Contains($"{pageIndex + 1 + pageOffset}/{lastPage}", words);
                    Assert.Contains($"{HTMLFOOTERTOKEN}{pageIndex + 1 + pageOffset}OF{lastPage}", words);
                    Assert.Contains(pageIndex < 3 ? "Two" : PAGETITLE, words);
                }
            }
        }

        /// <summary>
        /// The copies of the document have the same numbers in the text header and in the HTML footer, with and without
        /// collation
        /// </summary>
        /// <param name="collate">True to collate the copies</param>
        /// <param name="expected">Expected numbers of the pages, in order</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true, new[] { "1/3", "2/3", "3/3", "1/3", "2/3", "3/3" })]
        [DataRow(false, new[] { "1/3", "1/3", "2/3", "2/3", "3/3", "3/3" })]
        public async Task ConvertAsync_TwoCopies_RepeatsNumbersInEveryCopy(bool collate, string[] expected)
        {
            // Arrange
            var document = new PdfDocumentOptions { Copies = 2, Collate = collate };
            document.Objects.Add(PdfObjectOptions.Page(TestPdf.GetPageSource(TALLPAGEFILE, false)));
            document.Objects.Add(PdfObjectOptions.Page(TestPdf.GetPageSource(PAGEFILE, false)));

            foreach (var pageObject in document.Objects)
            {
                pageObject.Header.Right = "[page]/[topage]";
                pageObject.Footer.Html  = GetHeaderFooterSource(FOOTERFILE);
            }

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var reader = TestPdf.Open(pdf))
            {
                var pages   = reader.GetPages().ToList();
                var numbers = pages.Select(page => page.GetWords().Single(word => word.Text.Contains("/")).Text).ToArray();
                var footers = pages.Select(page => page.GetWords().Single(word => word.Text.StartsWith(HTMLFOOTERTOKEN)).Text).ToArray();
                CollectionAssert.AreEqual(expected, numbers);
                CollectionAssert.AreEqual(expected.Select(number => HTMLFOOTERTOKEN + number.Replace("/", "OF")).ToArray(), footers);
            }
        }

        /// <summary>
        /// An HTML header that cannot be loaded follows the load error handling of its object: with Abort the conversion fails
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HtmlHeaderLoadErrorWithAbort_ThrowsLoadFailed()
        {
            // Arrange
            var document = CreateDocument();
            document.Objects[0].Header.Html = HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "404"));
            var converter = new PdfConverter(TestBrowser.GetHost());

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
        }

        /// <summary>
        /// An HTML header that cannot be loaded follows the load error handling of its object: with Skip the object is printed
        /// without the header, with Ignore the header prints what was loaded; both with a warning
        /// </summary>
        /// <param name="errorHandling">Load error handling of the object</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(LoadErrorHandling.Skip)]
        [DataRow(LoadErrorHandling.Ignore)]
        public async Task ConvertAsync_HtmlHeaderLoadError_AppliesErrorHandlingOfObject(LoadErrorHandling errorHandling)
        {
            // Arrange
            var document  = CreateDocument();
            var converter = new PdfConverter(TestBrowser.GetHost());
            var warnings  = new ConcurrentQueue<string>();
            document.Objects[0].Header.Html        = HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "404"));
            document.Objects[0].Load.ErrorHandling = errorHandling;
            converter.Message += (sender, e) =>
            {
                if (e.Level == MessageLevel.Warning)
                {
                    warnings.Enqueue(e.Message);
                }
            };

            // Act
            var text = TestPdf.GetText(await converter.ConvertAsync(document));

            // Assert
            Assert.HasCount(1, warnings);
            Assert.Contains(ORIGINTOKEN, text);
            Assert.AreEqual(errorHandling == LoadErrorHandling.Ignore, text.Contains(TestServer.STATUSTEXT + "404"), text);
        }

        /// <summary>
        /// V4: the lines of header and footer are at their spacing from the content area of the page, within 1 point, also
        /// when the header makes the top margin grow to a fraction of point; the texts stand beyond the lines
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HeaderAndFooterWithLines_PlacesStripsAtSpacingFromContent()
        {
            // Arrange: the header and its spacing exceed the top margin of 10 mm, the footer fits in the bottom margin
            var document = CreateDocument();
            var header   = document.Objects[0].Header;
            var footer   = document.Objects[0].Footer;
            header.Left     = "HEADERTOKEN";
            header.FontSize = 13.7;
            header.Line     = true;
            header.Spacing  = Length.Parse("7.3mm");
            footer.Right    = "FOOTERTOKEN";
            footer.Line     = true;
            footer.Spacing  = Length.Parse("2.7mm");

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: the lines are the filled paths 0.75 points high; the content area is the clipping path of the page
            using (var reader = TestPdf.Open(pdf))
            {
                var page    = reader.GetPage(1);
                var content = page.Paths.Where(path => path.IsClipping).Select(path => path.GetBoundingRectangle()!.Value)
                    .Single(bounds => bounds.Height > 100);
                var lines   = page.Paths.Where(path => path.IsFilled).Select(path => path.GetBoundingRectangle()!.Value)
                    .Where(bounds => Math.Abs(bounds.Height - LINETHICKNESS) < 0.01)
                    .OrderByDescending(bounds => bounds.Bottom)
                    .ToList();
                Assert.HasCount(2, lines);
                Assert.AreEqual(header.Spacing.ToPoints(), lines[0].Bottom - content.Top, POSITIONTOLERANCE);
                Assert.AreEqual(footer.Spacing.ToPoints(), content.Bottom - lines[1].Top, POSITIONTOLERANCE);
                Assert.AreEqual(content.Left, lines[0].Left, POSITIONTOLERANCE);
                Assert.AreEqual(content.Right, lines[0].Right, POSITIONTOLERANCE);
                Assert.IsGreaterThan(lines[0].Top, TestPdf.FindWord(page, "HEADERTOKEN").BoundingBox.Bottom);
                Assert.IsLessThan(lines[1].Bottom, TestPdf.FindWord(page, "FOOTERTOKEN").BoundingBox.Top);
            }
        }

        /// <summary>
        /// V9: the three texts are aligned to the left, to the center and to the right of the strip, in the font and size of
        /// the options (Arial, or a font with its metrics such as Liberation Sans on Linux), with extractable text
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TextHeader_AlignsTextsInFontOfOptions()
        {
            // Arrange
            var document = CreateDocument();
            var header   = document.Objects[0].Header;
            header.Left     = "LEFTTOKEN";
            header.Center   = "CENTERTOKEN";
            header.Right    = "RIGHTTOKEN";
            header.FontSize = 10;
            var margin = document.Margins.Left.ToPoints();

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var reader = TestPdf.Open(pdf))
            {
                var page   = reader.GetPage(1);
                var left   = TestPdf.FindWord(page, "LEFTTOKEN");
                var center = TestPdf.FindWord(page, "CENTERTOKEN");
                var right  = TestPdf.FindWord(page, "RIGHTTOKEN");
                var width  = document.GetPageWidth().ToPoints();
                Assert.AreEqual(margin, left.BoundingBox.Left, POSITIONTOLERANCE);
                Assert.AreEqual(width / 2, (center.BoundingBox.Left + center.BoundingBox.Right) / 2, POSITIONTOLERANCE);
                Assert.AreEqual(width - margin, right.BoundingBox.Right, POSITIONTOLERANCE);

                foreach (var letter in left.Letters)
                {
                    var fontName = letter.FontName ?? string.Empty;
                    Assert.IsTrue(fontName.Contains("Arial") || fontName.Contains("LiberationSans"), fontName);
                    Assert.AreEqual(header.FontSize, letter.PointSize, FONTSIZETOLERANCE);
                }
            }
        }

        /// <summary>
        /// Intervento 009: the title of the page, read after its loading, and the title of the document are measured in the text
        /// header, so a title that wraps on several lines of its column is printed whole, without warnings, and the page
        /// numbers of the other column stand on its last line, against the content
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TextHeaderWithLongTitles_PrintsTitlesWithoutClipping()
        {
            // Arrange
            var title      = "A title long enough to wrap on several lines in a third of the strip of the header";
            var document   = new PdfDocumentOptions();
            var converter  = new PdfConverter(TestBrowser.GetHost());
            var warnings   = new ConcurrentQueue<string>();
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromHtml(
                "<!DOCTYPE html><html><head><title>" + title + "</title></head><body><p>BODYTOKEN</p></body></html>"));
            pageObject.Header.Left   = "[title]";
            pageObject.Header.Center = "[doctitle]";
            pageObject.Header.Right  = "[page]/[topage]";
            document.Objects.Add(pageObject);
            converter.Message += (sender, e) =>
            {
                if (e.Level == MessageLevel.Warning)
                {
                    warnings.Enqueue(e.Message);
                }
            };

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert: the two titles are written whole, split into words
            Assert.IsEmpty(warnings, string.Join("\n", warnings));

            using (var reader = TestPdf.Open(pdf))
            {
                var words    = reader.GetPage(1).GetWords().ToList();
                var number   = words.Single(word => word.Text == "1/1");
                var lastWord = title.Split(' ').Last();
                var texts    = words.Select(word => word.Text).ToList();
                Assert.HasCount(2, texts.Where(text => text == lastWord).ToList(), string.Join(" ", texts));
                Assert.HasCount(2, texts.Where(text => text == "A").ToList(), string.Join(" ", texts));

                foreach (var word in words.Where(word => word.Text == lastWord))
                {
                    Assert.AreEqual(word.Letters[0].StartBaseLine.Y, number.Letters[0].StartBaseLine.Y, POSITIONTOLERANCE);
                }
            }
        }

        /// <summary>
        /// The composed PDF with header and footer on a cover and two pages passes the structural check of qpdf without errors
        /// and warnings, with and without compression, with copies and grayscale; inconclusive where qpdf is not available
        /// </summary>
        /// <param name="compression">Compression of the streams</param>
        /// <param name="grayscale">Pages in shades of gray</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true, false)]
        [DataRow(false, false)]
        [DataRow(true, true)]
        [DataRow(false, true)]
        public async Task ConvertAsync_HeadersWithCopies_PassesQpdfCheck(bool compression, bool grayscale)
        {
            // Arrange
            var document = CreateNumberedDocument(TestPdf.GetPageSource(PAGEFILE, false), TestPdf.GetPageSource(TALLPAGEFILE, false),
                TestPdf.GetPageSource(PAGEFILE, false));
            document.Compression = compression;
            document.Grayscale   = grayscale;
            document.Copies      = 2;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            var check = Qpdf.Check(pdf);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        #endregion

        #region Shared documents of headers and footers

        /// <summary>
        /// Interventions 007 and 008: the objects with the same text header share its document, the objects with the same HTML
        /// footer and the same options share its document, an object with another zoom has its own; each document is loaded
        /// and printed once, and every page has its own numbers and the title of its object
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ObjectsWithSameDocuments_LoadsAndPrintsEachDistinctDocumentOnce()
        {
            // Arrange: four objects of one page, the last with another zoom
            var document = new PdfDocumentOptions();

            for (var index = 1; index <= 4; index++)
            {
                var pageObject = PdfObjectOptions.Page(CreateHtmlSource("PAGE" + index, "Title" + index));
                pageObject.Header.Right = "[page]/[topage]";
                pageObject.Footer.Html  = GetHeaderFooterSource(FOOTERFILE);
                document.Objects.Add(pageObject);
            }

            document.Objects[3].Web.Zoom = 1.5;
            var converter = new PdfConverter(TestBrowser.GetHost());
            var totals    = new ConcurrentQueue<string>();
            converter.ProgressChanged += (sender, e) => totals.Enqueue($"{e.Phase} {e.TotalObjects}");

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert: one text header and two footers
            Assert.Contains("LoadingHeadersAndFooters 3", totals);
            Assert.Contains("PrintingHeadersAndFooters 3", totals);

            using (var reader = TestPdf.Open(pdf))
            {
                var pages = reader.GetPages().ToList();
                Assert.HasCount(4, pages);

                for (var index = 0; index < pages.Count; index++)
                {
                    var words = pages[index].GetWords().Select(word => word.Text).ToList();
                    Assert.Contains($"{index + 1}/4", words);
                    Assert.Contains($"{HTMLFOOTERTOKEN}{index + 1}OF4", words);
                    Assert.Contains($"Title{index + 1}", words);
                }
            }
        }

        /// <summary>
        /// A text header with the title generates a document for each title: the objects with the same title share it
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TextHeaderWithTitle_SharesDocumentOfSameTitle()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var titles   = new[] { "Alpha", "Beta", "Alpha" };

            foreach (var title in titles)
            {
                var pageObject = PdfObjectOptions.Page(CreateHtmlSource("PAGE" + title, title));
                pageObject.Header.Left = "[title]";
                document.Objects.Add(pageObject);
            }

            var converter = new PdfConverter(TestBrowser.GetHost());
            var totals    = new ConcurrentQueue<string>();
            converter.ProgressChanged += (sender, e) => totals.Enqueue($"{e.Phase} {e.TotalObjects}");

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            Assert.Contains("LoadingHeadersAndFooters 2", totals);

            using (var reader = TestPdf.Open(pdf))
            {
                var headers = reader.GetPages()
                    .Select(page => page.GetWords().Single(word => word.Text == "Alpha" || word.Text == "Beta").Text)
                    .ToArray();
                CollectionAssert.AreEqual(titles, headers);
            }
        }

        /// <summary>
        /// Intervention 016: the text headers with different titles and the text footer are variants of a single tab, loaded
        /// together with the HTML footers of other objects; every page has the header of its own title, also when the title
        /// wraps, and its footer, without warnings, and the totals count each distinct document
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TextModelsWithHtmlDocuments_PrintsEachVariant()
        {
            // Arrange: six titles, the third long enough to wrap; objects 2 and 5 have an HTML footer, the others a text footer
            var longTitle = "A title long enough to wrap on several lines in a third of the strip of the header";
            var titles    = new[] { "Title1", "Title2", longTitle, "Title4", "Title5", "Title6" };
            var document  = new PdfDocumentOptions();

            for (var index = 0; index < titles.Length; index++)
            {
                var pageObject = PdfObjectOptions.Page(CreateHtmlSource("PAGE" + (index + 1), titles[index]));
                pageObject.Header.Left = "[title]";

                if (index == 1 || index == 4)
                {
                    pageObject.Footer.Html = GetHeaderFooterSource(FOOTERFILE);
                }
                else
                {
                    pageObject.Footer.Right    = "TEXTFOOTER[page]";
                    pageObject.Footer.FontSize = 8;
                }

                document.Objects.Add(pageObject);
            }

            var converter = new PdfConverter(TestBrowser.GetHost());
            var totals    = new ConcurrentQueue<string>();
            var warnings  = new ConcurrentQueue<string>();
            converter.ProgressChanged += (sender, e) => totals.Enqueue($"{e.Phase} {e.TotalObjects}");
            converter.Message         += (sender, e) =>
            {
                if (e.Level == MessageLevel.Warning)
                {
                    warnings.Enqueue(e.Message);
                }
            };

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert: six headers, the text footer and the HTML footer
            Assert.IsEmpty(warnings, string.Join("\n", warnings));
            Assert.Contains("LoadingHeadersAndFooters 8", totals);
            Assert.Contains("PrintingHeadersAndFooters 8", totals);

            using (var reader = TestPdf.Open(pdf))
            {
                var pages = reader.GetPages().ToList();
                Assert.HasCount(titles.Length, pages);

                for (var index = 0; index < pages.Count; index++)
                {
                    var words  = pages[index].GetWords().Select(word => word.Text).ToList();
                    var footer = index == 1 || index == 4 ? $"{HTMLFOOTERTOKEN}{index + 1}OF6" : $"TEXTFOOTER{index + 1}";

                    CollectionAssert.IsSubsetOf(titles[index].Split(' '), words, string.Join(" ", words));
                    Assert.Contains(footer, words);
                }
            }
        }

        /// <summary>
        /// An HTML header shared by two objects that cannot be loaded, with the error handling Skip, is loaded once: one
        /// warning, and both objects are printed without the header
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_SharedHtmlHeaderLoadErrorWithSkip_WarnsOnceForAllObjects()
        {
            // Arrange
            var document  = new PdfDocumentOptions();
            var converter = new PdfConverter(TestBrowser.GetHost());
            var warnings  = new ConcurrentQueue<string>();

            for (var index = 0; index < 2; index++)
            {
                var pageObject = PdfObjectOptions.Page(TestPdf.GetPageSource(PAGEFILE, false));
                pageObject.Header.Html        = HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "404"));
                pageObject.Load.ErrorHandling = LoadErrorHandling.Skip;
                document.Objects.Add(pageObject);
            }

            converter.Message += (sender, e) =>
            {
                if (e.Level == MessageLevel.Warning)
                {
                    warnings.Enqueue(e.Message);
                }
            };

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            Assert.HasCount(1, warnings);

            using (var reader = TestPdf.Open(pdf))
            {
                var pages = reader.GetPages().ToList();
                Assert.HasCount(2, pages);
                Assert.IsTrue(pages.All(page => page.Text.Contains(ORIGINTOKEN)));
                Assert.IsFalse(pages.Any(page => page.Text.Contains(TestServer.STATUSTEXT + "404")));
            }
        }

        #endregion

        #region Links of headers and footers

        /// <summary>
        /// The links of an HTML header point to the start of another object, to an element of another object and to an element
        /// of the object of the header, in every copy; the external link keeps the URL written in the document (V8), and the
        /// link to an element of the header itself is removed. The area of each link covers its text (V8)
        /// </summary>
        /// <param name="copies">Number of copies</param>
        /// <param name="collate">True to collate the copies</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(1, true)]
        [DataRow(2, true)]
        [DataRow(2, false)]
        public async Task ConvertAsync_HtmlHeaderWithLinks_PointToObjectsInSameCopy(int copies, bool collate)
        {
            // Arrange: a copy has the two pages of the first object, with the header, and the four of the second
            var document   = CreateLinkedDocument(false);
            var copyLength = FIRSTPAGECOUNT + SECONDPAGECOUNT;
            var tokens     = new[] { "HEADSTART", "HEADHEADING", "HEADOWN", "HEADEXTERNAL" };
            document.Objects[0].Header.Html = GetHeaderFooterSource(LINKSHEADERFILE);
            document.Copies                 = copies;
            document.Collate                = collate;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: the second page of the first object has only the links of the header
            using (var result = TestPdf.Open(pdf))
            {
                Assert.AreEqual(copies * copyLength, result.NumberOfPages);

                for (var copy = 0; copy < copies; copy++)
                {
                    var page        = result.GetPage(GetCopyPageNumber(document, copyLength, copy, 1));
                    var annotations = page.GetAnnotations().ToArray();
                    Assert.HasCount(4, annotations);
                    AssertStartDestination(result, annotations[0], GetCopyPageNumber(document, copyLength, copy, FIRSTPAGECOUNT));
                    AssertMarkerDestination(result, annotations[1], GetCopyPageNumber(document, copyLength, copy, 3), "HEADINGTOKEN");
                    AssertMarkerDestination(result, annotations[2], page.Number, "OWNTOKEN");
                    Assert.AreEqual(HEADEREXTERNALURL, ((UriAction)annotations[3].Action!).Uri);

                    for (var index = 0; index < tokens.Length; index++)
                    {
                        AssertLinkCoversWord(annotations[index], TestPdf.FindWord(page, tokens[index]));
                    }
                }
            }
        }

        /// <summary>
        /// The links of an HTML footer are on every page of their object, after the links of the page, and follow the link
        /// options of the object: the links to the objects are internal links, the link to a URL an external link
        /// </summary>
        /// <param name="internalLinks">Internal links of the object</param>
        /// <param name="externalLinks">External links of the object</param>
        /// <param name="expectedInternal">Expected number of internal links of the second page</param>
        /// <param name="expectedExternal">Expected number of external links of the second page</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true, true, 3, 1)]
        [DataRow(false, true, 0, 1)]
        [DataRow(true, false, 3, 0)]
        public async Task ConvertAsync_HtmlFooterWithLinks_FollowsLinkOptionsOfObject(bool internalLinks, bool externalLinks,
            int expectedInternal, int expectedExternal)
        {
            // Arrange
            var document = CreateLinkedDocument(false);
            document.Objects[0].Footer.Html   = GetHeaderFooterSource(LINKSHEADERFILE);
            document.Objects[0].InternalLinks = internalLinks;
            document.Objects[0].ExternalLinks = externalLinks;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: the first page has the links of the page too
            using (var result = TestPdf.Open(pdf))
            {
                var firstPage  = result.GetPage(1).GetAnnotations().Select(annotation => annotation.Action).ToArray();
                var secondPage = result.GetPage(2).GetAnnotations().Select(annotation => annotation.Action).ToArray();
                Assert.AreEqual(expectedInternal, secondPage.OfType<GoToAction>().Count());
                Assert.AreEqual(expectedExternal, secondPage.OfType<UriAction>().Count());
                Assert.AreEqual(secondPage.Length + (internalLinks ? 7 : 0) + (externalLinks ? 1 : 0), firstPage.Length);
            }
        }

        /// <summary>
        /// The composed PDF with the links of the headers in two copies passes the structural check of qpdf without errors
        /// and warnings; inconclusive where qpdf is not available
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HeaderLinksWithCopies_PassesQpdfCheck()
        {
            // Arrange
            var document = CreateLinkedDocument(false);
            document.Objects[0].Header.Html = GetHeaderFooterSource(LINKSHEADERFILE);
            document.Objects[1].Footer.Html = GetHeaderFooterSource(LINKSHEADERFILE);
            document.Copies                 = 2;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            var check = Qpdf.Check(pdf);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Creates a document of a cover and pages, each with the header "[page]/[topage]" on the right and the footer
        /// of footer.html, with a line; the cover ignores them
        /// </summary>
        /// <param name="cover">Origin of the cover</param>
        /// <param name="pages">Origins of the pages</param>
        /// <returns>Document</returns>
        private static PdfDocumentOptions CreateNumberedDocument(HtmlSource cover, params HtmlSource[] pages)
        {
            var result = new PdfDocumentOptions();
            result.Objects.Add(PdfObjectOptions.Cover(cover));

            foreach (var page in pages)
            {
                result.Objects.Add(PdfObjectOptions.Page(page));
            }

            foreach (var pageObject in result.Objects)
            {
                pageObject.Header.Right = "[page]/[topage]";
                pageObject.Footer.Html  = GetHeaderFooterSource(FOOTERFILE);
                pageObject.Footer.Line  = true;
            }

            return result;
        }

        /// <summary>
        /// Checks that the area of a link covers the text of the link (V8)
        /// </summary>
        /// <param name="annotation">Link annotation</param>
        /// <param name="word">Text of the link</param>
        private static void AssertLinkCoversWord(Annotation annotation, Word word)
        {
            var area = annotation.Rectangle;
            var box  = word.BoundingBox;

            Assert.IsLessThanOrEqualTo(box.Left + POSITIONTOLERANCE, area.Left, word.Text);
            Assert.IsGreaterThanOrEqualTo(box.Right - POSITIONTOLERANCE, area.Right, word.Text);
            Assert.IsLessThanOrEqualTo(box.Bottom + POSITIONTOLERANCE, area.Bottom, word.Text);
            Assert.IsGreaterThanOrEqualTo(box.Top - POSITIONTOLERANCE, area.Top, word.Text);
        }

        /// <summary>
        /// Returns the origin of a test page of the headers and footers, as a local file
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Origin of the page</returns>
        private static HtmlSource GetHeaderFooterSource(string fileName)
            => HtmlSource.FromFile(TestPdf.GetPagePath(HEADERFOOTERFOLDER, fileName));

        /// <summary>
        /// Creates a document of a page with a style rule, and optionally a header larger than the top margin
        /// </summary>
        /// <param name="pageStyle">Style rules of the page</param>
        /// <param name="withHeader">True to add the header</param>
        /// <returns>Document</returns>
        private static PdfDocumentOptions CreateMarginRuleDocument(string pageStyle, bool withHeader)
        {
            var html   = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Margins</title><style>html, body { margin: 0; }"
                + " body { font: 20px/1 sans-serif; } " + pageStyle + "</style></head><body><p>" + ORIGINTOKEN + "</p></body></html>";
            var result = TestPdf.CreateDocument(HtmlSource.FromHtml(html));

            if (withHeader)
            {
                result.Objects[0].Header.Center  = "[page]";
                result.Objects[0].Header.Spacing = Length.Parse("25mm");
            }

            return result;
        }

        /// <summary>
        /// Gets the top of a word of a page of a PDF
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <param name="pageNumber">Number of the page, from 1</param>
        /// <param name="token">Text of the word</param>
        /// <returns>Ordinate of the top of the word</returns>
        private static double GetTokenTop(byte[] pdf, int pageNumber, string token)
            => GetTokenBox(pdf, pageNumber, token).Top;

        /// <summary>
        /// Gets the bounding box of a word of a page of a PDF
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <param name="pageNumber">Number of the page, from 1</param>
        /// <param name="token">Text of the word</param>
        /// <returns>Bounding box of the word</returns>
        private static UglyToad.PdfPig.Core.PdfRectangle GetTokenBox(byte[] pdf, int pageNumber, string token)
        {
            UglyToad.PdfPig.Core.PdfRectangle result;

            using (var reader = TestPdf.Open(pdf))
            {
                result = TestPdf.FindWord(reader.GetPage(pageNumber), token).BoundingBox;
            }

            return result;
        }

        /// <summary>
        /// Counts the pages of a PDF
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Number of pages</returns>
        private static int CountPages(byte[] pdf)
        {
            int result;

            using (var reader = TestPdf.Open(pdf))
            {
                result = reader.NumberOfPages;
            }

            return result;
        }

        #endregion

        #endregion
    }
}
