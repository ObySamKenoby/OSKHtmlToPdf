using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Tests.TestSupport;
using UglyToad.PdfPig.Actions;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of the outline of the conversion: bookmarks compared with the outline of the browser, bookmarks of documents of
    /// more objects with copies, event with the outline and its XML
    /// </summary>
    public partial class PdfConverterTests
    {
        #region Constants

        /// <summary>
        /// Folder and test pages of the outline: the headings page prints on three pages, the link page links to its heading
        /// with id "target"
        /// </summary>
        private const string OUTLINEFOLDER    = "Outline";
        private const string HEADINGSFILE     = "headings.html";
        private const string OUTLINELINKFILE  = "link.html";
        private const string SECTIONSFILE     = "sections.html";
        private const int    HEADINGSPAGES    = 3;
        private const string HEADINGSTITLE    = "Outline headings";

        /// <summary>
        /// Distance allowed between the ordinate of a bookmark and the top of the first word of its heading, beyond the top
        /// margin, in points: the marker is at the top of the line box, which in the large fonts of the headings is higher above
        /// the glyphs than in the text
        /// </summary>
        private const double HEADINGTOLERANCE = 8;

        /// <summary>
        /// Shift allowed for the printed words between the printing with and without the markers of the headings, in points
        /// </summary>
        private const double WORDSHIFTTOLERANCE = 0.5;

        /// <summary>
        /// Namespace of the XML of the outline
        /// </summary>
        private const string OUTLINENAMESPACE = "http://wkhtmltopdf.org/outline";

        #endregion

        #region Methods

        #region Bookmarks

        /// <summary>
        /// The bookmarks of the headings page have the structure and the pages of the outline written by the browser
        /// (<c>generateDocumentOutline</c>) and the same texts apart from the white space, which the library reduces to single
        /// spaces (line breaks, images); hidden and empty headings are left out; each bookmark leads to the top of the line of
        /// its heading raised by the top margin; the result does not depend on the JavaScript of the page (V1, V3)
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ConvertAsync_Headings_BookmarksMatchOutlineOfBrowser(bool enableJavaScript)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var page     = PdfObjectOptions.Page(GetOutlineSource(HEADINGSFILE));
            page.Web.EnableJavaScript = enableJavaScript;
            document.Objects.Add(page);
            var browserOutline = TestPdf.ReadBookmarks(await PrintWithBrowserOutlineAsync(document, page));

            // Act
            var pdf = await new PdfConverter(TestBrowser.GetHost()).ConvertAsync(document);

            // Assert
            var bookmarks = TestPdf.ReadBookmarks(pdf);
            CollectionAssert.AreEqual(GetHeadingBookmarks(), bookmarks.Select(bookmark => bookmark.Title + "/" + bookmark.Level).ToArray());
            CollectionAssert.AreEqual(browserOutline.Select(bookmark => RemoveWhiteSpace(bookmark.Title) + "/" + bookmark.Level).ToArray(),
                bookmarks.Select(bookmark => RemoveWhiteSpace(bookmark.Title) + "/" + bookmark.Level).ToArray());
            CollectionAssert.AreEqual(browserOutline.Select(bookmark => bookmark.PageNumber).ToArray(),
                bookmarks.Select(bookmark => bookmark.PageNumber).ToArray());

            using (var result = TestPdf.Open(pdf))
            {
                var topMargin = document.Margins.Top.ToPoints();

                foreach (var bookmark in bookmarks)
                {
                    var word   = TestPdf.FindWord(result.GetPage(bookmark.PageNumber), bookmark.Title.Split(' ')[0]);
                    var offset = bookmark.Top - topMargin - word.BoundingBox.Top;

                    Assert.IsInRange(0, HEADINGTOLERANCE, offset, bookmark.Title);
                }
            }
        }

        /// <summary>
        /// A heading that is also the destination of a link between objects has a single marker: the link and the bookmark
        /// lead to the same page and ordinate
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HeadingDestinationOfLink_LinkAndBookmarkLeadToSameView()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.Page(GetOutlineSource(OUTLINELINKFILE)));
            document.Objects.Add(PdfObjectOptions.Page(GetOutlineSource(HEADINGSFILE)));

            // Act
            var pdf = await new PdfConverter(TestBrowser.GetHost()).ConvertAsync(document);

            // Assert
            var bookmark = TestPdf.ReadBookmarks(pdf).Single(item => item.Title == "Juliett target");

            using (var result = TestPdf.Open(pdf))
            {
                var destination = GetDestinations(result, 1).Single();

                Assert.AreEqual(bookmark.PageNumber, destination.PageNumber);
                Assert.AreEqual(bookmark.Top, destination.Coordinates.Top!.Value, ORDINATETOLERANCE);
            }
        }

        /// <summary>
        /// In a document with a cover, an object excluded from the outline and two copies without collation, the bookmarks are
        /// the first levels of the objects included, up to the depth, and lead to the first copy; the event gives the outline
        /// with all the levels, every object and the page numbers with the offset
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_MoreObjectsWithCopies_BookmarksToFirstCopyAndCompleteOutline()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var outlines  = new ConcurrentQueue<DocumentOutline>();
            var document  = CreateOutlineDocument();
            document.Copies       = 2;
            document.Collate      = false;
            document.OutlineDepth = 1;
            document.PageOffset   = -1;
            converter.OutlineCreated += (sender, e) => outlines.Enqueue(e.Outline);

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert: pages of one copy: cover 1, headings 2-4, excluded 5, last 6; each page repeated for the two copies
            var bookmarks = TestPdf.ReadBookmarks(pdf);
            CollectionAssert.AreEqual(new[] { "Alpha chapter", "Golf spaced out", "Lima last", "Zulu final" },
                bookmarks.Select(bookmark => bookmark.Title).ToArray());
            CollectionAssert.AreEqual(new[] { 3, 5, 7, 11 }, bookmarks.Select(bookmark => bookmark.PageNumber).ToArray());

            Assert.HasCount(1, outlines);
            var outline = outlines.Single();
            CollectionAssert.AreEqual(new[] { "Cover title", HEADINGSTITLE, "Excluded title", "Last title" },
                outline.Items.Select(item => item.Title).ToArray());
            CollectionAssert.AreEqual(new long[] { 0, 1, 4, 5 }, outline.Items.Select(item => item.PageNumber).ToArray());
            Assert.IsEmpty(outline.Items[0].Children);
            Assert.IsEmpty(outline.Items[2].Children);
            Assert.AreEqual("Juliett target", outline.Items[1].Children[1].Children[1].Title);
            Assert.AreEqual(2, outline.Items[1].Children[1].Children[1].PageNumber);
            Assert.AreEqual("Yankee section", outline.Items[3].Children[0].Children[0].Title);
        }

        /// <summary>
        /// The XML of the outline of the event has an item for each object and the headings nested, with the page numbers, the
        /// placeholder links and the identifiers in depth-first order
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_OutlineCreated_XmlHasItemsOfObjectsAndHeadings()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var xml       = new ConcurrentQueue<string>();
            var document  = CreateOutlineDocument();
            converter.OutlineCreated += (sender, e) => xml.Enqueue(e.Outline.ToXml());

            // Act
            await converter.ConvertAsync(document);

            // Assert
            var root  = XDocument.Parse(xml.Single()).Root!;
            var items = root.Elements(XName.Get("item", OUTLINENAMESPACE)).ToList();
            var all   = root.Descendants(XName.Get("item", OUTLINENAMESPACE)).ToList();
            Assert.HasCount(4, items);
            CollectionAssert.AreEqual(new[] { "1", "2", "5", "6" }, items.Select(item => (string?)item.Attribute("page")).ToArray());
            CollectionAssert.AreEqual(Enumerable.Range(0, all.Count).Select(OutlineXml.GetLink).ToArray(),
                all.Select(item => (string?)item.Attribute("link")).ToArray());
            CollectionAssert.AreEqual(Enumerable.Range(0, all.Count).Select(OutlineXml.GetBackLink).ToArray(),
                all.Select(item => (string?)item.Attribute("backLink")).ToArray());
            Assert.AreEqual("Zulu final", (string?)items[3].Elements().Single().Attribute("title"));
        }

        /// <summary>
        /// Without bookmarks the document has none, but the event gives the outline all the same
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_OutlineDisabled_NoBookmarksAndOutlineEvent()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var outlines  = new ConcurrentQueue<DocumentOutline>();
            var document  = new PdfDocumentOptions();
            document.Outline = false;
            document.Objects.Add(PdfObjectOptions.Page(GetOutlineSource(HEADINGSFILE)));
            converter.OutlineCreated += (sender, e) => outlines.Enqueue(e.Outline);

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            Assert.IsEmpty(TestPdf.ReadBookmarks(pdf));
            Assert.HasCount(3, outlines.Single().Items[0].Children);
        }

        /// <summary>
        /// The event comes after the printing of the pages and before the printing of headers and footers
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_OutlineCreated_RaisedBeforeHeadersAndFooters()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var events    = new ConcurrentQueue<string>();
            var document  = new PdfDocumentOptions();
            var page      = PdfObjectOptions.Page(GetOutlineSource(HEADINGSFILE));
            page.Footer.Center = "[page]";
            document.Objects.Add(page);
            converter.PhaseChanged   += (sender, e) => events.Enqueue(e.Phase.ToString());
            converter.OutlineCreated += (sender, e) => events.Enqueue(nameof(PdfConverter.OutlineCreated));

            // Act
            await converter.ConvertAsync(document);

            // Assert
            var order = events.ToList();
            Assert.AreEqual(order.IndexOf(nameof(ConversionPhase.PrintingPages)) + 1, order.IndexOf(nameof(PdfConverter.OutlineCreated)));
            Assert.AreEqual(order.IndexOf(nameof(PdfConverter.OutlineCreated)) + 1,
                order.IndexOf(nameof(ConversionPhase.PrintingHeadersAndFooters)));
        }

        /// <summary>
        /// The markers of the headings do not move the printed words and do not grow the composed PDF, without bookmarks
        /// (V4)
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HeadingMarkers_DoNotChangeWordsAndSize()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var marked    = new PdfDocumentOptions();
            var plain     = new PdfDocumentOptions();
            var plainPage = PdfObjectOptions.Page(GetOutlineSource(HEADINGSFILE));
            marked.Outline = false;
            plain.Outline  = false;
            plainPage.IncludeInOutline = false;
            marked.Objects.Add(PdfObjectOptions.Page(GetOutlineSource(HEADINGSFILE)));
            plain.Objects.Add(plainPage);

            // Act
            var markedPdf = await converter.ConvertAsync(marked);
            var plainPdf  = await converter.ConvertAsync(plain);

            // Assert
            var markedWords = GetWordPositions(markedPdf);
            var plainWords  = GetWordPositions(plainPdf);
            Assert.HasCount(plainWords.Count, markedWords);
            Assert.AreEqual(HEADINGSPAGES, CountPages(markedPdf));

            for (var index = 0; index < plainWords.Count; index++)
            {
                Assert.AreEqual(plainWords[index].Text, markedWords[index].Text);
                Assert.AreEqual(plainWords[index].PageNumber, markedWords[index].PageNumber, plainWords[index].Text);
                Assert.AreEqual(plainWords[index].Left, markedWords[index].Left, WORDSHIFTTOLERANCE, plainWords[index].Text);
                Assert.AreEqual(plainWords[index].Top, markedWords[index].Top, WORDSHIFTTOLERANCE, plainWords[index].Text);
            }

            Assert.IsLessThanOrEqualTo(plainPdf.Length * 1.01, markedPdf.Length);
        }

        #endregion

        #region Sections

        /// <summary>
        /// The section variables of text and HTML headers follow the levels of the tree: on each page the first entry of its
        /// level that starts on the page, otherwise the last one started before, the subsections only among the children of
        /// the section shown; the values are reset for each object and are the same in every copy (V5)
        /// </summary>
        /// <param name="copies">Number of collated copies</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(1)]
        [DataRow(2)]
        public async Task ConvertAsync_SectionVariables_WritesSectionsOfEachPage(int copies)
        {
            // Arrange
            var document = new PdfDocumentOptions { Copies = copies, Collate = true };
            document.Objects.Add(PdfObjectOptions.Page(GetOutlineSource(SECTIONSFILE)));
            document.Objects.Add(PdfObjectOptions.Page(CreateHeadingsSource("Second title",
                "<p>Before the heading.</p><h1 style=\"break-before: page\">Hotel</h1>")));

            foreach (var pageObject in document.Objects)
            {
                pageObject.Header.Left   = "S:[section]";
                pageObject.Header.Center = "U:[Subsection]";
                pageObject.Header.Right  = "V:[SUBSUBSECTION]";
                pageObject.Footer.Html   = HtmlSource.FromHtml("<!DOCTYPE html><html><body style=\"margin: 0; font: 12px sans-serif\">"
                    + "F:<span class=\"section\"></span>/<span class=\"subsection\"></span></body></html>");
            }

            var expected = new[]
            {
                "S: U: V: F:/", "S:Alpha U:Bravo V: F:Alpha/Bravo", "S:Alpha U:Charlie V:Delta F:Alpha/Charlie",
                "S:Echo U: V: F:Echo/", "S:Foxtrot U:Golf V: F:Foxtrot/Golf", "S: U: V: F:/", "S:Hotel U: V: F:Hotel/",
            };

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var reader = TestPdf.Open(pdf))
            {
                var pages = reader.GetPages()
                    .Select(page => string.Join(" ", page.GetWords().Select(word => word.Text)
                        .Where(text => text.StartsWith("S:") || text.StartsWith("U:") || text.StartsWith("V:") || text.StartsWith("F:"))))
                    .ToArray();

                CollectionAssert.AreEqual(Enumerable.Range(0, copies).SelectMany(copy => expected).ToArray(), pages);
            }
        }

        /// <summary>
        /// The section variable of a text header is measured with the longest title of its level, so a title that wraps on
        /// several lines of its column, on a page after the first, is printed whole without warnings, with the page number on
        /// its last line; a longer hidden heading is not measured and does not move the content (V5)
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_SectionVariableWithLongTitle_PrintsTitleWithoutClipping()
        {
            // Arrange
            var title      = "A chapter title long enough to wrap on several lines in a third of the strip of the header";
            var hidden     = title + " and even longer because it is hidden and must not be measured at all by the header";
            var converter  = new PdfConverter(TestBrowser.GetHost());
            var warnings   = new ConcurrentQueue<string>();
            var withHidden = CreateSectionDocument("<h1>Short</h1><h1 style=\"display: none\">" + hidden + "</h1>"
                + "<h1 style=\"break-before: page\">" + title + "</h1>");
            var plain      = CreateSectionDocument("<h1>Short</h1><h1 style=\"break-before: page\">" + title + "</h1>");
            converter.Message += (sender, e) =>
            {
                if (e.Level == MessageLevel.Warning)
                {
                    warnings.Enqueue(e.Message);
                }
            };

            // Act
            var pdf      = await converter.ConvertAsync(withHidden);
            var plainPdf = await converter.ConvertAsync(plain);

            // Assert: on the second page the title is written whole in the header and in the page
            Assert.IsEmpty(warnings, string.Join("\n", warnings));
            Assert.AreEqual(GetTokenTop(plainPdf, 1, "Short"), GetTokenTop(pdf, 1, "Short"), ORDINATETOLERANCE);

            using (var reader = TestPdf.Open(pdf))
            {
                var words    = reader.GetPage(2).GetWords().ToList();
                var lastWord = title.Split(' ').Last();
                var texts    = words.Select(word => word.Text).ToList();
                var number   = words.Single(word => word.Text == "2");
                var header   = words.Where(word => word.Text == lastWord).OrderByDescending(word => word.BoundingBox.Top).First();

                Assert.HasCount(2, texts.Where(text => text == lastWord).ToList(), string.Join(" ", texts));
                Assert.AreEqual(header.Letters[0].StartBaseLine.Y, number.Letters[0].StartBaseLine.Y, POSITIONTOLERANCE);
            }
        }

        #endregion

        #region Helper methods of the outline

        /// <summary>
        /// Creates the document of the tests of the outline: a cover with a heading, the headings page, a page with a heading
        /// excluded from the outline and a last page with two headings, each with a title
        /// </summary>
        /// <returns>Document</returns>
        private static PdfDocumentOptions CreateOutlineDocument()
        {
            var result   = new PdfDocumentOptions();
            var excluded = PdfObjectOptions.Page(CreateHeadingsSource("Excluded title", "<h1>Excluded heading</h1>"));
            excluded.IncludeInOutline = false;

            result.Objects.Add(PdfObjectOptions.Cover(CreateHeadingsSource("Cover title", "<h1>Cover heading</h1>")));
            result.Objects.Add(PdfObjectOptions.Page(GetOutlineSource(HEADINGSFILE)));
            result.Objects.Add(excluded);
            result.Objects.Add(PdfObjectOptions.Page(CreateHeadingsSource("Last title", "<h1>Zulu final</h1><h2>Yankee section</h2>")));

            return result;
        }

        /// <summary>
        /// Creates a document of a page in memory with a text header: the section on the left, the page number on the right
        /// </summary>
        /// <param name="body">HTML of the body of the page</param>
        /// <returns>Document</returns>
        private static PdfDocumentOptions CreateSectionDocument(string body)
        {
            var result     = new PdfDocumentOptions();
            var pageObject = PdfObjectOptions.Page(CreateHeadingsSource("Long sections", body));
            pageObject.Header.Left  = "[section]";
            pageObject.Header.Right = "[page]";
            result.Objects.Add(pageObject);

            return result;
        }

        /// <summary>
        /// Creates the origin of a page in memory with a title and a body
        /// </summary>
        /// <param name="title">Title of the page</param>
        /// <param name="body">HTML of the body</param>
        /// <returns>Origin of the page</returns>
        private static HtmlSource CreateHeadingsSource(string title, string body)
            => HtmlSource.FromHtml("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>" + title + "</title></head><body>"
                + body + "</body></html>");

        /// <summary>
        /// Returns the origin of a test page of the outline, as a local file
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Origin of the page</returns>
        private static HtmlSource GetOutlineSource(string fileName)
            => HtmlSource.FromFile(TestPdf.GetPagePath(OUTLINEFOLDER, fileName));

        /// <summary>
        /// Prints a page with the outline written by the browser (<c>generateDocumentOutline</c>), with the page size and the
        /// margins of the document
        /// </summary>
        /// <param name="document">Options of the document</param>
        /// <param name="page">Object of the page</param>
        /// <returns>PDF printed by the browser</returns>
        private static async Task<byte[]> PrintWithBrowserOutlineAsync(PdfDocumentOptions document, PdfObjectOptions page)
        {
            byte[] result;
            var    context = await TestBrowser.GetHost().CreateContextAsync();

            try
            {
                var loaded  = (await PageLoader.LoadAsync(context, document, page, null, (level, message) => { }, CancellationToken.None))!;
                var options = ObjectRenderer.CreatePdfOptions(document.GetPageWidth(), document.GetPageHeight(), document.Margins, page.Web);
                options.Outline = true;

                result = await loaded.PdfDataAsync(options);
            }
            finally
            {
                await context.CloseAsync();
            }

            return result;
        }

        /// <summary>
        /// Gets the bookmarks expected for the headings page: title and level, in depth-first order
        /// </summary>
        /// <returns>Title and level of each bookmark, separated by a slash</returns>
        private static string[] GetHeadingBookmarks()
            => new[]
            {
                "Alpha chapter/1", "Bravo skipped/2", "Charlie second line/2", "DELTA UPPER/2", "Echo visible/3", "Foxtrot image/4",
                "Golf spaced out/1", "Hotel deep/2", "India deepest/3", "Juliett target/2", "Lima last/1",
            };

        /// <summary>
        /// Gets the words of a PDF with their page and position
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Page number, text, left and top edges of each word, in order</returns>
        private static List<(int PageNumber, string Text, double Left, double Top)> GetWordPositions(byte[] pdf)
        {
            List<(int PageNumber, string Text, double Left, double Top)> result;

            using (var document = TestPdf.Open(pdf))
            {
                result = document.GetPages()
                    .SelectMany(page => page.GetWords().Select(word => (page.Number, word.Text, word.BoundingBox.Left, word.BoundingBox.Top)))
                    .ToList();
            }

            return result;
        }

        /// <summary>
        /// Removes the white space from a text
        /// </summary>
        /// <param name="text">Text</param>
        /// <returns>Text without white space</returns>
        private static string RemoveWhiteSpace(string text)
            => Regex.Replace(text, @"\s", string.Empty);

        #endregion

        #endregion
    }
}
