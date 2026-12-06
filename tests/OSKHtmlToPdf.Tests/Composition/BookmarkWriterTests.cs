using System;
using System.Collections.Generic;
using System.Linq;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Tests.TestSupport;
using PdfSharp.Drawing;
using PdfRectangle = PdfSharp.Pdf.PdfRectangle;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Composition
{
    /// <summary>
    /// Tests of the bookmarks of the composed document on synthetic PDFs with markers: titles, nesting, pages and ordinates,
    /// depth, covers, copies and validity
    /// </summary>
    [TestClass]
    public class BookmarkWriterTests
    {
        #region Constants

        /// <summary>
        /// Ordinates of the top edges of the markers of the headings, in points from the bottom of the page
        /// </summary>
        private const double CHAPTERTOP = 720;
        private const double SECTIONTOP = 600;
        private const double DETAILTOP  = 500;

        /// <summary>
        /// Height of the page of the synthetic PDFs (A4), in points
        /// </summary>
        private const double PAGETOP = 842;

        /// <summary>
        /// Distance allowed between two ordinates that must coincide, in points
        /// </summary>
        private const double DELTA = 0.01;

        #endregion

        #region Methods

        /// <summary>
        /// The headings become nested bookmarks with their titles, the page of their marker and the top of the marker raised by
        /// the top margin of the object; the entry of the object is not a bookmark
        /// </summary>
        [TestMethod]
        public void Compose_Headings_WritesNestedBookmarksAtMarkers()
        {
            // Arrange
            var objects   = new[] { CreateChapter(0) };
            var topMargin = objects[0].Margins.Top.ToPoints();

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            var bookmarks = TestPdf.ReadBookmarks(result);
            Assert.AreEqual("Chapter1,Section2,Detail3", Describe(bookmarks));
            CollectionAssert.AreEqual(new[] { 1, 2, 2 }, bookmarks.Select(bookmark => bookmark.PageNumber).ToList());
            Assert.AreEqual(CHAPTERTOP + topMargin, bookmarks[0].Top, DELTA);
            Assert.AreEqual(SECTIONTOP + topMargin, bookmarks[1].Top, DELTA);
            Assert.AreEqual(DETAILTOP + topMargin, bookmarks[2].Top, DELTA);
        }

        /// <summary>
        /// The ordinate of a bookmark stops at the top of the page, like the destinations of the links between objects
        /// </summary>
        [TestMethod]
        public void Compose_LargeTopMargin_StopsAtTopOfPage()
        {
            // Arrange
            var margins = new Margins(new Length(200, LengthUnit.Point));
            var objects = new[] { CreateChapter(0, margins: margins) };

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            var bookmarks = TestPdf.ReadBookmarks(result);
            Assert.AreEqual(PAGETOP, bookmarks[0].Top, DELTA);
            Assert.AreEqual(SECTIONTOP + 200, bookmarks[1].Top, DELTA);
        }

        /// <summary>
        /// The depth limits the levels of the bookmarks; with depth 0 or without bookmarks the document has none
        /// </summary>
        [TestMethod]
        [DataRow(true, 2, "Chapter1,Section2")]
        [DataRow(true, 1, "Chapter1")]
        [DataRow(true, 0, "")]
        [DataRow(false, 4, "")]
        public void Compose_OutlineOptions_LimitBookmarks(bool outline, int depth, string expected)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Outline      = outline;
            document.OutlineDepth = depth;

            // Act
            var result = PdfComposer.Compose(new[] { CreateChapter(0) }, document, IgnoreMessage);

            // Assert
            Assert.AreEqual(expected, Describe(TestPdf.ReadBookmarks(result)));
        }

        /// <summary>
        /// A cover and an object excluded from the outline have no bookmarks, but their pages count; the first levels of the
        /// objects follow one another
        /// </summary>
        [TestMethod]
        public void Compose_CoverAndExcludedObject_HaveNoBookmarks()
        {
            // Arrange
            var excluded = PdfObjectOptions.Page(HtmlSource.FromHtml("<h1>X</h1>"));
            excluded.IncludeInOutline = false;
            var objects  = new[]
            {
                CreateChapter(0, PdfObjectOptions.Cover(HtmlSource.FromHtml("<h1>X</h1>"))),
                CreateChapter(1),
                CreateChapter(2, excluded),
                CreateChapter(3),
            };

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            var bookmarks = TestPdf.ReadBookmarks(result);
            Assert.AreEqual("Chapter1,Section2,Detail3,Chapter1,Section2,Detail3", Describe(bookmarks));
            CollectionAssert.AreEqual(new[] { 3, 4, 4, 7, 8, 8 }, bookmarks.Select(bookmark => bookmark.PageNumber).ToList());
        }

        /// <summary>
        /// With more copies the bookmarks lead to the first copy, with and without collation
        /// </summary>
        [TestMethod]
        [DataRow(true, new[] { 1, 2, 2 })]
        [DataRow(false, new[] { 1, 3, 3 })]
        public void Compose_Copies_BookmarksLeadToFirstCopy(bool collate, int[] expectedPages)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Copies  = 2;
            document.Collate = collate;

            // Act
            var result = PdfComposer.Compose(new[] { CreateChapter(0) }, document, IgnoreMessage);

            // Assert
            var bookmarks = TestPdf.ReadBookmarks(result);
            Assert.AreEqual("Chapter1,Section2,Detail3", Describe(bookmarks));
            CollectionAssert.AreEqual(expectedPages, bookmarks.Select(bookmark => bookmark.PageNumber).ToList());
        }

        /// <summary>
        /// A heading whose marker has no annotation (hidden) has no bookmark, and the following one keeps its level
        /// </summary>
        [TestMethod]
        public void Compose_HeadingWithoutAnnotation_HasNoBookmark()
        {
            // Arrange
            var headings = new[]
            {
                new OutlineHeading(1, "Chapter", 0), new OutlineHeading(2, "Hidden", 7), new OutlineHeading(2, "Section", 1),
            };
            var objects  = new[] { CreateChapter(0, headings: headings) };

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            Assert.AreEqual("Chapter1,Section2", Describe(TestPdf.ReadBookmarks(result)));
        }

        /// <summary>
        /// The document with bookmarks, copies, grayscale and compression passes the checks of qpdf; inconclusive without qpdf
        /// </summary>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Compose_BookmarksWithCopiesAndGrayscale_PassesQpdfCheck(bool compression)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Copies      = 2;
            document.Grayscale   = true;
            document.Compression = compression;

            // Act
            var result = PdfComposer.Compose(new[] { CreateChapter(0), CreateChapter(1) }, document, IgnoreMessage);

            // Assert
            var check = Qpdf.Check(result);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        #region Support

        /// <summary>
        /// Creates a printed chapter of two pages with three headings: Chapter (h1) on the first page, Section (h2) and Detail
        /// (h3) on the second
        /// </summary>
        /// <param name="objectIndex">Index of the object in the document, written in the URIs of the markers</param>
        /// <param name="options">Options of the object; null for a page</param>
        /// <param name="margins">Margins of the object; null for the default margins</param>
        /// <param name="headings">Headings of the object; null for the three headings</param>
        /// <returns>Printed object</returns>
        private static PrintedObject CreateChapter(int objectIndex, PdfObjectOptions? options = null, Margins? margins = null,
            IReadOnlyList<OutlineHeading>? headings = null)
        {
            byte[] pdf;

            using (var source = SyntheticPdf.CreateDocument("Chapter " + objectIndex, "PAGEA", "PAGEB"))
            {
                SyntheticPdf.AddUriLink(source, 0, ElementLocator.GetMarkerUri(objectIndex, 0), CreateMarkerRectangle(CHAPTERTOP));
                SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(objectIndex, 1), CreateMarkerRectangle(SECTIONTOP));
                SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(objectIndex, 2), CreateMarkerRectangle(DETAILTOP));
                pdf = SyntheticPdf.Save(source);
            }

            return TestPrintedObject.Create(pdf, objectIndex, options ?? PdfObjectOptions.Page(HtmlSource.FromHtml("<h1>P</h1>")),
                margins ?? new Margins(), new ObjectLinks(), Array.Empty<FragmentResolution>(),
                headings ?? new[] { new OutlineHeading(1, "Chapter", 0), new OutlineHeading(2, "Section", 1), new OutlineHeading(3, "Detail", 2) });
        }

        /// <summary>
        /// Creates the rectangle of a marker, 1 point wide and 20 points high
        /// </summary>
        /// <param name="top">Ordinate of the top edge</param>
        /// <returns>Rectangle of the marker</returns>
        private static PdfRectangle CreateMarkerRectangle(double top)
            => new(new XPoint(72, top - 20), new XPoint(73, top));

        /// <summary>
        /// Describes the bookmarks as title and level, separated by commas
        /// </summary>
        /// <param name="bookmarks">Bookmarks in depth-first order</param>
        /// <returns>Description, e.g. <c>Chapter1,Section2</c></returns>
        private static string Describe(List<(string Title, int Level, int PageNumber, double Top)> bookmarks)
            => string.Join(",", bookmarks.Select(bookmark => bookmark.Title + bookmark.Level));

        /// <summary>
        /// Ignores the messages of the composition
        /// </summary>
        /// <param name="level">Level of the message</param>
        /// <param name="message">Text of the message</param>
        private static void IgnoreMessage(MessageLevel level, string message)
        {
        }

        #endregion

        #endregion
    }
}
