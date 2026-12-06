using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Tests.TestSupport;
using PuppeteerSharp;
using UglyToad.PdfPig.Content;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Rendering
{
    /// <summary>
    /// Tests of the position markers: URIs and reading of the annotations on synthetic PDFs (unit); elements indicated by the
    /// fragments, position of the printed markers and invariance of the printed text on test pages (integration)
    /// </summary>
    /// <remarks>
    /// The expected ordinate of a marker comes from the baseline of the token at the start of its element, as in the prototype
    /// P2: the script of the test measures in the page the distance between the top edge of the marker and the baseline of
    /// the token, which does not depend on the pagination, and the PDF gives the baseline of the printed token.
    /// </remarks>
    [TestClass]
    public class ElementLocatorTests
    {
        #region Constants

        private const string MARKERSFILE = "markers.html";
        private const string STYLESFILE  = "markers-styles.html";

        /// <summary>
        /// Folder and test page of the headings of the outline
        /// </summary>
        private const string OUTLINEFOLDER = "Outline";
        private const string HEADINGSFILE  = "headings.html";

        /// <summary>
        /// Index of the object of the test pages in the URIs of the markers
        /// </summary>
        private const int OBJECTINDEX = 3;

        /// <summary>
        /// Description of the origin in the messages
        /// </summary>
        private const string SOURCE = "test";

        /// <summary>
        /// Points in a CSS pixel (1/96 of an inch)
        /// </summary>
        private const double POINTSPERPIXEL = 0.75;

        /// <summary>
        /// Distance allowed between the ordinate of a marker and the ordinate expected from its token, in points
        /// </summary>
        private const double POSITIONTOLERANCE = 2;

        /// <summary>
        /// Shift allowed for the printed words between the printing with and without markers, in points
        /// </summary>
        private const double WORDTOLERANCE = 0.5;

        /// <summary>
        /// Script of the test that measures, for each marker, the distance in CSS pixels from the top edge of its link to the
        /// baseline of its token (bottom edge of an empty inline block inserted at the start of the token and then removed);
        /// null if the link or the token does not exist
        /// </summary>
        private const string MEASURESCRIPT =
            "(uris, tokens) => uris.map((uri, index) => {"
            + " const link = Array.from(document.querySelectorAll('a[data-oskhtmltopdf-marker]'))"
            + "  .find(element => element.getAttribute('href') === uri);"
            + " const token = document.querySelector('[data-token=\"' + tokens[index] + '\"]');"
            + " const probe = document.createElement('i');"
            + " let result = null;"
            + " for (const [name, value] of [['all', 'unset'], ['display', 'inline-block'], ['width', '0'], ['height', '0']]) {"
            + "  probe.style.setProperty(name, value, 'important');"
            + " }"
            + " if (link !== undefined && token !== null) {"
            + "  token.insertBefore(probe, token.firstChild);"
            + "  result = probe.getBoundingClientRect().bottom - link.getBoundingClientRect().top;"
            + "  probe.remove();"
            + " }"
            + " return result;"
            + " })";

        /// <summary>
        /// Script of a page that breaks the script of the markers, which creates a style sheet
        /// </summary>
        private const string BREAKINGPAGE =
            "<!DOCTYPE html><html><head><title>Broken</title><script>window.CSSStyleSheet = undefined;</script></head>"
            + "<body><p id=\"target\">TARGET</p></body></html>";

        /// <summary>
        /// Page that breaks the reading of the headings: it removes the function that finds them
        /// </summary>
        private const string BREAKINGHEADINGSPAGE =
            "<!DOCTYPE html><html><head><title>Broken</title><script>Document.prototype.querySelectorAll = undefined;</script>"
            + "</head><body><h1>Heading</h1></body></html>";

        #endregion

        #region Methods

        #region URIs and reading

        /// <summary>
        /// The URI of a marker has the reserved host, the index of the object and the index of the marker
        /// </summary>
        [TestMethod]
        public void GetMarkerUri_ObjectAndMarker_ReturnsUri()
        {
            // Act
            var result = ElementLocator.GetMarkerUri(2, 15);

            // Assert
            Assert.AreEqual("https://marker.oskhtmltopdf.invalid/2/15", result);
        }

        /// <summary>
        /// Only the URIs with the host of the markers and https are markers
        /// </summary>
        [TestMethod]
        [DataRow("https://marker.oskhtmltopdf.invalid/0/0", true)]
        [DataRow("https://marker.oskhtmltopdf.invalid/12/3", true)]
        [DataRow("http://marker.oskhtmltopdf.invalid/0/0", false)]
        [DataRow("https://example.com/marker.oskhtmltopdf.invalid/0/0", false)]
        [DataRow("https://example.com/", false)]
        [DataRow(null, false)]
        public void IsMarkerUri_Uri_ReturnsExpected(string? uri, bool expected)
        {
            // Act
            var result = ElementLocator.IsMarkerUri(uri);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The markers of the object are read with page and top edge; the markers of other objects, the other links and
        /// the URIs without a valid index are ignored, and a marker repeated on a later page keeps its first position
        /// </summary>
        [TestMethod]
        public void ReadMarkers_SyntheticPdf_ReadsMarkersOfObject()
        {
            // Arrange
            using (var source = SyntheticPdf.CreateDocument(null, "FIRST", "SECOND"))
            {
                SyntheticPdf.AddUriLink(source, 0, ElementLocator.GetMarkerUri(OBJECTINDEX, 0));
                SyntheticPdf.AddUriLink(source, 0, ElementLocator.GetMarkerUri(OBJECTINDEX + 1, 5));
                SyntheticPdf.AddUriLink(source, 0, "https://example.com/");
                SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(OBJECTINDEX, 1));
                SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(OBJECTINDEX, 0));
                SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(OBJECTINDEX, 0) + "x");

                using (var printed = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    // Act
                    var result = ElementLocator.ReadMarkers(printed, OBJECTINDEX);

                    // Assert
                    Assert.HasCount(2, result);
                    Assert.AreEqual(0, result[0].PageIndex);
                    Assert.AreEqual(1, result[1].PageIndex);
                    Assert.IsTrue(result.Values.All(position => position.Left == 72 && position.Bottom == 700
                        && position.Right == 200 && position.Top == SyntheticPdf.LINKTOP));
                }
            }
        }

        #endregion

        #region Fragments

        /// <summary>
        /// The fragments indicate the elements as in a browser: id, then name of an "a" element, also percent-encoded; the
        /// id prevails over an earlier name; the empty fragment and "top" indicate the top of the document; a hidden element
        /// receives a marker; the result does not depend on the JavaScript of the page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task InsertFragmentMarkersAsync_Fragments_ReturnsResolutions(bool enableJavaScript)
        {
            // Arrange
            var fragments = new[] { "heading", "named", "citt%C3%A0", "duplicate", "hidden", "missing", "", "top", "TOP", "%68eading" };
            var expected  = new[]
            {
                FragmentResolution.Marked, FragmentResolution.Marked, FragmentResolution.Marked, FragmentResolution.Marked,
                FragmentResolution.Marked, FragmentResolution.Missing, FragmentResolution.DocumentTop,
                FragmentResolution.DocumentTop, FragmentResolution.DocumentTop, FragmentResolution.Marked,
            };
            var document   = new PdfDocumentOptions();
            var pageObject = PdfObjectOptions.Page(TestPdf.GetPageSource(MARKERSFILE, false));
            pageObject.Web.EnableJavaScript = enableJavaScript;
            var context = await TestBrowser.GetHost().CreateContextAsync();
            IReadOnlyList<FragmentResolution> result;
            bool                              markerInId;

            try
            {
                var page = (await PageLoader.LoadAsync(context, document, pageObject, null, IgnoreMessage, CancellationToken.None))!;

                // Act
                result = (await ElementLocator.InsertMarkersAsync(page, OBJECTINDEX, fragments, false, SOURCE,
                    (level, message) => Assert.Fail(message), CancellationToken.None)).Resolutions;
                markerInId = await page.EvaluateExpressionAsync<bool>(
                    "document.querySelector('#duplicate [data-oskhtmltopdf-marker]') !== null");
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            CollectionAssert.AreEqual(expected, result.ToArray());
            Assert.IsTrue(markerInId);
        }

        /// <summary>
        /// If the script fails, every fragment is missing, there are no headings and a warning is raised: the document is
        /// printed all the same
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task InsertFragmentMarkersAsync_ScriptFails_ReturnsMissingWithWarning()
        {
            // Arrange
            var warnings = new List<string>();
            var context  = await TestBrowser.GetHost().CreateContextAsync();
            MarkerInsertion result;

            try
            {
                var page = await context.NewPageAsync();
                await page.SetContentAsync(BREAKINGPAGE);

                // Act
                result = await ElementLocator.InsertMarkersAsync(page, OBJECTINDEX, new[] { "target", "" }, true, SOURCE,
                    (level, message) => warnings.Add(level + " " + message), CancellationToken.None);
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            CollectionAssert.AreEqual(new[] { FragmentResolution.Missing, FragmentResolution.Missing }, result.Resolutions.ToArray());
            Assert.IsEmpty(result.Headings);
            Assert.HasCount(1, warnings);
            StringAssert.StartsWith(warnings[0], MessageLevel.Warning + " ");
            StringAssert.Contains(warnings[0], SOURCE);
        }

        #endregion

        #region Headings

        /// <summary>
        /// The headings h1-h6 of the main document are returned in the order of the document with the number of their tag, the
        /// rendered text reduced to single spaces (line breaks, text-transform, hidden descendants and images; empty with
        /// visibility: hidden and in a closed details) and the marker after the markers of the fragments; the result does not
        /// depend on the JavaScript of the page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task InsertMarkersAsync_Headings_ReturnsLevelsTextsAndMarkers(bool enableJavaScript)
        {
            // Arrange
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromFile(TestPdf.GetPagePath(OUTLINEFOLDER, HEADINGSFILE)));
            pageObject.Web.EnableJavaScript = enableJavaScript;
            var context = await TestBrowser.GetHost().CreateContextAsync();
            MarkerInsertion result;

            try
            {
                var page = (await PageLoader.LoadAsync(context, new PdfDocumentOptions(), pageObject, null, IgnoreMessage, CancellationToken.None))!;

                // Act
                result = await ElementLocator.InsertMarkersAsync(page, OBJECTINDEX, new[] { "target", "missing" }, true, SOURCE,
                    (level, message) => Assert.Fail(message), CancellationToken.None);
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            CollectionAssert.AreEqual(new[] { FragmentResolution.Marked, FragmentResolution.Missing }, result.Resolutions.ToArray());
            CollectionAssert.AreEqual(new[] { 1, 3, 2, 2, 2, 2, 2, 2, 3, 4, 1, 5, 6, 2, 3, 1 },
                result.Headings.Select(heading => heading.Level).ToArray());
            CollectionAssert.AreEqual(new[]
                {
                    "Alpha chapter", "Bravo skipped", "Charlie second line", "DELTA UPPER", "Hidden none", "", "Hidden opacity", "",
                    "Echo visible", "Foxtrot image", "Golf spaced out", "Hotel deep", "India deepest", "Juliett target",
                    "", "Lima last",
                },
                result.Headings.Select(heading => heading.Text).ToArray());
            CollectionAssert.AreEqual(Enumerable.Range(2, 16).Select(index => (int?)index).ToArray(),
                result.Headings.Select(heading => heading.MarkerIndex).ToArray());
        }

        /// <summary>
        /// The headings read without markers have the levels and the texts of the marked ones, without markers; the hidden
        /// headings, which would have no annotation, have empty text; the page is left unchanged, also without JavaScript
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ReadHeadingsAsync_Headings_ReturnsLevelsAndTextsWithoutChangingPage(bool enableJavaScript)
        {
            // Arrange
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromFile(TestPdf.GetPagePath(OUTLINEFOLDER, HEADINGSFILE)));
            pageObject.Web.EnableJavaScript = enableJavaScript;
            var context = await TestBrowser.GetHost().CreateContextAsync();
            IReadOnlyList<OSKHtmlToPdf.Outline.OutlineHeading>? result;
            string before;
            string after;
            int    styleSheets;

            try
            {
                var page = (await PageLoader.LoadAsync(context, new PdfDocumentOptions(), pageObject, null, IgnoreMessage, CancellationToken.None))!;
                before = await page.EvaluateExpressionAsync<string>("document.documentElement.outerHTML");

                // Act
                result = await ElementLocator.ReadHeadingsAsync(page, CancellationToken.None);

                after       = await page.EvaluateExpressionAsync<string>("document.documentElement.outerHTML");
                styleSheets = await page.EvaluateExpressionAsync<int>("document.adoptedStyleSheets.length");
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.IsNotNull(result);
            CollectionAssert.AreEqual(new[] { 1, 3, 2, 2, 2, 2, 2, 2, 3, 4, 1, 5, 6, 2, 3, 1 },
                result.Select(heading => heading.Level).ToArray());
            CollectionAssert.AreEqual(new[]
                {
                    "Alpha chapter", "Bravo skipped", "Charlie second line", "DELTA UPPER", "", "", "", "", "Echo visible",
                    "Foxtrot image", "Golf spaced out", "Hotel deep", "India deepest", "Juliett target", "", "Lima last",
                },
                result.Select(heading => heading.Text).ToArray());
            Assert.IsTrue(result.All(heading => heading.MarkerIndex == null));
            Assert.AreEqual(before, after);
            Assert.AreEqual(0, styleSheets);
        }

        /// <summary>
        /// When the script fails, here because the page removes querySelectorAll, the headings are unknown: the result is null,
        /// without exceptions
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ReadHeadingsAsync_ScriptFails_ReturnsNull()
        {
            // Arrange
            var context = await TestBrowser.GetHost().CreateContextAsync();
            IReadOnlyList<OSKHtmlToPdf.Outline.OutlineHeading>? result;

            try
            {
                var page = await context.NewPageAsync();
                await page.SetContentAsync(BREAKINGHEADINGSPAGE);

                // Act
                result = await ElementLocator.ReadHeadingsAsync(page, CancellationToken.None);
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.IsNull(result);
        }

        /// <summary>
        /// After the printing the hidden headings have no annotation, the empty heading has one, and the heading that is also
        /// the destination of a fragment shares the position of its marker
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ReadMarkers_PrintedHeadings_HiddenWithoutAnnotationAndSharedPosition()
        {
            // Arrange
            var document   = new PdfDocumentOptions();
            var pageObject = PdfObjectOptions.Page(HtmlSource.FromFile(TestPdf.GetPagePath(OUTLINEFOLDER, HEADINGSFILE)));
            var context    = await TestBrowser.GetHost().CreateContextAsync();
            byte[] pdf;

            try
            {
                var page = (await PageLoader.LoadAsync(context, document, pageObject, null, IgnoreMessage, CancellationToken.None))!;
                await ElementLocator.InsertMarkersAsync(page, OBJECTINDEX, new[] { "target" }, true, SOURCE, IgnoreMessage,
                    CancellationToken.None);
                pdf = await ObjectRenderer.PrintAsync(page, document, pageObject, document.Margins, IgnoreMessage, CancellationToken.None);
            }
            finally
            {
                await context.CloseAsync();
            }

            // Act
            var markers = OSKHtmlToPdf.Composition.PdfComposer.ReadPrinted(pdf, OBJECTINDEX).Markers;

            // Assert: marker 0 of the fragment, markers 1-16 of the headings in order
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3, 4, 8, 9, 10, 11, 12, 13, 14, 16 }, markers.Keys.ToArray());
            Assert.AreEqual(markers[0].PageIndex, markers[14].PageIndex);
            Assert.AreEqual(markers[0].Top, markers[14].Top);
            Assert.AreEqual(markers[0].Left, markers[14].Left);
        }

        #endregion

        #region Printing

        /// <summary>
        /// Every marker of a printed element has an annotation on the page of its token, within 2 points from the ordinate
        /// expected from the baseline of the token, with the variants F and D, tables, SVG, flex, grid and transformed
        /// elements, also with zoom and other margins and with page styles that target links and spans; the hidden
        /// elements have no annotation and no generated content of the page appears in the markers
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(MARKERSFILE, 1, 10)]
        [DataRow(MARKERSFILE, 0.7, 25)]
        [DataRow(STYLESFILE, 1, 10)]
        public async Task ReadMarkers_PrintedPage_MarkersAtPositionOfTokens(string fileName, double zoom, double topMarginMillimeters)
        {
            // Arrange
            var targets       = GetPrintedTargets(fileName);
            var hidden        = GetHiddenFragments(fileName);
            var document      = new PdfDocumentOptions();
            var pageObject    = PdfObjectOptions.Page(TestPdf.GetPageSource(fileName, false));
            document.Margins.Top  = new Length(topMarginMillimeters, LengthUnit.Millimeter);
            document.Margins.Left = new Length(topMarginMillimeters, LengthUnit.Millimeter);
            pageObject.Web.Zoom   = zoom;

            // Act
            var printing = await PrintAsync(document, pageObject, targets, hidden);

            // Assert
            Dictionary<int, MarkerPosition> markers;

            using (var printed = SyntheticPdf.Open(printing.Pdf))
            {
                markers = ElementLocator.ReadMarkers(printed, OBJECTINDEX);
            }

            using (var pdf = TestPdf.Open(printing.Pdf))
            {
                for (var index = 0; index < targets.Length; index++)
                {
                    var token = targets[index].Token;
                    var (pageNumber, word) = FindToken(pdf, token);
                    var expectedTop        = word.Letters[0].StartBaseLine.Y + printing.Distances[index]!.Value * POINTSPERPIXEL * zoom;

                    Assert.IsTrue(markers.ContainsKey(index), token + ", markers read: " + string.Join(" ", markers.Keys));
                    Assert.AreEqual(pageNumber - 1, markers[index].PageIndex, token);
                    Assert.AreEqual(expectedTop, markers[index].Top, POSITIONTOLERANCE, token);
                }

                var text = string.Join(" ", pdf.GetPages().Select(page => page.Text));
                Assert.DoesNotContain("BEFORETEXT", text);
                Assert.DoesNotContain("AFTERTEXT", text);
            }

            for (var index = 0; index < hidden.Length; index++)
            {
                Assert.IsFalse(markers.ContainsKey(targets.Length + index), hidden[index]);
            }
        }

        /// <summary>
        /// The markers do not change the printing: same pages, same words and positions of the words within 0.5 points, also
        /// with page styles that target links and spans
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(MARKERSFILE)]
        [DataRow(STYLESFILE)]
        public async Task InsertFragmentMarkersAsync_PrintedPage_KeepsPagesAndWords(string fileName)
        {
            // Arrange
            var document   = new PdfDocumentOptions();
            var pageObject = PdfObjectOptions.Page(TestPdf.GetPageSource(fileName, false));
            var reference  = await PrintAsync(document, pageObject, Array.Empty<(string, string)>(), Array.Empty<string>());

            // Act
            var marked = await PrintAsync(document, pageObject, GetPrintedTargets(fileName), GetHiddenFragments(fileName));

            // Assert
            var expectedWords = GetWords(reference.Pdf);
            var actualWords   = GetWords(marked.Pdf);
            Assert.HasCount(expectedWords.Count, actualWords);

            for (var index = 0; index < expectedWords.Count; index++)
            {
                var expected = expectedWords[index];
                var actual   = actualWords[index];
                Assert.AreEqual(expected.PageNumber, actual.PageNumber, expected.Text);
                Assert.AreEqual(expected.Text, actual.Text);
                Assert.AreEqual(expected.Left, actual.Left, WORDTOLERANCE, expected.Text);
                Assert.AreEqual(expected.Baseline, actual.Baseline, WORDTOLERANCE, expected.Text);
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Gets the destinations of a test page that are printed, with the token at the start of each
        /// </summary>
        /// <param name="fileName">Name of the test page</param>
        /// <returns>Fragment and token of each destination</returns>
        private static (string Fragment, string Token)[] GetPrintedTargets(string fileName)
            => fileName == MARKERSFILE
                ? new[]
                {
                    ("heading", "HEADINGTOKEN"), ("leading", "LEADINGTOKEN"), ("box", "BOXTOKEN"), ("flexitem", "FLEXTOKEN"),
                    ("griditem", "GRIDTOKEN"), ("transformed", "TRANSFORMTOKEN"), ("clipped", "CLIPTOKEN"),
                    ("partlyhidden", "VISIBLETEXTTOKEN"), ("secondpage", "SECONDPAGETOKEN"), ("named", "NAMEDTOKEN"),
                    ("emptyid", "EMPTYIDTOKEN"), ("image", "IMAGETOKEN"), ("circle", "SVGTOKEN"), ("row", "ROWTOKEN"),
                    ("cell", "CELLTOKEN"), ("citt%C3%A0", "ACCENTTOKEN"), ("duplicate", "IDWINSTOKEN"),
                }
                : new[] { ("heading", "HEADINGTOKEN"), ("paragraph", "PARAGRAPHTOKEN"), ("emptydiv", "EMPTYDIVTOKEN") };

        /// <summary>
        /// Gets the destinations of a test page that exist but are not printed
        /// </summary>
        /// <param name="fileName">Name of the test page</param>
        /// <returns>Fragments of the hidden destinations</returns>
        private static string[] GetHiddenFragments(string fileName)
            => fileName == MARKERSFILE ? new[] { "hidden", "invisible", "collapsed", "transparent" } : Array.Empty<string>();

        /// <summary>
        /// Loads a test page, inserts the markers of the destinations and prints the page; then, in another tab, loads the
        /// page again, inserts the same markers and measures their distance from the tokens
        /// </summary>
        /// <remarks>
        /// The measure is taken in another tab because it changes the page for a moment: a probe inserted and removed again
        /// in a line with an image aligned to the middle moves its baseline by 0.8 px in the printing.
        /// </remarks>
        /// <param name="document">Options of the document</param>
        /// <param name="pageObject">Object of the page</param>
        /// <param name="targets">Printed destinations: their markers come first, in order</param>
        /// <param name="hidden">Hidden destinations: their markers follow those of the printed destinations</param>
        /// <returns>Printed PDF and, for each printed destination, the distance from the top of the marker to the baseline of
        /// the token in CSS pixels</returns>
        private static async Task<(byte[] Pdf, double?[] Distances)> PrintAsync(PdfDocumentOptions document,
            PdfObjectOptions pageObject, (string Fragment, string Token)[] targets, string[] hidden)
        {
            byte[]    pdf;
            double?[] distances = Array.Empty<double?>();
            var       fragments = targets.Select(target => target.Fragment).Concat(hidden).ToArray();
            var       context   = await TestBrowser.GetHost().CreateContextAsync();

            try
            {
                var printedPage = await LoadWithMarkersAsync(context, document, pageObject, fragments);

                pdf = await ObjectRenderer.PrintAsync(printedPage, document, pageObject, document.Margins, IgnoreMessage, CancellationToken.None);

                if (fragments.Length > 0)
                {
                    var measuredPage = await LoadWithMarkersAsync(context, document, pageObject, fragments);
                    var uris         = targets.Select((target, index) => ElementLocator.GetMarkerUri(OBJECTINDEX, index)).ToArray();

                    distances = await measuredPage.EvaluateFunctionAsync<double?[]>(MEASURESCRIPT, uris,
                        targets.Select(target => target.Token).ToArray());
                    Assert.IsTrue(distances.All(distance => distance.HasValue));
                }
            }
            finally
            {
                await context.CloseAsync();
            }

            return (pdf, distances);
        }

        /// <summary>
        /// Loads a test page in a new tab and inserts the markers of the fragments, which must all indicate an element
        /// </summary>
        /// <param name="context">Browser context</param>
        /// <param name="document">Options of the document</param>
        /// <param name="pageObject">Object of the page</param>
        /// <param name="fragments">Fragments of the destinations; none for a page without markers</param>
        /// <returns>Loaded page</returns>
        private static async Task<IPage> LoadWithMarkersAsync(IBrowserContext context, PdfDocumentOptions document,
            PdfObjectOptions pageObject, string[] fragments)
        {
            var result      = (await PageLoader.LoadAsync(context, document, pageObject, null, IgnoreMessage, CancellationToken.None))!;
            var resolutions = (await ElementLocator.InsertMarkersAsync(result, OBJECTINDEX, fragments, false, SOURCE, IgnoreMessage,
                CancellationToken.None)).Resolutions;

            Assert.IsTrue(resolutions.All(resolution => resolution == FragmentResolution.Marked));

            return result;
        }

        /// <summary>
        /// Finds the page and the word of a token
        /// </summary>
        /// <param name="pdf">PDF read with PdfPig</param>
        /// <param name="token">Text of the token</param>
        /// <returns>Number of the page, from 1, and word of the token</returns>
        private static (int PageNumber, Word Word) FindToken(UglyToad.PdfPig.PdfDocument pdf, string token)
        {
            var result = pdf.GetPages()
                .SelectMany(page => page.GetWords().Select(word => (page.Number, word)))
                .FirstOrDefault(item => item.word.Text == token);

            Assert.IsNotNull(result.word, $"Token {token} not found");

            return result;
        }

        /// <summary>
        /// Gets the words of a PDF with their page and position
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Page number, text, left edge and baseline of each word, in order</returns>
        private static List<(int PageNumber, string Text, double Left, double Baseline)> GetWords(byte[] pdf)
        {
            List<(int PageNumber, string Text, double Left, double Baseline)> result;

            using (var document = TestPdf.Open(pdf))
            {
                result = document.GetPages()
                    .SelectMany(page => page.GetWords().Select(word =>
                        (page.Number, word.Text, word.BoundingBox.Left, word.Letters[0].StartBaseLine.Y)))
                    .ToList();
            }

            return result;
        }

        /// <summary>
        /// Ignores the messages of the loading and of the printing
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
