using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Resources;
using OSKHtmlToPdf.Tests.TestSupport;
using UglyToad.PdfPig.Annotations;
using UglyToad.PdfPig.Content;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;
using PigDocument = UglyToad.PdfPig.PdfDocument;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of the tables of contents of the conversion: page numbers of the entries with the table of contents before the
    /// content, copies and page offset, passes of the stabilization, more tables of contents, custom style sheets, headers and
    /// footers, outline, errors, links of the entries and links back from the headings
    /// </summary>
    public partial class PdfConverterTests
    {
        #region Constants

        /// <summary>
        /// Title of the tables of contents of the tests: a single word, so it is found as a token
        /// </summary>
        private const string TOCTITLE = "TocTitle";

        /// <summary>
        /// Distance allowed between the baselines of the text of an entry and of its page number, in points
        /// </summary>
        private const double BASELINETOLERANCE = 0.5;

        /// <summary>
        /// Maximum distance of the top of the marker of a heading above the top of its glyphs, in points: the half leading and
        /// the ascent of the font of a heading h1
        /// </summary>
        private const double HEADINGMARKERTOLERANCE = 8;

        #endregion

        #region Methods

        #region Table of contents

        /// <summary>
        /// In a document with a cover, a table of contents of more pages before two chapters, the number of each entry of the
        /// table of contents is the page where its heading is printed, with the page offset and in every copy; the outline of
        /// the event has the same numbers; two passes are needed, because the table of contents moves the chapters (criterion
        /// of exit of the phase 5)
        /// </summary>
        /// <param name="pageOffset">Page offset</param>
        /// <param name="copies">Number of copies</param>
        /// <param name="collate">Collation of the copies</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(0, 1, true)]
        [DataRow(-1, 1, true)]
        [DataRow(0, 2, true)]
        [DataRow(-1, 2, false)]
        public async Task ConvertAsync_TableOfContentsBeforeContent_NumbersArePagesOfHeadings(int pageOffset, int copies, bool collate)
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var outlines  = new ConcurrentQueue<DocumentOutline>();
            var passes    = CountTableOfContentsPasses(converter);
            var document  = CreateBookDocument(2, 60);
            document.PageOffset = pageOffset;
            document.Copies     = copies;
            document.Collate    = collate;
            converter.OutlineCreated += (sender, e) => outlines.Enqueue(e.Outline);

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            var numbers = AssertTableOfContentsNumbers(pdf, document, GetBookTokens(2, 60), 1);
            var outline = outlines.Single();
            Assert.AreEqual(2, passes.Count);
            Assert.IsGreaterThan(1L, outline.Items[2].PageNumber - outline.Items[1].PageNumber, "The table of contents has one page");
            Assert.AreEqual(numbers[TOCTITLE], outline.Items[1].Children.Single().PageNumber);
            CollectionAssert.AreEqual(outline.Items[2].Children.Single().Children.Select(item => numbers[item.Title]).ToArray(),
                outline.Items[2].Children.Single().Children.Select(item => item.PageNumber).ToArray());
        }

        /// <summary>
        /// The tables of contents stabilize in one pass when they fit in one page, in two when they have more pages, also of
        /// more than 20 pages, before and after the content; the numbers are right in every case (V7)
        /// </summary>
        /// <param name="headings">Number of headings of the chapter</param>
        /// <param name="tocFirst">True for the table of contents before the content</param>
        /// <param name="minimumPages">Minimum number of pages of the table of contents</param>
        /// <param name="expectedPasses">Number of passes expected</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(10, true, 1, 1)]
        [DataRow(150, true, 3, 2)]
        [DataRow(150, false, 3, 2)]
        [DataRow(1200, true, 21, 2)]
        public async Task ConvertAsync_TableOfContentsSizes_StabilizesInPasses(int headings, bool tocFirst, int minimumPages,
            int expectedPasses)
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var outlines  = new ConcurrentQueue<DocumentOutline>();
            var passes    = CountTableOfContentsPasses(converter);
            var document  = new PdfDocumentOptions();
            var chapter   = PdfObjectOptions.Page(CreateChapterSource(1, headings, headings < 1000));
            var toc       = PdfObjectOptions.TableOfContents(new TableOfContentsOptions { Title = TOCTITLE });
            document.Objects.Add(tocFirst ? toc : chapter);
            document.Objects.Add(tocFirst ? chapter : toc);
            converter.OutlineCreated += (sender, e) => outlines.Enqueue(e.Outline);
            var stopwatch = Stopwatch.StartNew();

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            stopwatch.Stop();
            var tocItem  = outlines.Single().Items[tocFirst ? 0 : 1];
            var tocPages = tocFirst ? outlines.Single().Items[1].PageNumber - tocItem.PageNumber : CountPages(pdf) + 1 - tocItem.PageNumber;
            Console.WriteLine("Headings {0}, table of contents first {1}: {2} pages, {3} passes, {4} ms", headings, tocFirst, tocPages,
                passes.Count, stopwatch.ElapsedMilliseconds);
            Assert.IsGreaterThanOrEqualTo(minimumPages, (int)tocPages);
            Assert.AreEqual(expectedPasses, passes.Count);
            AssertTableOfContentsNumbers(pdf, document, GetChapterTokens(1, headings).Concat(new[] { TOCTITLE }).ToArray(), 1);
        }

        /// <summary>
        /// With a table of contents before and one after the content, each lists the other and itself, with the right numbers
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TwoTablesOfContents_EachListsBothWithNumbers()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.TableOfContents(new TableOfContentsOptions { Title = "FirstToc" }));
            document.Objects.Add(PdfObjectOptions.Page(CreateChapterSource(1, 60, true)));
            document.Objects.Add(PdfObjectOptions.TableOfContents(new TableOfContentsOptions { Title = "LastToc" }));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            AssertTableOfContentsNumbers(pdf, document, GetChapterTokens(1, 60).Concat(new[] { "FirstToc", "LastToc" }).ToArray(), 2);
        }

        /// <summary>
        /// The table of contents has its header and footer, with its title as section and as title, and the numbering of the
        /// document; the following object has its own sections
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TableOfContentsWithHeaderAndFooter_WritesVariables()
        {
            // Arrange
            var document = CreateBookDocument(1, 60);

            foreach (var pageObject in document.Objects)
            {
                pageObject.Header.Left  = "S:[section]";
                pageObject.Footer.Left  = "T:[title]";
                pageObject.Footer.Right = "P:[page]/[topage]";
            }

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: cover on page 1 without header, table of contents on pages 2 and 3, chapter from page 4
            var pageCount = CountPages(pdf);

            using (var reader = TestPdf.Open(pdf))
            {
                var pages = reader.GetPages()
                    .Select(page => string.Join(" ", page.GetWords().Select(word => word.Text)
                        .Where(text => text.StartsWith("S:") || text.StartsWith("T:") || text.StartsWith("P:"))))
                    .ToArray();

                Assert.AreEqual(string.Empty, pages[0]);
                Assert.AreEqual("S:" + TOCTITLE + " T:" + TOCTITLE + " P:2/" + pageCount, pages[1]);
                Assert.AreEqual("S:" + TOCTITLE + " T:" + TOCTITLE + " P:3/" + pageCount, pages[2]);
                Assert.AreEqual("S:Chapter1Title T:Chapter P:4/" + pageCount, pages[3]);
            }
        }

        /// <summary>
        /// A custom style sheet receives the outline with the page numbers and the parameters, and the relative resources of
        /// its HTML are loaded from its folder
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_CustomStyleSheet_UsesNumbersAndRelativeResources()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var options  = new TableOfContentsOptions { Title = TOCTITLE, StyleSheet = TestPdf.GetPagePath(OUTLINEFOLDER, "toc-custom.xsl") };
            document.Objects.Add(PdfObjectOptions.TableOfContents(options));
            document.Objects.Add(PdfObjectOptions.Page(CreateChapterSource(1, 3, true)));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            var text = GetWordText(pdf);
            Assert.Contains("Custom " + TOCTITLE + " links=true", text);
            Assert.Contains("Resource CssLoaded", text);
            Assert.Contains("Imported C1H0003 page 2", text);
            Assert.Contains("Imported " + TOCTITLE + " page 1", text);
        }

        /// <summary>
        /// The table of contents has a bookmark with its title on its first page, unless it is excluded from the outline
        /// </summary>
        /// <param name="includeInOutline">Inclusion of the table of contents in the outline</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ConvertAsync_TableOfContentsInOutline_HasBookmark(bool includeInOutline)
        {
            // Arrange
            var document = CreateBookDocument(1, 3);
            document.Objects[1].IncludeInOutline = includeInOutline;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            var bookmarks = TestPdf.ReadBookmarks(pdf);
            Assert.AreEqual("Chapter1Title", bookmarks[includeInOutline ? 1 : 0].Title);
            Assert.AreEqual(includeInOutline, bookmarks.Any(bookmark => bookmark.Title == TOCTITLE && bookmark.PageNumber == 2));
            Assert.AreEqual(includeInOutline ? 2 : 1, GetWordText(pdf).Split(' ').Count(word => word == TOCTITLE));
        }

        /// <summary>
        /// The default title of the table of contents follows the user interface culture of the caller
        /// </summary>
        /// <param name="cultureName">Name of the user interface culture</param>
        /// <param name="expected">Title expected</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("en-US", "Table of Contents")]
        [DataRow("it-IT", "Sommario")]
        public async Task ConvertAsync_DefaultTitle_FollowsCultureOfCaller(string cultureName, string expected)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var culture  = CultureInfo.CurrentUICulture;
            document.Objects.Add(PdfObjectOptions.TableOfContents());
            document.Objects.Add(PdfObjectOptions.Page(CreateChapterSource(1, 1, true)));
            byte[] pdf;

            // Act
            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(cultureName);
                pdf = await TestPdf.ConvertAsync(document);
            }
            finally
            {
                CultureInfo.CurrentUICulture = culture;
            }

            // Assert
            Assert.AreEqual(expected, TestPdf.ReadBookmarks(pdf)[0].Title);
        }

        /// <summary>
        /// The outline event comes after the phase of the tables of contents, which comes after the printing of the pages
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TableOfContents_PhaseBetweenPagesAndOutline()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var events    = new ConcurrentQueue<string>();
            var document  = CreateBookDocument(1, 3);
            converter.PhaseChanged   += (sender, e) => events.Enqueue(e.Phase.ToString());
            converter.OutlineCreated += (sender, e) => events.Enqueue(nameof(PdfConverter.OutlineCreated));

            // Act
            await converter.ConvertAsync(document);

            // Assert
            var order = events.ToList();
            Assert.AreEqual(order.IndexOf(nameof(ConversionPhase.PrintingPages)) + 1, order.IndexOf(nameof(ConversionPhase.PrintingTableOfContents)));
            Assert.AreEqual(order.IndexOf(nameof(ConversionPhase.PrintingTableOfContents)) + 1, order.IndexOf(nameof(PdfConverter.OutlineCreated)));
        }

        /// <summary>
        /// A table of contents whose number of pages changes at every pass is printed after five passes with a warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TableOfContentsNotStable_WarnsAfterFivePasses()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var passes    = CountTableOfContentsPasses(converter);
            var warnings  = CollectWarnings(converter);
            var debug     = CollectMessages(converter, MessageLevel.Debug);
            var document  = new PdfDocumentOptions();
            var options   = new TableOfContentsOptions { StyleSheet = TestPdf.GetPagePath(OUTLINEFOLDER, "toc-oscillating.xsl") };
            document.Objects.Add(PdfObjectOptions.TableOfContents(options));
            document.Objects.Add(PdfObjectOptions.Page(CreateChapterSource(1, 1, true)));

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert: the passes assume 1, 2, 1, 2 and 1 pages and print the other number; the last print has two pages
            var changes = Enumerable.Range(0, 5)
                .Select(pass => string.Format(CultureInfo.CurrentCulture, Messages.TocPagesChanged, 1, 1 + pass % 2, 2 - pass % 2))
                .ToArray();
            Assert.AreEqual(5, passes.Count);
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.TocNotStable, 5), warnings.Single());
            CollectionAssert.AreEqual(changes, debug.Where(message => changes.Contains(message)).ToArray());
            Assert.AreEqual(3, CountPages(pdf));
        }

        /// <summary>
        /// An invalid style sheet stops the conversion before any phase, with a load error
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_InvalidStyleSheet_FailsBeforeLoading()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var phases    = new ConcurrentQueue<ConversionPhase>();
            var document  = new PdfDocumentOptions();
            var options   = new TableOfContentsOptions { StyleSheet = TestPdf.GetPagePath(OUTLINEFOLDER, "toc-invalid.xsl") };
            document.Objects.Add(PdfObjectOptions.Page(CreateChapterSource(1, 1, true)));
            document.Objects.Add(PdfObjectOptions.TableOfContents(options));
            converter.PhaseChanged += (sender, e) => phases.Enqueue(e.Phase);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.Contains("toc-invalid.xsl", exception.Message);
            Assert.IsEmpty(phases);
        }

        /// <summary>
        /// When every page is skipped because of a load error, a table of contents is not printed alone
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_PagesSkippedWithTableOfContents_ThrowsNoPageToPrint()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var missing  = PdfObjectOptions.Page(HtmlSource.FromFile(TestPdf.GetPagePath(OUTLINEFOLDER, "missing.html")));
            missing.Load.ErrorHandling = LoadErrorHandling.Skip;
            document.Objects.Add(PdfObjectOptions.TableOfContents());
            document.Objects.Add(missing);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => TestPdf.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.NoPageToPrint, exception.Error);
        }

        /// <summary>
        /// A table of contents skipped because of a load error is removed from the loaded and printed objects, and the links to
        /// the objects after it point to their new position; the generated HTML of a table of contents is served from memory,
        /// so the case is checked without the browser
        /// </summary>
        [TestMethod]
        public void RemoveSkippedTablesOfContents_SkippedTableOfContents_RemovesItAndMovesLinks()
        {
            // Arrange: page, skipped table of contents, page linked by the first one
            var first    = PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com/first.html"));
            var toc      = PdfObjectOptions.TableOfContents();
            var last     = PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com/last.html"));
            var links    = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { "https://example.com/first.html" }, new[] { "https://example.com/last.html#end" }),
                new ScannedObject(Array.Empty<string>(), Array.Empty<string>()),
                new ScannedObject(new[] { "https://example.com/last.html" }, Array.Empty<string>()),
            });
            var loaded   = new List<LoadedObject>
            {
                new(first, null, new Margins()), new(toc, null, new Margins()), new(last, null, new Margins()),
            };
            var printed  = new List<PrintedObject?> { CreatePrintedObject(first, links[0]), null, CreatePrintedObject(last, links[2]) };

            // Act
            PdfConverter.RemoveSkippedTablesOfContents(loaded, printed);

            // Assert
            CollectionAssert.AreEqual(new[] { first, last }, loaded.Select(loadedObject => loadedObject.Options).ToArray());
            CollectionAssert.AreEqual(new[] { first, last }, printed.Select(printedObject => printedObject!.Options).ToArray());
            Assert.IsTrue(printed[0]!.Links.TryGetTarget("https://example.com/last.html#end", out var target));
            Assert.AreEqual(1, target.ObjectIndex);
        }

        #endregion

        #region Links of the table of contents

        /// <summary>
        /// Each entry of the table of contents is a link to the position of its heading in the same copy, with the view of the
        /// links between objects; the entry of the table of contents leads to its first page (V9)
        /// </summary>
        /// <param name="copies">Number of copies</param>
        /// <param name="collate">Collation of the copies</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(1, true)]
        [DataRow(2, true)]
        [DataRow(2, false)]
        public async Task ConvertAsync_TableOfContentsLinks_LeadToHeadingsInSameCopy(int copies, bool collate)
        {
            // Arrange
            var document = CreateBookDocument(2, 20);
            var tokens   = GetBookTokens(2, 20);
            document.Copies  = copies;
            document.Collate = collate;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var reader = TestPdf.Open(pdf))
            {
                for (var copy = 0; copy < copies; copy++)
                {
                    var (headingPages, entries) = FindHeadingsAndEntries(reader, document, copy, tokens);
                    var entryPages              = entries.Select(entry => entry.PageNumber).Distinct().ToList();

                    Assert.HasCount(tokens.Length, entries);
                    Assert.AreEqual(entries.Count, entryPages.Sum(pageNumber => reader.GetPage(pageNumber).GetAnnotations().Count()));

                    foreach (var (pageNumber, word) in entries)
                    {
                        var annotation = FindLinkCovering(reader.GetPage(pageNumber), word);

                        if (word.Text == TOCTITLE)
                        {
                            AssertStartDestination(reader, annotation, headingPages[TOCTITLE]);
                        }
                        else
                        {
                            AssertHeadingDestination(reader, annotation, headingPages[word.Text], word.Text);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Each heading of an object with links back has a link to its entry in the first table of contents of the same copy,
        /// from the start of its text to the right margin
        /// </summary>
        /// <param name="collate">Collation of the two copies</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ConvertAsync_BackLinks_LeadToEntriesOfFirstTableOfContents(bool collate)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var chapter  = PdfObjectOptions.Page(CreateChapterSource(1, 20, true));
            var tokens   = GetChapterTokens(1, 20).ToArray();
            chapter.TableOfContentsBackLinks = true;
            document.Objects.Add(PdfObjectOptions.TableOfContents(new TableOfContentsOptions { Title = "FirstToc" }));
            document.Objects.Add(chapter);
            document.Objects.Add(PdfObjectOptions.TableOfContents(new TableOfContentsOptions { Title = "LastToc" }));
            document.Copies  = 2;
            document.Collate = collate;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            var rightMargin = document.Margins.Right.ToPoints();

            using (var reader = TestPdf.Open(pdf))
            {
                for (var copy = 0; copy < document.Copies; copy++)
                {
                    var (headingPages, entries) = FindHeadingsAndEntries(reader, document, copy, tokens);

                    // The entries of the first table of contents come first in the copy
                    var firstEntryPages = entries.GroupBy(entry => entry.Word.Text).ToDictionary(group => group.Key, group => group.First().PageNumber);

                    foreach (var token in tokens)
                    {
                        var page       = reader.GetPage(headingPages[token]);
                        var word       = TestPdf.FindWord(page, token);
                        var annotation = FindLinkCovering(page, word);

                        Assert.AreEqual(word.BoundingBox.Left, annotation.Rectangle.Left, 1, token);
                        Assert.AreEqual(page.Width - rightMargin, annotation.Rectangle.Right, ORDINATETOLERANCE, token);
                        AssertMarkerDestination(reader, annotation, firstEntryPages[token], token);
                    }
                }
            }
        }

        /// <summary>
        /// The area of a link back covers the lines of the first text of its heading: all the lines of a heading that wraps,
        /// only the first line when the heading has markup after its first text, from the start of a centered heading, also
        /// with a zoom and at the top of a page (V8)
        /// </summary>
        /// <param name="zoom">Zoom of the page</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(1.0)]
        [DataRow(1.5)]
        public async Task ConvertAsync_BackLinkRectangles_CoverLinesOfHeadingText(double zoom)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var chapter  = PdfObjectOptions.Page(CreateHeadingsSource("Chapter",
                "<h1>Alpha</h1><p>Text</p>"
                + "<h2 style=\"width: 200px\">Bravo long heading that wraps on more lines</h2>"
                + "<h2 style=\"width: 300px\">Charlie <em>inner</em> markup that wraps on more lines</h2>"
                + "<h2 style=\"text-align: center\">Delta</h2>"
                + "<h2 style=\"break-before: page\">Echo</h2>"));
            chapter.TableOfContentsBackLinks = true;
            chapter.Web.Zoom                 = zoom;
            document.Objects.Add(PdfObjectOptions.TableOfContents(new TableOfContentsOptions { Title = TOCTITLE }));
            document.Objects.Add(chapter);

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: table of contents on page 1, chapter on pages 2 and 3
            using (var reader = TestPdf.Open(pdf))
            {
                var page    = reader.GetPage(2);
                var words   = page.GetWords().ToList();
                var alpha   = FindLinkCovering(page, TestPdf.FindWord(page, "Alpha")).Rectangle;
                var bravo   = FindLinkCovering(page, TestPdf.FindWord(page, "Bravo")).Rectangle;
                var charlie = FindLinkCovering(page, TestPdf.FindWord(page, "Charlie")).Rectangle;
                var delta   = FindLinkCovering(page, TestPdf.FindWord(page, "Delta")).Rectangle;
                var echo    = TestPdf.FindWord(reader.GetPage(3), "Echo");

                // Last line of the heading Bravo, first and second line of the heading Charlie: both headings end with the
                // words "wraps on more lines"
                var bravoLast     = words.First(word => word.Text == "lines").BoundingBox.Bottom;
                var charlieFirst  = TestPdf.FindWord(page, "Charlie").BoundingBox;
                var charlieSecond = words.Last(word => word.Text == "wraps").BoundingBox.Top;

                Assert.AreEqual(TestPdf.FindWord(page, "Alpha").BoundingBox.Left, alpha.Left, 1);
                Assert.IsLessThanOrEqualTo(bravoLast, bravo.Bottom, "All the lines of Bravo");
                Assert.IsGreaterThanOrEqualTo(charlieFirst.Top, charlie.Top);
                Assert.IsLessThanOrEqualTo(charlieFirst.Bottom, charlie.Bottom);
                Assert.IsGreaterThan(charlieSecond, charlie.Bottom, "Only the first line of Charlie");
                Assert.AreEqual(TestPdf.FindWord(page, "Delta").BoundingBox.Left, delta.Left, 1);
                Assert.IsGreaterThan(page.Width / 3, delta.Left, "Delta is centered");
                Assert.IsTrue(reader.GetPage(3).GetAnnotations().Any(annotation => Covers(annotation.Rectangle, echo.BoundingBox)));
            }
        }

        /// <summary>
        /// Without internal links in the table of contents its entries are not links, while the links back of the headings
        /// stay
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TableOfContentsWithoutInternalLinks_KeepsOnlyBackLinks()
        {
            // Arrange
            var document = CreateBookDocument(1, 3);
            document.Objects[1].InternalLinks            = false;
            document.Objects[2].TableOfContentsBackLinks = true;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: cover on page 1, table of contents on page 2, chapter on page 3
            using (var reader = TestPdf.Open(pdf))
            {
                Assert.IsEmpty(reader.GetPage(2).GetAnnotations());
                Assert.HasCount(4, reader.GetPage(3).GetAnnotations());
            }
        }

        /// <summary>
        /// The document with the links of the table of contents and the links back, copies, grayscale and compression passes
        /// the checks of qpdf; inconclusive without qpdf
        /// </summary>
        /// <param name="compression">Compression of the document</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ConvertAsync_TableOfContentsLinksWithCopiesAndGrayscale_PassesQpdfCheck(bool compression)
        {
            // Arrange
            var document = CreateBookDocument(2, 10);
            document.Objects[2].TableOfContentsBackLinks = true;
            document.Copies      = 2;
            document.Grayscale   = true;
            document.Compression = compression;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            var check = Qpdf.Check(pdf);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        /// <summary>
        /// The positions of the entries come from the markers after those of the destinations of headers and footers; an entry
        /// not found or without annotation has no position
        /// </summary>
        [TestMethod]
        public void GetEntryPositions_Markers_ReturnsPositionsOfFoundEntries()
        {
            // Arrange: one destination of the footer, then the entries 3, 7 (not found) and 9 (not printed)
            var resolutions = new[] { FragmentResolution.Marked, FragmentResolution.Marked, FragmentResolution.Missing, FragmentResolution.Marked };
            var position    = new MarkerPosition(1, 10, 20, 11, 40);
            var markers     = new Dictionary<int, MarkerPosition> { [0] = new MarkerPosition(0, 0, 0, 1, 1), [1] = position };

            // Act
            var result = PdfConverter.GetEntryPositions(new[] { 3, 7, 9 }, 1, resolutions, markers);

            // Assert
            Assert.HasCount(1, result);
            Assert.AreSame(position, result[3]);
        }

        #endregion

        #region Helper methods of the table of contents

        /// <summary>
        /// Creates a printed object of one page without PDF, for the tests that do not compose it
        /// </summary>
        /// <param name="options">Options of the object</param>
        /// <param name="links">Links of the object</param>
        /// <returns>Printed object</returns>
        private static PrintedObject CreatePrintedObject(PdfObjectOptions options, ObjectLinks links)
            => new(Array.Empty<byte>(), new PrintedSummary(1, string.Empty, new Dictionary<int, MarkerPosition>()), options,
                new Margins(), links, new MarkerInsertion(Array.Empty<FragmentResolution>(), Array.Empty<OutlineHeading>()));

        /// <summary>
        /// Creates a book: a cover of one page, a table of contents titled <see cref="TOCTITLE"/> and the chapters
        /// </summary>
        /// <param name="chapters">Number of chapters</param>
        /// <param name="headings">Number of headings of each chapter</param>
        /// <returns>Document</returns>
        private static PdfDocumentOptions CreateBookDocument(int chapters, int headings)
        {
            var result = new PdfDocumentOptions();

            result.Objects.Add(PdfObjectOptions.Cover(CreateHeadingsSource("Cover", "<h1>Cover</h1>")));
            result.Objects.Add(PdfObjectOptions.TableOfContents(new TableOfContentsOptions { Title = TOCTITLE }));

            for (var chapter = 1; chapter <= chapters; chapter++)
            {
                result.Objects.Add(PdfObjectOptions.Page(CreateChapterSource(chapter, headings, true)));
            }

            return result;
        }

        /// <summary>
        /// Creates a chapter titled "Chapter": a heading <c>h1</c> <c>Chapter&lt;n&gt;Title</c> followed by headings <c>h2</c>
        /// <c>C&lt;n&gt;H&lt;i&gt;</c>, with or without a paragraph after each one
        /// </summary>
        /// <param name="chapter">Number of the chapter</param>
        /// <param name="headings">Number of headings <c>h2</c></param>
        /// <param name="paragraphs">True to add a paragraph after each heading, which spreads the headings on more pages</param>
        /// <returns>Origin of the chapter</returns>
        private static HtmlSource CreateChapterSource(int chapter, int headings, bool paragraphs)
        {
            var body = new StringBuilder("<h1>Chapter" + chapter + "Title</h1>");

            foreach (var token in GetChapterTokens(chapter, headings).Skip(1))
            {
                body.Append("<h2>").Append(token).Append("</h2>");

                if (paragraphs)
                {
                    body.Append("<p style=\"height: 150px\">Text</p>");
                }
            }

            return CreateHeadingsSource("Chapter", body.ToString());
        }

        /// <summary>
        /// Gets the texts of the headings of a chapter (<see cref="CreateChapterSource"/>)
        /// </summary>
        /// <param name="chapter">Number of the chapter</param>
        /// <param name="headings">Number of headings <c>h2</c></param>
        /// <returns>Title of the chapter followed by the headings, in order</returns>
        private static IEnumerable<string> GetChapterTokens(int chapter, int headings)
            => new[] { "Chapter" + chapter + "Title" }
                .Concat(Enumerable.Range(1, headings).Select(index => "C" + chapter + "H" + index.ToString("0000", CultureInfo.InvariantCulture)));

        /// <summary>
        /// Gets the texts of the headings of a book (<see cref="CreateBookDocument"/>), title of the table of contents included
        /// </summary>
        /// <param name="chapters">Number of chapters</param>
        /// <param name="headings">Number of headings of each chapter</param>
        /// <returns>Texts of the headings</returns>
        private static string[] GetBookTokens(int chapters, int headings)
            => Enumerable.Range(1, chapters).SelectMany(chapter => GetChapterTokens(chapter, headings)).Concat(new[] { TOCTITLE }).ToArray();

        /// <summary>
        /// Counts the passes of the tables of contents of a conversion: the phase starts each pass with no table of contents
        /// completed
        /// </summary>
        /// <param name="converter">Converter</param>
        /// <returns>Queue with an element for each pass</returns>
        private static ConcurrentQueue<int> CountTableOfContentsPasses(PdfConverter converter)
        {
            var result = new ConcurrentQueue<int>();

            converter.ProgressChanged += (sender, e) =>
            {
                if (e.Phase == ConversionPhase.PrintingTableOfContents && e.CompletedObjects == 0)
                {
                    result.Enqueue(e.TotalObjects);
                }
            };

            return result;
        }

        /// <summary>
        /// Checks the page numbers of the entries of the tables of contents: an occurrence of a heading followed on its line by
        /// a number is an entry, the other one is the heading; the number of every entry, in every copy, is the number of the
        /// page of the heading in its copy, with the page offset
        /// </summary>
        /// <param name="pdf">Composed PDF</param>
        /// <param name="document">Options of the document: copies, collation and page offset</param>
        /// <param name="tokens">Texts of the headings, single words</param>
        /// <param name="tablesOfContents">Number of tables of contents of a copy, in which each heading is an entry</param>
        /// <returns>Page number of each heading</returns>
        private static Dictionary<string, long> AssertTableOfContentsNumbers(byte[] pdf, PdfDocumentOptions document,
            IReadOnlyCollection<string> tokens, int tablesOfContents)
        {
            var headingPages = tokens.ToDictionary(token => token, token => new HashSet<int>());
            var entries      = tokens.ToDictionary(token => token, token => new List<long>());

            using (var reader = TestPdf.Open(pdf))
            {
                var copyLength = reader.NumberOfPages / document.Copies;

                foreach (var page in reader.GetPages())
                {
                    var pageIndex = document.Collate ? (page.Number - 1) % copyLength : (page.Number - 1) / document.Copies;
                    var words     = page.GetWords().ToList();

                    foreach (var word in words.Where(word => headingPages.ContainsKey(word.Text)))
                    {
                        var number = FindNumberAfter(words, word);

                        if (number.HasValue)
                        {
                            entries[word.Text].Add(number.Value);
                        }
                        else
                        {
                            headingPages[word.Text].Add(pageIndex);
                        }
                    }
                }
            }

            var result = new Dictionary<string, long>();

            foreach (var token in tokens)
            {
                Assert.HasCount(1, headingPages[token], token);
                result[token] = headingPages[token].Single() + 1L + document.PageOffset;
                Assert.HasCount(tablesOfContents * document.Copies, entries[token], token);
                Assert.IsTrue(entries[token].All(number => number == result[token]),
                    token + ": " + result[token] + " expected, " + string.Join(", ", entries[token]) + " found");
            }

            return result;
        }

        /// <summary>
        /// Finds the headings and the entries of the tables of contents in a copy of a document: an occurrence of a heading
        /// followed on its line by a number is an entry, the other one is the heading
        /// </summary>
        /// <param name="reader">Composed PDF</param>
        /// <param name="document">Options of the document: copies and collation</param>
        /// <param name="copy">Copy, from 0</param>
        /// <param name="tokens">Texts of the headings, single words</param>
        /// <returns>Number of the page of each heading, and page and word of each entry in the order of the pages of the copy</returns>
        private static (Dictionary<string, int> HeadingPages, List<(int PageNumber, Word Word)> Entries) FindHeadingsAndEntries(
            PigDocument reader, PdfDocumentOptions document, int copy, IReadOnlyCollection<string> tokens)
        {
            var headingPages = new Dictionary<string, int>();
            var entries      = new List<(int PageNumber, Word Word)>();
            var copyLength   = reader.NumberOfPages / document.Copies;

            for (var pageIndex = 0; pageIndex < copyLength; pageIndex++)
            {
                var pageNumber = GetCopyPageNumber(document, copyLength, copy, pageIndex);
                var words      = reader.GetPage(pageNumber).GetWords().ToList();

                foreach (var word in words.Where(word => tokens.Contains(word.Text)))
                {
                    if (FindNumberAfter(words, word).HasValue)
                    {
                        entries.Add((pageNumber, word));
                    }
                    else
                    {
                        headingPages[word.Text] = pageNumber;
                    }
                }
            }

            return (headingPages, entries);
        }

        /// <summary>
        /// Checks that a link points to the position of the marker of a heading: the page of the heading and an ordinate at the
        /// top of its line, raised by the default top margin; the line of a large heading rises more above its glyphs than
        /// the line of a text (<see cref="AssertMarkerDestination"/>)
        /// </summary>
        /// <param name="document">Composed PDF</param>
        /// <param name="annotation">Link annotation</param>
        /// <param name="expectedPage">Number of the page of the heading</param>
        /// <param name="token">Text of the heading</param>
        private static void AssertHeadingDestination(PigDocument document, Annotation annotation, int expectedPage, string token)
        {
            var topMargin = new PdfDocumentOptions().Margins.Top.ToPoints();

            AssertDestination(document, annotation, expectedPage, token, topMargin, topMargin + HEADINGMARKERTOLERANCE);
        }

        /// <summary>
        /// Finds the only link of a page whose area covers a word
        /// </summary>
        /// <param name="page">Page of the PDF</param>
        /// <param name="word">Word of the page</param>
        /// <returns>Link annotation</returns>
        private static Annotation FindLinkCovering(Page page, Word word)
            => page.GetAnnotations().Single(annotation => Covers(annotation.Rectangle, word.BoundingBox));

        /// <summary>
        /// Tells whether an area covers the center of a box
        /// </summary>
        /// <param name="area">Area of a link</param>
        /// <param name="box">Bounding box of a word</param>
        /// <returns>True if the center of the box is in the area</returns>
        private static bool Covers(UglyToad.PdfPig.Core.PdfRectangle area, UglyToad.PdfPig.Core.PdfRectangle box)
            => area.Left <= box.Centroid.X && box.Centroid.X <= area.Right && area.Bottom <= box.Centroid.Y && box.Centroid.Y <= area.Top;

        /// <summary>
        /// Gets the words of all the pages of a PDF
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Words, in order, separated by spaces</returns>
        private static string GetWordText(byte[] pdf)
        {
            string result;

            using (var reader = TestPdf.Open(pdf))
            {
                result = string.Join(" ", reader.GetPages().SelectMany(page => page.GetWords()).Select(word => word.Text));
            }

            return result;
        }

        /// <summary>
        /// Finds the number written at the end of the line of a word, on the same baseline
        /// </summary>
        /// <param name="words">Words of the page</param>
        /// <param name="word">Word of the line</param>
        /// <returns>Number of the last word of the line after the word; null if there is no word after it or it is not a
        /// number</returns>
        private static long? FindNumberAfter(IReadOnlyList<Word> words, Word word)
        {
            long? result   = null;
            var   baseline = word.Letters[0].StartBaseLine.Y;
            var   last     = words
                .Where(other => other.BoundingBox.Left > word.BoundingBox.Right
                    && Math.Abs(other.Letters[0].StartBaseLine.Y - baseline) < BASELINETOLERANCE)
                .OrderBy(other => other.BoundingBox.Left)
                .LastOrDefault();

            if (last != null && long.TryParse(last.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
            {
                result = number;
            }

            return result;
        }

        #endregion

        #endregion
    }
}
