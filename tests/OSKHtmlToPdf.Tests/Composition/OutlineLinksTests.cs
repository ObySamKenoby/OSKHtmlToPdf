using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Tests.TestSupport;
using PdfSharp.Drawing;
using UglyToad.PdfPig.Actions;
using PdfRectangle = PdfSharp.Pdf.PdfRectangle;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Composition
{
    /// <summary>
    /// Tests of the links of the outline in the composed document on synthetic PDFs: links of the tables of contents to the
    /// headings and links back from the headings to the first table of contents, with copies, filters and validity
    /// </summary>
    /// <remarks>
    /// The documents of the tests have a table of contents of one page followed by a chapter of two pages; the identifiers of
    /// the entries are: 0 table of contents, 1 its title, 2 chapter, 3 Chapter (page 1), 4 Section and 5 Detail (page 2).
    /// </remarks>
    [TestClass]
    public class OutlineLinksTests
    {
        #region Constants

        /// <summary>
        /// Ordinates of the top edges of the markers of the headings of the chapter, in points from the bottom of the page
        /// </summary>
        private const double CHAPTERTOP = 720;
        private const double SECTIONTOP = 600;
        private const double DETAILTOP  = 500;

        /// <summary>
        /// Height of the markers of the headings, in points
        /// </summary>
        private const double MARKERHEIGHT = 20;

        /// <summary>
        /// Abscissa of the left edge of the markers of the headings, in points
        /// </summary>
        private const double MARKERLEFT = 72;

        /// <summary>
        /// Ordinates of the top edges of the entries Chapter and Section in the tables of contents
        /// </summary>
        private const double CHAPTERENTRYTOP = 700;
        private const double SECTIONENTRYTOP = 680;

        /// <summary>
        /// Identifiers of the entries of the outline of the documents of the tests
        /// </summary>
        private const int TOCTITLEID = 1;
        private const int CHAPTERID  = 3;
        private const int SECTIONID  = 4;
        private const int DETAILID   = 5;

        /// <summary>
        /// URI of a link to a web page, which stays unchanged
        /// </summary>
        private const string EXTERNALURI = "https://example.com/";

        /// <summary>
        /// Description of a link to a URI
        /// </summary>
        private const string URIDESCRIPTION = "URI";

        /// <summary>
        /// Distance allowed between two coordinates that must coincide, in points
        /// </summary>
        private const double DELTA = 0.01;

        #endregion

        #region Methods

        /// <summary>
        /// The links of the table of contents to the placeholder URLs become destinations to the headings in the same copy,
        /// with the view of the bookmarks; the entry without marker leads to the top of its object, a link to an unknown entry
        /// is removed and the external links stay
        /// </summary>
        /// <param name="collate">Collation of the copies</param>
        /// <param name="expected">Description of the links of the table of contents in each copy</param>
        [TestMethod]
        [DataRow(true, new[] { "2 C", "3 S", "1 T", URIDESCRIPTION, "5 C", "6 S", "4 T", URIDESCRIPTION })]
        [DataRow(false, new[] { "3 C", "5 S", "1 T", URIDESCRIPTION, "4 C", "6 S", "2 T", URIDESCRIPTION })]
        public void Compose_TableOfContentsLinks_LeadToEntriesInSameCopy(bool collate, string[] expected)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var objects  = new[] { CreateTableOfContents(0), CreateChapter(1) };
            document.Copies  = 2;
            document.Collate = collate;

            // Act
            var result = PdfComposer.Compose(objects, document, IgnoreMessage);

            // Assert
            var tocPages = collate ? new[] { 1, 4 } : new[] { 1, 2 };
            CollectionAssert.AreEqual(expected, tocPages.SelectMany(pageNumber => DescribeLinks(result, pageNumber, objects)).ToArray());
        }

        /// <summary>
        /// Without internal links in the table of contents its links to the entries are removed, the external links stay
        /// </summary>
        [TestMethod]
        public void Compose_TableOfContentsWithoutInternalLinks_RemovesEntryLinks()
        {
            // Arrange
            var objects = new[] { CreateTableOfContents(0), CreateChapter(1) };
            objects[0].Options.InternalLinks = false;

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            CollectionAssert.AreEqual(new[] { URIDESCRIPTION }, DescribeLinks(result, 1, objects));
        }

        /// <summary>
        /// The links of a page to the placeholder URLs are not rewritten: only the tables of contents have links to the entries
        /// </summary>
        [TestMethod]
        public void Compose_PlaceholderLinkInPage_StaysExternalLink()
        {
            // Arrange
            var objects = new[] { CreateTableOfContents(0), CreateChapter(1, OutlineXml.GetLink(CHAPTERID)) };

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            CollectionAssert.AreEqual(new[] { URIDESCRIPTION }, DescribeLinks(result, 2, objects));
        }

        /// <summary>
        /// Each heading with a printed entry gets a link back to it in the first table of contents: the area goes from the left
        /// edge of the marker of the heading to the right margin and is as high as the marker, the view is the one of the
        /// bookmarks on the marker of the entry; a heading without printed entry has no link back
        /// </summary>
        [TestMethod]
        public void Compose_BackLinks_LeadToEntriesOfFirstTableOfContents()
        {
            // Arrange
            var chapter = CreateChapter(1);
            var objects = new[] { CreateTableOfContents(0), chapter, CreateTableOfContents(2) };
            chapter.Options.TableOfContentsBackLinks = true;
            objects[2].EntryPositions = CreateEntryPositions(400);

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            var topMargin   = objects[0].Margins.Top.ToPoints();
            var rightMargin = chapter.Margins.Right.ToPoints();

            using (var reader = TestPdf.Open(result))
            {
                var firstPage  = reader.GetPage(2).GetAnnotations().ToList();
                var secondPage = reader.GetPage(3).GetAnnotations().ToList();
                var chapterBox = firstPage.Single().Rectangle;
                var chapterTo  = ((GoToAction)firstPage.Single().Action!).Destination;
                var sectionTo  = ((GoToAction)secondPage.Single().Action!).Destination;

                Assert.AreEqual(MARKERLEFT, chapterBox.Left, DELTA);
                Assert.AreEqual(reader.GetPage(2).Width - rightMargin, chapterBox.Right, DELTA);
                Assert.AreEqual(CHAPTERTOP - MARKERHEIGHT, chapterBox.Bottom, DELTA);
                Assert.AreEqual(CHAPTERTOP, chapterBox.Top, DELTA);
                Assert.AreEqual(1, chapterTo.PageNumber);
                Assert.AreEqual(CHAPTERENTRYTOP + topMargin, chapterTo.Coordinates.Top!.Value, DELTA);
                Assert.AreEqual(1, sectionTo.PageNumber);
                Assert.AreEqual(SECTIONENTRYTOP + topMargin, sectionTo.Coordinates.Top!.Value, DELTA);
            }
        }

        /// <summary>
        /// With more copies the links back lead to the first table of contents of the same copy
        /// </summary>
        /// <param name="collate">Collation of the copies</param>
        /// <param name="expected">Page of the link back of Chapter and page of its destination, in each copy</param>
        [TestMethod]
        [DataRow(true, new[] { "2>1", "5>4" })]
        [DataRow(false, new[] { "3>1", "4>2" })]
        public void Compose_BackLinksWithCopies_LeadToSameCopy(bool collate, string[] expected)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var objects  = new[] { CreateTableOfContents(0), CreateChapter(1) };
            objects[1].Options.TableOfContentsBackLinks = true;
            document.Copies  = 2;
            document.Collate = collate;

            // Act
            var result = PdfComposer.Compose(objects, document, IgnoreMessage);

            // Assert
            var chapterPages = collate ? new[] { 2, 5 } : new[] { 3, 4 };
            var links        = new List<string>();

            using (var reader = TestPdf.Open(result))
            {
                foreach (var pageNumber in chapterPages)
                {
                    var destination = ((GoToAction)reader.GetPage(pageNumber).GetAnnotations().Single().Action!).Destination;

                    links.Add(pageNumber + ">" + destination.PageNumber);
                }
            }

            CollectionAssert.AreEqual(expected, links);
        }

        /// <summary>
        /// The headings have no links back without the option, without internal links in their object or without a table of
        /// contents in the document
        /// </summary>
        /// <param name="backLinks">Option of the links back</param>
        /// <param name="internalLinks">Internal links of the chapter</param>
        /// <param name="withTableOfContents">True for a document with a table of contents</param>
        [TestMethod]
        [DataRow(false, true, true)]
        [DataRow(true, false, true)]
        [DataRow(true, true, false)]
        public void Compose_BackLinksNotApplicable_AddsNoLinks(bool backLinks, bool internalLinks, bool withTableOfContents)
        {
            // Arrange
            var chapter = CreateChapter(withTableOfContents ? 1 : 0);
            var objects = withTableOfContents ? new[] { CreateTableOfContents(0), chapter } : new[] { chapter };
            chapter.Options.TableOfContentsBackLinks = backLinks;
            chapter.Options.InternalLinks            = internalLinks;

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            using (var reader = TestPdf.Open(result))
            {
                var chapterPages = reader.GetPages().Skip(withTableOfContents ? 1 : 0);

                Assert.IsTrue(chapterPages.All(page => !page.GetAnnotations().Any()));
            }
        }

        /// <summary>
        /// The document with links of the table of contents, links back, copies, grayscale and compression passes the checks
        /// of qpdf; inconclusive without qpdf
        /// </summary>
        /// <param name="compression">Compression of the document</param>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Compose_OutlineLinksWithCopiesAndGrayscale_PassesQpdfCheck(bool compression)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var objects  = new[] { CreateTableOfContents(0), CreateChapter(1) };
            objects[1].Options.TableOfContentsBackLinks = true;
            document.Copies      = 2;
            document.Grayscale   = true;
            document.Compression = compression;

            // Act
            var result = PdfComposer.Compose(objects, document, IgnoreMessage);

            // Assert
            var check = Qpdf.Check(result);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        #region Support

        /// <summary>
        /// Creates a printed table of contents of one page with links to the entries Chapter and Section, to its own title, to
        /// an unknown entry and to a web page, and with the positions of the entries Chapter and Section
        /// </summary>
        /// <param name="objectIndex">Index of the object in the document</param>
        /// <returns>Printed table of contents</returns>
        private static PrintedObject CreateTableOfContents(int objectIndex)
        {
            byte[] pdf;
            var    options = PdfObjectOptions.TableOfContents();

            using (var source = SyntheticPdf.CreateDocument("Contents", "TOCPAGE"))
            {
                SyntheticPdf.AddUriLink(source, 0, OutlineXml.GetLink(CHAPTERID), CreateRectangle(500, CHAPTERENTRYTOP));
                SyntheticPdf.AddUriLink(source, 0, OutlineXml.GetLink(SECTIONID), CreateRectangle(500, SECTIONENTRYTOP));
                SyntheticPdf.AddUriLink(source, 0, OutlineXml.GetLink(TOCTITLEID), CreateRectangle(500, 760));
                SyntheticPdf.AddUriLink(source, 0, OutlineXml.GetLink(99), CreateRectangle(500, 660));
                SyntheticPdf.AddUriLink(source, 0, EXTERNALURI, CreateRectangle(500, 640));
                pdf = SyntheticPdf.Save(source);
            }

            var result = TestPrintedObject.Create(pdf, objectIndex, options, new Margins(), new ObjectLinks(),
                Array.Empty<FragmentResolution>(), OutlineBuilder.GetTableOfContentsHeadings(options, "Contents"));

            result.EntryPositions = CreateEntryPositions(0);

            return result;
        }

        /// <summary>
        /// Creates the positions of the entries Chapter and Section in a table of contents, on its first page
        /// </summary>
        /// <param name="shift">Distance of the positions below the default ones, in points</param>
        /// <returns>Position of each entry by identifier</returns>
        private static Dictionary<int, MarkerPosition> CreateEntryPositions(double shift)
            => new()
            {
                [CHAPTERID] = new MarkerPosition(0, MARKERLEFT, CHAPTERENTRYTOP - shift - MARKERHEIGHT, MARKERLEFT + 1, CHAPTERENTRYTOP - shift),
                [SECTIONID] = new MarkerPosition(0, MARKERLEFT, SECTIONENTRYTOP - shift - MARKERHEIGHT, MARKERLEFT + 1, SECTIONENTRYTOP - shift),
            };

        /// <summary>
        /// Creates a printed chapter of two pages with three headings: Chapter (h1) on the first page, Section (h2) and Detail
        /// (h3) on the second
        /// </summary>
        /// <param name="objectIndex">Index of the object in the document, written in the URIs of the markers</param>
        /// <param name="uri">URI of a link on the first page; null for none</param>
        /// <returns>Printed chapter</returns>
        private static PrintedObject CreateChapter(int objectIndex, string? uri = null)
        {
            byte[] pdf;

            using (var source = SyntheticPdf.CreateDocument("Chapter", "PAGEA", "PAGEB"))
            {
                SyntheticPdf.AddUriLink(source, 0, ElementLocator.GetMarkerUri(objectIndex, 0), CreateMarkerRectangle(CHAPTERTOP));
                SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(objectIndex, 1), CreateMarkerRectangle(SECTIONTOP));
                SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(objectIndex, 2), CreateMarkerRectangle(DETAILTOP));

                if (uri != null)
                {
                    SyntheticPdf.AddUriLink(source, 0, uri, CreateRectangle(300, 400));
                }

                pdf = SyntheticPdf.Save(source);
            }

            return TestPrintedObject.Create(pdf, objectIndex, PdfObjectOptions.Page(HtmlSource.FromHtml("<h1>P</h1>")),
                new Margins(), new ObjectLinks(), Array.Empty<FragmentResolution>(),
                new[] { new OutlineHeading(1, "Chapter", 0), new OutlineHeading(2, "Section", 1), new OutlineHeading(3, "Detail", 2) });
        }

        /// <summary>
        /// Creates the rectangle of a marker, 1 point wide and <see cref="MARKERHEIGHT"/> points high
        /// </summary>
        /// <param name="top">Ordinate of the top edge</param>
        /// <returns>Rectangle of the marker</returns>
        private static PdfRectangle CreateMarkerRectangle(double top)
            => new(new XPoint(MARKERLEFT, top - MARKERHEIGHT), new XPoint(MARKERLEFT + 1, top));

        /// <summary>
        /// Creates the rectangle of a link, from the left margin and 15 points high
        /// </summary>
        /// <param name="right">Abscissa of the right edge</param>
        /// <param name="top">Ordinate of the top edge</param>
        /// <returns>Rectangle of the link</returns>
        private static PdfRectangle CreateRectangle(double right, double top)
            => new(new XPoint(MARKERLEFT, top - 15), new XPoint(right, top));

        /// <summary>
        /// Describes the links of a page: page number of the destination followed by the initial of its heading (C, S, D), or T
        /// for the top of the page; <see cref="URIDESCRIPTION"/> for a link to a URI
        /// </summary>
        /// <param name="pdf">Composed PDF</param>
        /// <param name="pageNumber">Number of the page, from 1</param>
        /// <param name="objects">Printed objects of the document, with their margins</param>
        /// <returns>Description of each link, in order</returns>
        private static string[] DescribeLinks(byte[] pdf, int pageNumber, IReadOnlyList<PrintedObject> objects)
        {
            var topMargin = objects[0].Margins.Top.ToPoints();
            var tops      = new Dictionary<string, double>
            {
                ["C"] = CHAPTERTOP + topMargin, ["S"] = SECTIONTOP + topMargin, ["D"] = DETAILTOP + topMargin,
            };

            string[] result;

            using (var reader = TestPdf.Open(pdf))
            {
                var pageTop = reader.GetPage(pageNumber).Height;

                result = reader.GetPage(pageNumber).GetAnnotations()
                    .Select(annotation =>
                    {
                        string description;

                        if (annotation.Action is GoToAction goTo)
                        {
                            var top     = goTo.Destination.Coordinates.Top!.Value;
                            var heading = Math.Abs(top - pageTop) < DELTA
                                ? "T"
                                : tops.Single(pair => Math.Abs(pair.Value - top) < DELTA).Key;

                            description = goTo.Destination.PageNumber.ToString(CultureInfo.InvariantCulture) + " " + heading;
                        }
                        else
                        {
                            description = URIDESCRIPTION;
                        }

                        return description;
                    })
                    .ToArray();
            }

            return result;
        }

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
