using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Annotations;
using UglyToad.PdfPig.Outline.Destinations;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;
using PigDocument = UglyToad.PdfPig.PdfDocument;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of the links between objects and of the link options of the objects: destinations in other objects, in every
    /// copy, with URLs of local files, of a server and after a redirection
    /// </summary>
    public partial class PdfConverterTests
    {
        #region Constants

        /// <summary>
        /// Folder and test pages of the links between objects: the first object (two pages) links to the second (four pages)
        /// </summary>
        private const string LINKSFOLDER     = "Links";
        private const string FIRSTLINKSFILE  = "first.html";
        private const string SECONDLINKSFILE = "second.html";
        private const string COVERLINKSFILE  = "cover.html";
        private const int    FIRSTPAGECOUNT  = 2;
        private const int    SECONDPAGECOUNT = 4;

        /// <summary>
        /// External link of the first object
        /// </summary>
        private const string EXTERNALURL = "https://example.com/";

        /// <summary>
        /// Distance allowed between the ordinate of a destination at a marker and the top of its token, beyond the top margin,
        /// in points: the marker is at the top of the line box, above the top of the glyphs
        /// </summary>
        private const double MARKERTOLERANCE = 5;

        /// <summary>
        /// Distance allowed between the ordinates of a link between objects and of an internal link of the browser to the same
        /// element, in points: the marker is at the top of the first line of text, the browser uses the top of the element.
        /// With a line height smaller than the font the text rises above the element by an amount that depends on the metrics
        /// of the font (measured up to 1.64 points on Windows and 2.25 on Linux)
        /// </summary>
        private const double SAMEVIEWTOLERANCE = 3;

        /// <summary>
        /// Distance allowed between two ordinates that must coincide, in points
        /// </summary>
        private const double ORDINATETOLERANCE = 0.01;

        #endregion

        #region Fields

        /// <summary>
        /// Fragments of the destinations of the internal links of the test page of the composition, in the order of its links
        /// </summary>
        private static readonly string[] _compositionFragments;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the fragments of the destinations of the test page of the composition
        /// </summary>
        static PdfConverterTests()
        {
            _compositionFragments = new[] { "heading", "named", "emptyid", "row" };
        }

        #endregion

        #region Methods

        #region Links between objects

        /// <summary>
        /// The links of the first object to the second point to the page and the position of their destination: an id with
        /// text, an empty anchor with name, a table row, the start of the object without fragment; a hidden or missing
        /// destination leads to the start of the object with a diagnostic message. A link written with the URL of its own
        /// document stays an internal link of the browser (V1), and the external link stays a link to its URL
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_LinksBetweenObjects_PointToDestinationsInOtherObject()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var debug     = CollectMessages(converter, MessageLevel.Debug);
            var document  = CreateLinkedDocument(false);

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert: pages 1-2 of the first object, 3-6 of the second
            using (var result = TestPdf.Open(pdf))
            {
                var annotations = result.GetPage(1).GetAnnotations().ToArray();
                var topMargin   = document.Margins.Top.ToPoints();
                Assert.AreEqual(FIRSTPAGECOUNT + SECONDPAGECOUNT, result.NumberOfPages);
                Assert.HasCount(8, annotations);
                AssertMarkerDestination(result, annotations[0], 4, "HEADINGTOKEN");
                AssertMarkerDestination(result, annotations[1], 5, "NAMEDTOKEN");
                AssertStartDestination(result, annotations[2], 3);
                AssertMarkerDestination(result, annotations[3], 6, "ROWTOKEN");
                AssertStartDestination(result, annotations[4], 3);
                AssertStartDestination(result, annotations[5], 3);
                AssertDestination(result, annotations[6], 2, "OWNTOKEN", 0, topMargin + DESTINATIONTOLERANCE);
                Assert.AreEqual(EXTERNALURL, ((UriAction)annotations[7].Action!).Uri);
            }

            Assert.IsTrue(debug.Any(message => message.Contains("#hidden")));
            Assert.IsTrue(debug.Any(message => message.Contains("#missing")));
            Assert.IsFalse(debug.Any(message => message.Contains("#heading") || message.Contains("#named") || message.Contains("#row")));
        }

        /// <summary>
        /// A link between objects shows its destination in the same position of the window as the internal link of the
        /// browser to the same element: both are raised by the top margin above the element, with other margins and zoom too
        /// </summary>
        /// <remarks>
        /// The first object links to the destinations of the page of the internal links of the composition, the second object,
        /// whose first page has the internal links to the same destinations.
        /// </remarks>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(10, 1)]
        [DataRow(25, 0.7)]
        [DataRow(0, 1.5)]
        public async Task ConvertAsync_LinkBetweenObjects_HasSameViewAsInternalLink(double topMarginMillimeters, double zoom)
        {
            // Arrange
            var targetUrl = new Uri(TestPdf.GetPagePath(TestPdf.COMPOSITIONFOLDER, LINKSFILE)).AbsoluteUri;
            var links     = string.Concat(_compositionFragments.Select(fragment => "<p><a href=\"" + targetUrl + "#" + fragment + "\">L</a></p>"));
            var document  = new PdfDocumentOptions();
            document.Margins.Top = new Length(topMarginMillimeters, LengthUnit.Millimeter);
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<!DOCTYPE html>" + links)));
            document.Objects.Add(PdfObjectOptions.Page(GetCompositionSource(LINKSFILE)));

            foreach (var documentObject in document.Objects)
            {
                documentObject.Web.Zoom = zoom;
            }

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: the first object has one page, the internal links of the second object are on its first page
            using (var result = TestPdf.Open(pdf))
            {
                var betweenObjects = GetDestinations(result, 1);
                var internalLinks  = GetDestinations(result, 2);
                Assert.HasCount(_compositionFragments.Length, betweenObjects);
                Assert.HasCount(_compositionFragments.Length, internalLinks);

                for (var index = 0; index < _compositionFragments.Length; index++)
                {
                    var fragment = _compositionFragments[index];
                    Assert.AreEqual(internalLinks[index].PageNumber, betweenObjects[index].PageNumber, fragment);
                    Assert.AreEqual(internalLinks[index].Coordinates.Top!.Value, betweenObjects[index].Coordinates.Top!.Value,
                        SAMEVIEWTOLERANCE, fragment);
                }
            }
        }

        /// <summary>
        /// In a document of a cover and two pages, with one or two copies collated or not, the links between objects of every
        /// copy point to the destinations in the same copy, at the expected position
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(1, true)]
        [DataRow(2, true)]
        [DataRow(2, false)]
        public async Task ConvertAsync_CoverAndTwoPagesInCopies_LinksPointToSameCopy(int copies, bool collate)
        {
            // Arrange: a copy has the cover, the two pages of the first object and the four of the second
            var document   = CreateLinkedDocument(true);
            var copyLength = 1 + FIRSTPAGECOUNT + SECONDPAGECOUNT;
            document.Copies  = copies;
            document.Collate = collate;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var result = TestPdf.Open(pdf))
            {
                Assert.AreEqual(copies * copyLength, result.NumberOfPages);

                for (var copy = 0; copy < copies; copy++)
                {
                    var coverLinks = result.GetPage(GetCopyPageNumber(document, copyLength, copy, 0)).GetAnnotations().ToArray();
                    var firstLinks = result.GetPage(GetCopyPageNumber(document, copyLength, copy, 1)).GetAnnotations().ToArray();
                    var heading    = GetCopyPageNumber(document, copyLength, copy, 4);
                    TestPdf.FindWord(result.GetPage(GetCopyPageNumber(document, copyLength, copy, 0)), "COVERTOKEN");
                    Assert.HasCount(2, coverLinks);
                    AssertStartDestination(result, coverLinks[0], GetCopyPageNumber(document, copyLength, copy, 1));
                    AssertMarkerDestination(result, coverLinks[1], heading, "HEADINGTOKEN");
                    AssertMarkerDestination(result, firstLinks[0], heading, "HEADINGTOKEN");
                    AssertMarkerDestination(result, firstLinks[1], GetCopyPageNumber(document, copyLength, copy, 5), "NAMEDTOKEN");
                }
            }
        }

        /// <summary>
        /// The link options of an object remove its internal links (to its own elements and to the other objects) or its
        /// external links
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true, true, 7, 1)]
        [DataRow(false, true, 0, 1)]
        [DataRow(true, false, 7, 0)]
        public async Task ConvertAsync_LinkOptions_KeepOnlyEnabledLinks(bool internalLinks, bool externalLinks, int expectedInternal,
            int expectedExternal)
        {
            // Arrange
            var document = CreateLinkedDocument(false);
            document.Objects[0].InternalLinks = internalLinks;
            document.Objects[0].ExternalLinks = externalLinks;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var result = TestPdf.Open(pdf))
            {
                var actions = result.GetPage(1).GetAnnotations().Select(annotation => annotation.Action).ToArray();
                Assert.AreEqual(expectedInternal, actions.OfType<GoToAction>().Count());
                Assert.AreEqual(expectedExternal, actions.OfType<UriAction>().Count());
            }
        }

        /// <summary>
        /// The links between local files whose paths have spaces and accented letters, also in the fragment, point to their
        /// destination: the URL written by the browser matches the URL of the object (V3)
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_FilesWithSpacesAndAccents_LinksPointToOtherObject()
        {
            // Arrange: the destination is on the second page of the second object
            var folder = Path.Combine(Path.GetTempPath(), "oskhtmltopdf " + Guid.NewGuid().ToString("N"), "città è");
            var first  = Path.Combine(folder, "prima pagina.html");
            var second = Path.Combine(folder, "seconda pagina è.html");
            Directory.CreateDirectory(folder);
            File.WriteAllText(first, "<!DOCTYPE html><meta charset=\"utf-8\"><p><a href=\"seconda pagina è.html#perché sì\">LINK</a></p>"
                + "<p><a href=\"seconda%20pagina%20%C3%A8.html\">START</a></p>", Encoding.UTF8);
            File.WriteAllText(second, "<!DOCTYPE html><meta charset=\"utf-8\"><style>body { font: 20px/1 sans-serif; }</style>"
                + "<p>STARTTOKEN</p><div style=\"height: 1200px\"></div><p id=\"perché sì\">TARGETTOKEN</p>", Encoding.UTF8);
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromFile(first)));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromFile(second)));

            try
            {
                // Act
                var pdf = await TestPdf.ConvertAsync(document);

                // Assert
                using (var result = TestPdf.Open(pdf))
                {
                    var annotations = result.GetPage(1).GetAnnotations().ToArray();
                    Assert.HasCount(2, annotations);
                    AssertMarkerDestination(result, annotations[0], 3, "TARGETTOKEN");
                    AssertStartDestination(result, annotations[1], 2);
                }
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(folder)!, true);
            }
        }

        /// <summary>
        /// The links between pages of a server point to their destination also when the second object is reached through a
        /// redirection: the link uses the URL after the redirection
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ObjectsFromServerWithRedirection_LinksPointToOtherObject()
        {
            // Arrange
            var server   = TestServer.GetInstance();
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl(server.GetUrl(LINKSFOLDER + "/" + FIRSTLINKSFILE))));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl(
                server.GetUrl(TestServer.REDIRECTROUTE + LINKSFOLDER + "/" + SECONDLINKSFILE))));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var result = TestPdf.Open(pdf))
            {
                var annotations = result.GetPage(1).GetAnnotations().ToArray();
                AssertMarkerDestination(result, annotations[0], 4, "HEADINGTOKEN");
                AssertStartDestination(result, annotations[2], 3);
            }
        }

        /// <summary>
        /// A link to an object skipped because of a load error stays a link to its URL
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_LinkToSkippedObject_StaysExternalLink()
        {
            // Arrange
            var skippedUrl = TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "404");
            var skipped    = PdfObjectOptions.Page(HtmlSource.FromUrl(skippedUrl));
            var document   = new PdfDocumentOptions();
            skipped.Load.ErrorHandling = LoadErrorHandling.Skip;
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<!DOCTYPE html><p><a href=\"" + skippedUrl + "\">LINK</a></p>")));
            document.Objects.Add(skipped);

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var result = TestPdf.Open(pdf))
            {
                Assert.AreEqual(1, result.NumberOfPages);
                Assert.AreEqual(skippedUrl, ((UriAction)result.GetPage(1).GetAnnotations().Single().Action!).Uri);
            }
        }

        #endregion

        #region Helper methods of the links

        /// <summary>
        /// Creates the document of the test pages of the links between objects, as local files
        /// </summary>
        /// <param name="withCover">True to add the cover before the two pages</param>
        /// <returns>Document</returns>
        private static PdfDocumentOptions CreateLinkedDocument(bool withCover)
        {
            var result = new PdfDocumentOptions();

            if (withCover)
            {
                result.Objects.Add(PdfObjectOptions.Cover(GetLinksSource(COVERLINKSFILE)));
            }

            result.Objects.Add(PdfObjectOptions.Page(GetLinksSource(FIRSTLINKSFILE)));
            result.Objects.Add(PdfObjectOptions.Page(GetLinksSource(SECONDLINKSFILE)));

            return result;
        }

        /// <summary>
        /// Returns the origin of a test page of the links, as a local file
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Origin of the page</returns>
        private static HtmlSource GetLinksSource(string fileName)
            => HtmlSource.FromFile(TestPdf.GetPagePath(LINKSFOLDER, fileName));

        /// <summary>
        /// Collects the messages of a level raised by the converter
        /// </summary>
        /// <param name="converter">Converter</param>
        /// <param name="level">Level of the messages</param>
        /// <returns>Queue of the messages</returns>
        private static ConcurrentQueue<string> CollectMessages(PdfConverter converter, MessageLevel level)
        {
            var result = new ConcurrentQueue<string>();

            converter.Message += (sender, e) =>
            {
                if (e.Level == level)
                {
                    result.Enqueue(e.Message);
                }
            };

            return result;
        }

        /// <summary>
        /// Gets the destinations of the links of a page, which must all go to a destination of the document
        /// </summary>
        /// <param name="document">Composed PDF</param>
        /// <param name="pageNumber">Number of the page, from 1</param>
        /// <returns>Destinations of the links, in order</returns>
        private static ExplicitDestination[] GetDestinations(PigDocument document, int pageNumber)
            => document.GetPage(pageNumber).GetAnnotations()
                .Select(annotation => ((GoToAction)annotation.Action!).Destination)
                .ToArray();

        /// <summary>
        /// Checks that a link points to the position of the marker of a token: the page of the token and an ordinate at the
        /// top of its line, just above the top of the glyphs, raised by the default top margin as the browser does for the
        /// internal links
        /// </summary>
        /// <param name="document">Composed PDF</param>
        /// <param name="annotation">Link annotation</param>
        /// <param name="expectedPage">Number of the page of the token</param>
        /// <param name="token">Text of the token</param>
        private static void AssertMarkerDestination(PigDocument document, Annotation annotation, int expectedPage, string token)
        {
            var topMargin = new PdfDocumentOptions().Margins.Top.ToPoints();

            AssertDestination(document, annotation, expectedPage, token, topMargin, topMargin + MARKERTOLERANCE);
        }

        /// <summary>
        /// Checks that a link points to the page of a token, with the ordinate of the destination within a distance from the top
        /// of the token
        /// </summary>
        /// <param name="document">Composed PDF</param>
        /// <param name="annotation">Link annotation</param>
        /// <param name="expectedPage">Number of the page of the token</param>
        /// <param name="token">Text of the token</param>
        /// <param name="minimumOffset">Minimum distance of the ordinate above the top of the token, in points</param>
        /// <param name="maximumOffset">Maximum distance of the ordinate above the top of the token, in points</param>
        private static void AssertDestination(PigDocument document, Annotation annotation, int expectedPage, string token,
            double minimumOffset, double maximumOffset)
        {
            var destination = ((GoToAction)annotation.Action!).Destination;
            var word        = TestPdf.FindWord(document.GetPage(expectedPage), token);
            var offset      = destination.Coordinates.Top!.Value - word.BoundingBox.Top;

            Assert.AreEqual(expectedPage, destination.PageNumber, token);
            Assert.IsInRange(minimumOffset, maximumOffset, offset, token);
        }

        /// <summary>
        /// Checks that a link points to the top of a page, the start of an object
        /// </summary>
        /// <param name="document">Composed PDF</param>
        /// <param name="annotation">Link annotation</param>
        /// <param name="expectedPage">Number of the first page of the object</param>
        private static void AssertStartDestination(PigDocument document, Annotation annotation, int expectedPage)
        {
            var destination = ((GoToAction)annotation.Action!).Destination;

            Assert.AreEqual(expectedPage, destination.PageNumber);
            Assert.AreEqual(document.GetPage(expectedPage).Height, destination.Coordinates.Top!.Value, ORDINATETOLERANCE);
        }

        #endregion

        #endregion
    }
}
