using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using OSKHtmlToPdf.Tests.TestSupport;
using PuppeteerSharp;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.HeaderFooter
{
    /// <summary>
    /// Tests of the loading and of the measure of the documents of headers and footers: documents to load, width of strips and
    /// viewport, options inherited by the HTML documents (unit), height of the text model and of HTML documents measured in the
    /// browser and compared with the printing (integration, V2), replication and printing of the strips (V1, V3, V6), load
    /// errors of the HTML documents
    /// </summary>
    [TestClass]
    public class HeaderFooterRendererTests
    {
        #region Constants

        /// <summary>
        /// Width of an A4 page without the default margins of 10 mm, in points
        /// </summary>
        private const double A4STRIPWIDTH = (210 - 20) * 72 / 25.4;

        /// <summary>
        /// Tolerance on the lengths calculated, in points
        /// </summary>
        private const double TOLERANCE = 0.0001;

        /// <summary>
        /// Tolerance on the heights measured in the browser, in points
        /// </summary>
        private const double MEASURETOLERANCE = 1;

        /// <summary>
        /// Tolerance on the size of the printed pages, in points: the browser rounds it up to 1/300 of an inch
        /// </summary>
        private const double ROUNDINGTOLERANCE = 1;

        /// <summary>
        /// Height added to the measured content in the containers of the copies, in CSS pixels
        /// </summary>
        private const double CONTAINEREXCESS = 10;

        /// <summary>
        /// Unit of the dimensions passed to PuppeteerSharp
        /// </summary>
        private const string INCHUNIT = "in";

        /// <summary>
        /// Points in an inch
        /// </summary>
        private const double POINTSPERINCH = 72;

        /// <summary>
        /// Text that wraps on several lines in a strip of an A4 page
        /// </summary>
        private const string LONGTEXT =
            "Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna "
            + "aliqua. Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat.";

        /// <summary>
        /// Folder of the test pages of the headers and footers
        /// </summary>
        private const string HEADERFOOTERFOLDER = "HeaderFooter";

        /// <summary>
        /// HTML header with image, canvas, scripts and the classes of variables and of a replacement
        /// </summary>
        private const string HEADERFILE = "header.html";

        /// <summary>
        /// Name of the replacement of the HTML header
        /// </summary>
        private const string CUSTOMERREPLACEMENT = "customer";

        #endregion

        #region Methods

        #region Documents and dimensions

        /// <summary>
        /// Only the active headers, with texts, line or HTML document, of the objects that are not covers have a document to
        /// load
        /// </summary>
        /// <param name="cover">True for a cover</param>
        /// <param name="text">Text of the header; null for none</param>
        /// <param name="line">Line of the header</param>
        /// <param name="html">True to set an HTML document</param>
        /// <param name="expected">Expected result</param>
        [TestMethod]
        [DataRow(false, "[page]", false, false, true)]
        [DataRow(false, null, true, false, true)]
        [DataRow(false, null, false, false, false)]
        [DataRow(false, "", false, false, false)]
        [DataRow(false, null, false, true, true)]
        [DataRow(true, "[page]", true, false, false)]
        [DataRow(true, null, false, true, false)]
        public void HasDocument_Header_ReturnsExpected(bool cover, string? text, bool line, bool html, bool expected)
        {
            // Arrange
            var source     = HtmlSource.FromHtml("<p>PAGE</p>");
            var pageObject = cover ? PdfObjectOptions.Cover(source) : PdfObjectOptions.Page(source);
            pageObject.Header.Center = text;
            pageObject.Header.Line   = line;
            pageObject.Header.Html   = html ? HtmlSource.FromHtml("<p>HEADER</p>") : null;

            // Act
            var result = HeaderFooterRenderer.HasDocument(pageObject, pageObject.Header);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The strip is as wide as the page between the left and right margins, in both orientations
        /// </summary>
        /// <param name="orientation">Orientation of the page</param>
        /// <param name="expected">Expected width in points</param>
        [TestMethod]
        [DataRow(Orientation.Portrait, A4STRIPWIDTH)]
        [DataRow(Orientation.Landscape, (297 - 20) * 72 / 25.4)]
        public void GetStripWidth_A4_ReturnsWidthBetweenMargins(Orientation orientation, double expected)
        {
            // Arrange
            var document = new PdfDocumentOptions { Orientation = orientation };

            // Act
            var width = HeaderFooterRenderer.GetStripWidth(document);

            // Assert
            Assert.AreEqual(expected, width, TOLERANCE);
        }

        /// <summary>
        /// The viewport is as wide as the strip in whole CSS pixels, rounded down and divided by the zoom
        /// </summary>
        /// <param name="zoom">Zoom of the document</param>
        /// <param name="expected">Expected width in CSS pixels</param>
        [TestMethod]
        [DataRow(1.0, 718)]
        [DataRow(0.5, 1436)]
        [DataRow(2.0, 359)]
        public void GetViewportWidth_A4_ReturnsWholePixelsOfStrip(double zoom, int expected)
        {
            // Arrange: 538.58 points, 718.11 CSS pixels
            var document = new PdfDocumentOptions();

            // Act
            var width = HeaderFooterRenderer.GetViewportWidth(document, zoom);

            // Assert
            Assert.AreEqual(expected, width);
        }

        /// <summary>
        /// A page narrower than its margins would give no width: the viewport is at least one pixel wide
        /// </summary>
        [TestMethod]
        public void GetViewportWidth_NoStripWidth_ReturnsOnePixel()
        {
            // Arrange
            var document = new PdfDocumentOptions { PageWidth = Length.Parse("10mm"), PageHeight = Length.Parse("100mm") };

            // Act
            var width = HeaderFooterRenderer.GetViewportWidth(document, 1);

            // Assert
            Assert.AreEqual(1, width);
        }

        /// <summary>
        /// The height of the strip is the height of the content in points with the zoom, plus 1 CSS pixel for the line
        /// </summary>
        /// <param name="contentHeight">Height of the content in CSS pixels</param>
        /// <param name="zoom">Zoom</param>
        /// <param name="line">Line of the strip</param>
        /// <param name="expected">Expected height in points</param>
        [TestMethod]
        [DataRow(20.0, 1.0, false, 15.0)]
        [DataRow(20.0, 1.0, true, 15.75)]
        [DataRow(20.0, 0.5, false, 7.5)]
        [DataRow(0.0, 1.0, true, 0.75)]
        public void GetStripHeight_Content_ReturnsPointsWithZoomAndLine(double contentHeight, double zoom, bool line, double expected)
        {
            // Act
            var height = HeaderFooterRenderer.GetStripHeight(contentHeight, zoom, line);

            // Assert
            Assert.AreEqual(expected, height, TOLERANCE);
        }

        /// <summary>
        /// S4: an HTML document inherits JavaScript delay, console messages and handling of the load errors of the page and of
        /// its resources of the object, without scripts to run and window status
        /// </summary>
        [TestMethod]
        public void CreateLoadOptions_HtmlDocument_InheritsOptionsOfObject()
        {
            // Arrange
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromHtml("<p>HEADER</p>"));
            pageObject.Load.JavaScriptDelay       = TimeSpan.FromSeconds(1.5);
            pageObject.Load.DebugJavaScript       = true;
            pageObject.Load.ErrorHandling         = LoadErrorHandling.Skip;
            pageObject.Load.ResourceErrorHandling = LoadErrorHandling.Abort;
            pageObject.Load.WindowStatus          = "ready";
            pageObject.Load.RunScripts.Add("document.title = 'x'");

            // Act
            var load = HeaderFooterRenderer.CreateLoadOptions(pageObject, pageObject.Header);

            // Assert
            Assert.AreEqual(TimeSpan.FromSeconds(1.5), load.JavaScriptDelay);
            Assert.IsTrue(load.DebugJavaScript);
            Assert.AreEqual(LoadErrorHandling.Skip, load.ErrorHandling);
            Assert.AreEqual(LoadErrorHandling.Abort, load.ResourceErrorHandling);
            Assert.IsNull(load.WindowStatus);
            Assert.IsEmpty(load.RunScripts);
        }

        /// <summary>
        /// The text model is loaded without JavaScript delay and without the load options of the object
        /// </summary>
        [TestMethod]
        public void CreateLoadOptions_TextModel_IgnoresOptionsOfObject()
        {
            // Arrange
            var pageObject = CreatePageObject(header => header.Center = "[page]");
            pageObject.Load.JavaScriptDelay       = TimeSpan.FromSeconds(1.5);
            pageObject.Load.DebugJavaScript       = true;
            pageObject.Load.ErrorHandling         = LoadErrorHandling.Skip;
            pageObject.Load.ResourceErrorHandling = LoadErrorHandling.Abort;
            pageObject.Load.WindowStatus          = "ready";

            // Act
            var load = HeaderFooterRenderer.CreateLoadOptions(pageObject, pageObject.Header);

            // Assert
            Assert.AreEqual(TimeSpan.Zero, load.JavaScriptDelay);
            Assert.IsFalse(load.DebugJavaScript);
            Assert.AreEqual(LoadErrorHandling.Abort, load.ErrorHandling);
            Assert.AreEqual(LoadErrorHandling.Ignore, load.ResourceErrorHandling);
            Assert.IsNull(load.WindowStatus);
        }

        /// <summary>
        /// S4: an HTML document inherits JavaScript, background, media type and zoom of the object, without user style sheet
        /// </summary>
        [TestMethod]
        public void CreateWebOptions_HtmlDocument_InheritsOptionsOfObject()
        {
            // Arrange
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromHtml("<p>HEADER</p>"));
            pageObject.Web.EnableJavaScript = false;
            pageObject.Web.Background       = false;
            pageObject.Web.MediaType        = MediaType.Print;
            pageObject.Web.Zoom             = 1.5;
            pageObject.Web.UserStyleSheet   = "user.css";

            // Act
            var web = HeaderFooterRenderer.CreateWebOptions(pageObject, pageObject.Header);

            // Assert
            Assert.IsFalse(web.EnableJavaScript);
            Assert.IsFalse(web.Background);
            Assert.AreEqual(MediaType.Print, web.MediaType);
            Assert.AreEqual(1.5, web.Zoom, TOLERANCE);
            Assert.IsNull(web.UserStyleSheet);
        }

        /// <summary>
        /// The text model is rendered with zoom 1 and without background, whatever the rendering options of the object
        /// </summary>
        [TestMethod]
        public void CreateWebOptions_TextModel_IgnoresOptionsOfObject()
        {
            // Arrange
            var pageObject = CreatePageObject(header => header.Center = "[page]");
            pageObject.Web.MediaType      = MediaType.Print;
            pageObject.Web.Zoom           = 1.5;
            pageObject.Web.UserStyleSheet = "user.css";

            // Act
            var web = HeaderFooterRenderer.CreateWebOptions(pageObject, pageObject.Header);

            // Assert
            Assert.IsTrue(web.EnableJavaScript);
            Assert.IsFalse(web.Background);
            Assert.AreEqual(MediaType.Screen, web.MediaType);
            Assert.AreEqual(1, web.Zoom, TOLERANCE);
            Assert.IsNull(web.UserStyleSheet);
        }

        /// <summary>
        /// An HTML document inherits the request options of the object, except the POST fields; the options of the document
        /// are a copy
        /// </summary>
        [TestMethod]
        public void CreateRequestOptions_HtmlDocument_InheritsOptionsWithoutPost()
        {
            // Arrange
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromHtml("<p>HEADER</p>"));
            var requests   = pageObject.Requests;
            requests.Headers["X-Test"] = "value";
            requests.PropagateHeaders  = true;
            requests.UserName          = "user";
            requests.Password          = "password";
            requests.LocalFileAccess   = true;
            requests.LoadImages        = false;
            requests.AllowedPaths.Add("shared");
            requests.PostFields.Add(PostField.Text("field", "value"));

            // Act
            var inherited = HeaderFooterRenderer.CreateRequestOptions(pageObject, pageObject.Header);

            // Assert
            Assert.AreNotSame(requests, inherited);
            Assert.AreEqual("value", inherited.Headers["x-test"]);
            Assert.IsTrue(inherited.PropagateHeaders);
            Assert.AreEqual("user", inherited.UserName);
            Assert.AreEqual("password", inherited.Password);
            Assert.IsTrue(inherited.LocalFileAccess);
            Assert.IsFalse(inherited.LoadImages);
            CollectionAssert.AreEqual(new[] { "shared" }, inherited.AllowedPaths.ToArray());
            Assert.IsEmpty(inherited.PostFields);
        }

        /// <summary>
        /// The text model is loaded with the default request options, whatever the options of the object
        /// </summary>
        [TestMethod]
        public void CreateRequestOptions_TextModel_IgnoresOptionsOfObject()
        {
            // Arrange
            var pageObject = CreatePageObject(header => header.Center = "[page]");
            pageObject.Requests.Headers["X-Test"] = "value";
            pageObject.Requests.LoadImages        = false;

            // Act
            var requests = HeaderFooterRenderer.CreateRequestOptions(pageObject, pageObject.Header);

            // Assert
            Assert.IsEmpty(requests.Headers);
            Assert.IsTrue(requests.LoadImages);
            Assert.IsFalse(requests.LocalFileAccess);
        }

        #endregion

        #region Blocks of strips

        /// <summary>
        /// The objects that share a document are split into blocks of consecutive objects with at most the maximum number of
        /// strips; an object with more pages is split into blocks of its own (intervento 015), the last one also when shorter
        /// </summary>
        /// <param name="pageCounts">Pages of each object</param>
        /// <param name="expected">Expected blocks, as the slices of their objects separated by commas, blocks by bars; each
        /// slice as index of the object, first page and number of pages</param>
        [TestMethod]
        [DataRow(new[] { 3 }, "0:0+3")]
        [DataRow(new[] { 4, 6 }, "0:0+4,1:0+6")]
        [DataRow(new[] { 4, 6, 1 }, "0:0+4,1:0+6|2:0+1")]
        [DataRow(new[] { 2, 15, 3, 3, 3, 3 }, "0:0+2|1:0+10|1:10+5|2:0+3,3:0+3,4:0+3|5:0+3")]
        [DataRow(new[] { 12 }, "0:0+10|0:10+2")]
        [DataRow(new[] { 20 }, "0:0+10|0:10+10")]
        [DataRow(new[] { 0, 3 }, "0:0+0,1:0+3")]
        public void SplitIntoBlocks_ObjectsOfPages_KeepsBlocksWithinMaximum(int[] pageCounts, string expected)
        {
            // Arrange: blocks of at most 10 strips
            var objects = pageCounts
                .Select(pageCount => new StripObject(new HeaderFooterOptions(), CreateValues(pageCount, "Title"), "object"))
                .ToList();

            // Act
            var blocks = HeaderFooterRenderer.SplitIntoBlocks(objects, 10);

            // Assert
            var result = string.Join("|", blocks.Select(block => string.Join(",",
                block.Select(slice => $"{slice.ObjectIndex}:{slice.FirstPage}+{slice.PageCount}"))));
            Assert.AreEqual(expected, result);
            Assert.IsTrue(blocks.SelectMany(block => block).All(slice => ReferenceEquals(objects[slice.ObjectIndex], slice.Object)));
        }

        #endregion

        #region Text model

        /// <summary>
        /// A text header of one line is about as high as the line of its font; the line adds 0.75 points; a line break doubles
        /// the height
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_TextHeader_MeasuresLinesOfFont()
        {
            // Arrange
            var oneLine   = CreatePageObject(header => header.Right = "[page]/[topage]");
            var withLine  = CreatePageObject(header => { header.Right = "[page]/[topage]"; header.Line = true; });
            var twoLines  = CreatePageObject(header => header.Left = "[title]\n[date]");
            var largeFont = CreatePageObject(header => { header.Right = "[page]"; header.FontSize = 24; });

            // Act
            var oneLineHeight   = await LoadAndMeasureAsync(oneLine);
            var withLineHeight  = await LoadAndMeasureAsync(withLine);
            var twoLinesHeight  = await LoadAndMeasureAsync(twoLines);
            var largeFontHeight = await LoadAndMeasureAsync(largeFont);

            // Assert: the normal line height of Arial (and of Liberation Sans) is about 1.15 times the font size
            Assert.IsTrue(oneLineHeight > 12 && oneLineHeight < 12 * 1.3, $"Height of one line: {oneLineHeight}");
            Assert.AreEqual(oneLineHeight + HeaderFooterRenderer.LINETHICKNESS, withLineHeight, TOLERANCE);
            Assert.AreEqual(2 * oneLineHeight, twoLinesHeight, MEASURETOLERANCE);
            Assert.AreEqual(2 * oneLineHeight, largeFontHeight, MEASURETOLERANCE);
        }

        /// <summary>
        /// A header with the line only has no content: its strip is as high as the line
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_LineOnly_MeasuresLine()
        {
            // Arrange
            var pageObject = CreatePageObject(header => header.Line = true);

            // Act
            var height = await LoadAndMeasureAsync(pageObject);

            // Assert
            Assert.AreEqual(HeaderFooterRenderer.LINETHICKNESS, height, TOLERANCE);
        }

        /// <summary>
        /// The text model does not depend on the rendering options of the object: zoom, user style sheet (whose missing file
        /// would give a warning) and JavaScript delay are not applied
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_TextHeaderOfObjectWithRenderingOptions_IgnoresThem()
        {
            // Arrange
            var plain    = CreatePageObject(header => header.Center = "[page]");
            var rendered = CreatePageObject(header => header.Center = "[page]");
            rendered.Web.Zoom             = 2;
            rendered.Web.UserStyleSheet   = "missing-style-sheet.css";
            rendered.Load.JavaScriptDelay = TimeSpan.FromSeconds(30);

            // Act
            var plainHeight    = await LoadAndMeasureAsync(plain);
            var stopwatch      = Stopwatch.StartNew();
            var renderedHeight = await LoadAndMeasureAsync(rendered);
            stopwatch.Stop();

            // Assert
            Assert.AreEqual(plainHeight, renderedHeight, TOLERANCE);
            Assert.IsLessThan(10, stopwatch.Elapsed.TotalSeconds);
        }

        /// <summary>
        /// V2: the height of a text that wraps on several lines, measured on screen with the viewport in whole pixels, is the
        /// printed height within 1 point: the text printed on the exact width of the strip fits in a page 1 point higher than
        /// the strip, and does not fit in a page 2 points lower
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_WrappedText_MeasuresPrintedHeight()
        {
            // Arrange
            var document   = new PdfDocumentOptions();
            var pageObject = CreatePageObject(header => { header.Left = LONGTEXT; header.Center = "[page]"; header.Right = LONGTEXT; });
            document.Objects.Add(pageObject);
            var context = await TestBrowser.GetHost().CreateContextAsync();
            int fittingPages;
            int shorterPages;
            double height;

            try
            {
                var header = await LoadHeaderFooterAsync(context, document, pageObject, HeaderFooterPosition.Header,
                    NoKnownValues(), (level, message) => { }, CancellationToken.None);

                Assert.IsNotNull(header);
                height = header.GetHeight(pageObject.Header);

                // Act
                var width = HeaderFooterRenderer.GetStripWidth(document);
                fittingPages = CountPages(await PrintAsync(header.Page, width, height + MEASURETOLERANCE, 1));
                shorterPages = CountPages(await PrintAsync(header.Page, width, height - 2 * MEASURETOLERANCE, 1));
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert: several lines of 12 points
            Assert.IsTrue(height > 3 * 12, $"Height: {height}");
            Assert.AreEqual(1, fittingPages);
            Assert.AreEqual(2, shorterPages);
        }

        #endregion

        #region Tab of the text models

        /// <summary>
        /// Intervention 016, V1: text models with different titles, font sizes and positions are loaded in a single tab, and each
        /// is measured as in a tab of its own
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_TextModelsInSharedTab_MeasuresAsInOwnTabs()
        {
            // Arrange: a short title, a title that wraps, a footer with a larger font
            var document = new PdfDocumentOptions();
            var keys     = CreateTemplateVariantKeys();
            var context  = await TestBrowser.GetHost().CreateContextAsync();
            var shared   = new List<HeaderFooterDocument?>();
            var own      = new List<HeaderFooterDocument?>();
            int tabCount;

            try
            {
                // Act
                var templates = new TemplateTab(context, document);

                foreach (var key in keys)
                {
                    shared.Add(await HeaderFooterRenderer.LoadAsync(context, document, templates, key, "shared",
                        (level, message) => { }, CancellationToken.None));
                }

                tabCount = (await context.PagesAsync()).Length;

                foreach (var key in keys)
                {
                    own.Add(await HeaderFooterRenderer.LoadAsync(context, document, new TemplateTab(context, document), key,
                        "own", (level, message) => { }, CancellationToken.None));
                }
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.AreEqual(1, tabCount);
            Assert.IsTrue(shared.All(headerFooter => headerFooter != null && headerFooter.Templates != null));
            Assert.IsTrue(shared.All(headerFooter => ReferenceEquals(headerFooter!.Page, shared[0]!.Page)));
            Assert.IsGreaterThan(shared[0]!.ContentHeight * 2, shared[1]!.ContentHeight);
            Assert.IsGreaterThan(shared[0]!.ContentHeight, shared[2]!.ContentHeight);

            for (var index = 0; index < keys.Count; index++)
            {
                Assert.AreEqual(own[index]!.ContentHeight, shared[index]!.ContentHeight, TOLERANCE, $"Variant {index}");
            }
        }

        /// <summary>
        /// Intervention 016, V1: each variant of the tab of the text models is shown again for its printing, also after the
        /// replication of another variant, and prints its own strips with its measured height
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_VariantsInSharedTab_PrintsEachVariant()
        {
            // Arrange: two texts that differ in the fixed text, loaded in the same tab
            var document = new PdfDocumentOptions();
            var first    = CreatePageObject(header => header.Left = "FIRSTVARIANT[page]");
            var second   = CreatePageObject(header => { header.Left = "SECONDVARIANT[page]"; header.FontSize = 20; });
            var context  = await TestBrowser.GetHost().CreateContextAsync();
            var texts    = new List<string>();
            var heights  = new List<(double Strip, double Page)>();

            try
            {
                var templates    = new TemplateTab(context, document);
                var firstHeader  = await LoadHeaderFooterAsync(context, document, templates, first);
                var secondHeader = await LoadHeaderFooterAsync(context, document, templates, second);

                // Act: the first variant after the loading of the second, then the second, then the first again
                foreach (var (headerFooter, pageObject) in new[] { (firstHeader, first), (secondHeader, second), (firstHeader, first) })
                {
                    var strips = await HeaderFooterRenderer.PrintAsync(headerFooter, document,
                        new[] { new StripObject(pageObject.Header, CreateValues(2, "Title"), pageObject.Description) },
                        (level, message) => { }, CancellationToken.None);

                    using (var reader = TestPdf.Open(strips[0]!.Parts[0].Pdf))
                    {
                        texts.Add(string.Join(" ", reader.GetPages().Select(page => page.Text)));
                        heights.Add((strips[0]!.Height, reader.GetPage(1).Height));
                    }
                }
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            CollectionAssert.AreEqual(new[]
            {
                "FIRSTVARIANT1 FIRSTVARIANT2", "SECONDVARIANT1 SECONDVARIANT2", "FIRSTVARIANT1 FIRSTVARIANT2",
            }, texts);
            Assert.IsGreaterThan(heights[0].Strip, heights[1].Strip);

            foreach (var (strip, page) in heights)
            {
                Assert.AreEqual(strip, page, ROUNDINGTOLERANCE);
            }
        }

        /// <summary>
        /// A variant cancelled while waiting for the tab of the text models does not take it: the tab stays available to the
        /// other variants
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_CancelledWhileWaitingForSharedTab_LeavesTabAvailable()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var keys     = CreateTemplateVariantKeys();
            var context  = await TestBrowser.GetHost().CreateContextAsync();
            HeaderFooterDocument? loaded;

            try
            {
                var templates = new TemplateTab(context, document);
                await templates.AcquireAsync(keys[0], (level, message) => { }, CancellationToken.None);

                using (var cancellation = new CancellationTokenSource())
                {
                    var waiting = HeaderFooterRenderer.LoadAsync(context, document, templates, keys[1], "waiting",
                        (level, message) => { }, cancellation.Token);

                    // Act
                    cancellation.Cancel();
                    await Assert.ThrowsAsync<OperationCanceledException>(() => waiting);
                }

                templates.Release();
                loaded = await HeaderFooterRenderer.LoadAsync(context, document, templates, keys[1], "after",
                    (level, message) => { }, CancellationToken.None);
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.IsNotNull(loaded);
            Assert.IsGreaterThan(0, loaded.ContentHeight);
        }

        #endregion

        #region Measure of HTML bodies

        /// <summary>
        /// The height of the content of the body contains the margins of its children and its floats, not the margins of the
        /// body, whatever its display; absolutely positioned elements are not counted
        /// </summary>
        /// <param name="body">Attributes and content of the body</param>
        /// <param name="expected">Expected height in CSS pixels</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("<body style=\"margin: 30px\"><p style=\"margin: 10px 0; height: 50px\"></p></body>", 70.0)]
        [DataRow("<body style=\"margin: 30px; display: flex\"><p style=\"margin: 10px 0; height: 50px\"></p></body>", 70.0)]
        [DataRow("<body style=\"padding: 5px\"><div style=\"float: left; width: 10px; height: 40px\"></div></body>", 50.0)]
        [DataRow("<body><div style=\"position: absolute; height: 300px\"></div><div style=\"height: 25px\"></div></body>", 25.0)]
        [DataRow("<body></body>", 0.0)]
        public async Task MeasureAsync_Body_ReturnsHeightOfContent(string body, double expected)
        {
            // Act
            var height = await MeasureHtmlAsync("<!DOCTYPE html><html><head></head>" + body + "</html>", true);

            // Assert
            Assert.AreEqual(expected, height.Height, TOLERANCE);
        }

        /// <summary>
        /// The measure works with the JavaScript of the page disabled and restores the inline style of the body
        /// </summary>
        /// <param name="enableJavaScript">JavaScript of the page</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task MeasureAsync_JavaScriptOfPage_MeasuresAndRestoresStyle(bool enableJavaScript)
        {
            // Arrange
            var html = "<!DOCTYPE html><html><head></head><body style=\"color: red\"><div style=\"height: 33px\"></div></body></html>";

            // Act
            var result = await MeasureHtmlAsync(html, enableJavaScript);

            // Assert
            Assert.AreEqual(33, result.Height, TOLERANCE);
            Assert.AreEqual("color: red;", result.Style);
        }

        #endregion

        #region Strips

        /// <summary>
        /// The copies higher than the strip by more than half a pixel are clipped
        /// </summary>
        [TestMethod]
        public void FindClippedPages_Heights_ReturnsPagesHigherThanStrip()
        {
            // Arrange
            var heights = new[] { 10.0, 10.4, 10.6, 30.0, 9.0 };

            // Act
            var pages = HeaderFooterRenderer.FindClippedPages(heights, 10);

            // Assert
            CollectionAssert.AreEqual(new[] { 3, 4 }, pages.ToArray());
        }

        /// <summary>
        /// The pages are listed as ranges of consecutive numbers
        /// </summary>
        /// <param name="pages">Page numbers in ascending order</param>
        /// <param name="expected">Expected text</param>
        [TestMethod]
        [DataRow(new[] { 1, 2, 3, 5, 7, 8 }, "1-3, 5, 7-8")]
        [DataRow(new[] { 4 }, "4")]
        [DataRow(new int[0], "")]
        public void FormatPageRanges_Pages_ReturnsRanges(int[] pages, string expected)
        {
            // Act
            var text = HeaderFooterRenderer.FormatPageRanges(pages);

            // Assert
            Assert.AreEqual(expected, text);
        }

        /// <summary>
        /// V1, V3: the text model prints one strip for each page with the values of the page, on pages as wide and high as the
        /// strip (the browser rounds them up to 1/300 of an inch), without background
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_TextHeader_PrintsOneStripPerPageWithValues()
        {
            // Arrange
            var pageObject = CreatePageObject(header => { header.Left = "[title]"; header.Right = "[page]/[topage]"; });
            var values     = CreateValues(3, "Title");

            // Act
            var result = await LoadAndPrintAsync(pageObject, HeaderFooterPosition.Header, values);

            // Assert
            Assert.IsNotNull(result.Strip);
            Assert.HasCount(1, result.Strip.Parts);
            Assert.IsEmpty(result.Warnings);

            using (var reader = TestPdf.Open(result.Strip.Parts[0].Pdf))
            {
                Assert.AreEqual(3, reader.NumberOfPages);

                foreach (var page in reader.GetPages())
                {
                    Assert.AreEqual($"Title{page.Number}/3", page.Text);
                    Assert.AreEqual(A4STRIPWIDTH, page.Width, ROUNDINGTOLERANCE);
                    Assert.AreEqual(result.Strip.Height, page.Height, ROUNDINGTOLERANCE);
                    Assert.IsGreaterThanOrEqualTo(result.Strip.Height, page.Height);
                    Assert.IsFalse(page.Paths.Any(path => path.IsFilled), "The strip has a filled area");
                }
            }
        }

        /// <summary>
        /// A header with the line only has nothing to print: its strip has the line and no PDF
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_LineOnly_ReturnsStripWithoutPdf()
        {
            // Arrange
            var pageObject = CreatePageObject(header => { header.Line = true; header.Spacing = Length.Parse("2mm"); });

            // Act
            var result = await LoadAndPrintAsync(pageObject, HeaderFooterPosition.Header, CreateValues(2, "Title"));

            // Assert
            Assert.IsNotNull(result.Strip);
            Assert.IsEmpty(result.Strip.Parts);
            Assert.IsTrue(result.Strip.Line);
            Assert.AreEqual(0, result.Strip.Height, TOLERANCE);
            Assert.AreEqual(2 * TestPdf.POINTSPERMILLIMETER, result.Strip.Spacing, TOLERANCE);
        }

        /// <summary>
        /// A value that wraps on more lines than the measured name is clipped, with a warning that lists its pages; the strip
        /// keeps the measured height
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_ValueHigherThanStrip_ClipsWithWarning()
        {
            // Arrange
            var pageObject = CreatePageObject(header => header.Left = "[note]");
            pageObject.Replacements["note"] = "short";
            var values = CreateValues(4, "Title");
            ((Dictionary<string, string>)values[1])["note"] = LONGTEXT;
            ((Dictionary<string, string>)values[2])["note"] = LONGTEXT;

            // Act
            var result = await LoadAndPrintAsync(pageObject, HeaderFooterPosition.Header, values);

            // Assert
            Assert.HasCount(1, result.Warnings);
            Assert.Contains("2-3", result.Warnings[0]);

            using (var reader = TestPdf.Open(result.Strip!.Parts[0].Pdf))
            {
                Assert.AreEqual(4, reader.NumberOfPages);
                Assert.AreEqual(result.Strip.Height, reader.GetPage(2).Height, ROUNDINGTOLERANCE);
            }
        }

        /// <summary>
        /// Interventions 007 and 008: a document shared by two objects is printed once, in a single PDF with the strips of all
        /// the objects in order; each object receives the PDF from its first page, with its own spacing and line; a value
        /// clipped only in the second object gives one warning, with the description of that object and its own pages
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_ObjectsSharingDocument_PrintsStripsOfAllObjectsInOnePdf()
        {
            // Arrange: the first object has one page, the second three, the second of which with a long value
            var document = new PdfDocumentOptions();
            var first    = CreatePageObject(header => header.Left = "[note]");
            var second   = CreatePageObject(header =>
            {
                header.Left    = "[note]";
                header.Line    = true;
                header.Spacing = new Length(2, LengthUnit.Millimeter);
            });
            var values   = CreateValues(3, "Title", "note", "short");
            first.Replacements["note"]  = "short";
            second.Replacements["note"] = "short";
            ((Dictionary<string, string>)values[1])["note"] = LONGTEXT;
            document.Objects.Add(first);
            document.Objects.Add(second);
            var warnings = new ConcurrentQueue<string>();
            var context  = await TestBrowser.GetHost().CreateContextAsync();
            IReadOnlyList<PrintedStrip?> strips;

            try
            {
                var key = HeaderFooterRenderer.CreateKey(first, HeaderFooterPosition.Header, NoKnownValues());

                Assert.AreEqual(key, HeaderFooterRenderer.CreateKey(second, HeaderFooterPosition.Header, NoKnownValues()));

                var header = await HeaderFooterRenderer.LoadAsync(context, document, new TemplateTab(context, document), key, "first",
                    (level, message) => { }, CancellationToken.None);

                Assert.IsNotNull(header);

                // Act
                strips = await HeaderFooterRenderer.PrintAsync(header, document, new[]
                {
                    new StripObject(first.Header, CreateValues(1, "Title", "note", "short"), "FIRSTOBJECT"),
                    new StripObject(second.Header, values, "SECONDOBJECT"),
                }, (level, message) =>
                {
                    if (level == MessageLevel.Warning)
                    {
                        warnings.Enqueue(message);
                    }
                }, CancellationToken.None);
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.HasCount(2, strips);
            Assert.IsNotNull(strips[0]);
            Assert.IsNotNull(strips[1]);
            Assert.HasCount(1, strips[0]!.Parts);
            Assert.HasCount(1, strips[1]!.Parts);
            Assert.AreSame(strips[0]!.Parts[0].Pdf, strips[1]!.Parts[0].Pdf);
            Assert.AreEqual(0, strips[0]!.Parts[0].FirstPage);
            Assert.AreEqual(1, strips[1]!.Parts[0].FirstPage);
            Assert.IsFalse(strips[0]!.Line);
            Assert.IsTrue(strips[1]!.Line);
            Assert.AreEqual(0, strips[0]!.Spacing, TOLERANCE);
            Assert.AreEqual(2 * 72 / 25.4, strips[1]!.Spacing, TOLERANCE);
            var expectedWarning = string.Format(CultureInfo.CurrentCulture, Messages.HeaderClipped, "SECONDOBJECT", "2");
            CollectionAssert.AreEqual(new[] { expectedWarning }, warnings.ToArray());

            using (var reader = TestPdf.Open(strips[0]!.Parts[0].Pdf))
            {
                Assert.AreEqual(4, reader.NumberOfPages);
            }
        }

        /// <summary>
        /// Intervento 015: an object with more pages than a block receives its strips in a part for each block, each with its
        /// own PDF, with the page numbers of its pages
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_ObjectLongerThanBlock_PrintsStripsInSeveralParts()
        {
            // Arrange: one page more than a block
            var pageCount  = HeaderFooterRenderer.MAXIMUMSTRIPSPERPRINT + 1;
            var pageObject = CreatePageObject(header => header.Right = "[page]/[topage]");

            // Act
            var result = await LoadAndPrintAsync(pageObject, HeaderFooterPosition.Header, CreateValues(pageCount, "Title"));

            // Assert
            Assert.IsNotNull(result.Strip);
            Assert.IsEmpty(result.Warnings);
            var parts = result.Strip.Parts;
            Assert.HasCount(2, parts);
            Assert.AreNotSame(parts[0].Pdf, parts[1].Pdf);
            Assert.AreEqual(0, parts[0].ObjectPage);
            Assert.AreEqual(HeaderFooterRenderer.MAXIMUMSTRIPSPERPRINT, parts[1].ObjectPage);
            Assert.AreEqual(0, parts[1].FirstPage);

            using (var reader = TestPdf.Open(parts[0].Pdf))
            {
                Assert.AreEqual(HeaderFooterRenderer.MAXIMUMSTRIPSPERPRINT, reader.NumberOfPages);
                Assert.AreEqual($"1/{pageCount}", reader.GetPage(1).Text);
                Assert.AreEqual($"{pageCount - 1}/{pageCount}", reader.GetPage(reader.NumberOfPages).Text);
            }

            using (var reader = TestPdf.Open(parts[1].Pdf))
            {
                Assert.AreEqual(1, reader.NumberOfPages);
                Assert.AreEqual($"{pageCount}/{pageCount}", reader.GetPage(1).Text);
            }
        }

        /// <summary>
        /// Intervento 009: a long value known before the printing is measured, so the strip holds all its lines without
        /// clipping; the shorter text of another column stands on the last line of the value in a header, against the content
        /// below, and on its first line in a footer
        /// </summary>
        /// <param name="isHeader">True for a header, false for a footer</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task PrintAsync_LongKnownValue_MeasuresValueAndAlignsColumnsTowardsContent(bool isHeader)
        {
            // Arrange
            var position    = isHeader ? HeaderFooterPosition.Header : HeaderFooterPosition.Footer;
            var pageObject  = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>"));
            var options     = isHeader ? pageObject.Header : pageObject.Footer;
            options.Left    = "[webpage]";
            options.Right   = "[page]/[topage]";
            var knownValues = new Dictionary<string, string> { [PageVariables.WEBPAGE] = LONGTEXT };
            var values      = CreateValues(2, "Title", PageVariables.WEBPAGE, LONGTEXT);

            // Act
            var result = await LoadAndPrintAsync(pageObject, position, values, knownValues);

            // Assert: the value wraps on several lines of 12 points, all printed
            Assert.IsEmpty(result.Warnings);
            Assert.IsGreaterThan(3 * 12, result.Strip!.Height);

            using (var reader = TestPdf.Open(result.Strip.Parts[0].Pdf))
            {
                var words    = reader.GetPage(1).GetWords().ToList();
                var number   = words.Single(word => word.Text == "1/2");
                var first    = words.Single(word => word.Text == "Lorem");
                var last     = words.Single(word => word.Text == "consequat.");
                var expected = isHeader ? last : first;

                Assert.AreEqual(expected.Letters[0].StartBaseLine.Y, number.Letters[0].StartBaseLine.Y, MEASURETOLERANCE);
            }
        }

        /// <summary>
        /// The copies of an HTML body keep the layout of the body (padding, flex) and have the height of the measure; in
        /// containers higher than the content, the header copies touch the bottom of their container, the footer copies its top
        /// </summary>
        /// <param name="isHeader">True for a header, false for a footer</param>
        /// <param name="expectedTop">Expected top of the content in its container, in CSS pixels</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true, CONTAINEREXCESS)]
        [DataRow(false, 0.0)]
        public async Task ReplicateAsync_HtmlBody_KeepsLayoutAndHeightOfMeasure(bool isHeader, double expectedTop)
        {
            // Arrange
            var html     = "<!DOCTYPE html><html><head></head><body style=\"margin: 20px; padding: 4px; display: flex; gap: 6px\">"
                + "<p class=\"page\" style=\"margin: 10px 0; line-height: 20px\">0</p><div style=\"height: 30px; width: 30px\"></div></body></html>";
            var position = isHeader ? HeaderFooterPosition.Header : HeaderFooterPosition.Footer;
            var context  = await TestBrowser.GetHost().CreateContextAsync();
            IReadOnlyList<double> heights;
            double measured;
            string layout;

            try
            {
                var page = await context.NewPageAsync();
                await page.SetContentAsync(html);
                measured = await HeaderFooterRenderer.MeasureAsync(page, CancellationToken.None);
                var key      = new HeaderFooterKey(position, false, HtmlSource.FromHtml(html), new LoadOptions(), new WebOptions(),
                    new RequestOptions());
                var document = new HeaderFooterDocument(key, page, null, measured + CONTAINEREXCESS);

                // Act
                heights = await HeaderFooterRenderer.ReplicateAsync(document, CreateValues(2, "Title"), CancellationToken.None);
                layout  = await page.EvaluateExpressionAsync<string>(
                    "Array.from(document.querySelectorAll('body > div')).map(c => c.firstElementChild.getBoundingClientRect().top"
                    + " - c.getBoundingClientRect().top + ':' + getComputedStyle(c.firstElementChild).display + ':'"
                    + " + c.querySelector('.page').textContent).join(' ')");
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert: paragraph of 20 pixels with margins of 10, higher than the block of 30, and 8 pixels of padding
            Assert.AreEqual(48, measured, TOLERANCE);
            CollectionAssert.AreEqual(new[] { measured, measured }, heights.ToArray());
            var top = expectedTop.ToString(CultureInfo.InvariantCulture);
            Assert.AreEqual($"{top}:flex:1 {top}:flex:2", layout);
        }

        #endregion

        #region HTML documents

        /// <summary>
        /// V2: the height of an HTML document measured on screen, with the viewport in whole pixels divided by the zoom, is the
        /// printed height within 1 point, for text on several lines, tables and images, with and without zoom: the document
        /// printed on the exact width of the strip fits in a page 1 point higher than the strip, and does not fit in a page 2
        /// points lower
        /// </summary>
        /// <param name="body">Content of the body</param>
        /// <param name="zoom">Zoom of the object</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("<p style=\"margin: 0; padding: 6px 0\">" + LONGTEXT + " " + LONGTEXT + "</p>", 1.0)]
        [DataRow("<p style=\"margin: 0; padding: 6px 0\">" + LONGTEXT + " " + LONGTEXT + "</p>", 1.37)]
        [DataRow("<table style=\"width: 100%; border-collapse: collapse\"><tr><td style=\"border: 1px solid\">A</td><td>"
            + LONGTEXT + "</td></tr><tr><td style=\"padding: 7px\">B</td><td>C</td></tr></table>", 1.0)]
        [DataRow("<table style=\"width: 100%; border-collapse: collapse\"><tr><td style=\"border: 1px solid\">A</td><td>"
            + LONGTEXT + "</td></tr><tr><td style=\"padding: 7px\">B</td><td>C</td></tr></table>", 0.63)]
        [DataRow("<p style=\"margin: 0\"><img src=\"logo.svg\" width=\"80\" height=\"37\" alt=\"\"> IMAGE</p>", 1.0)]
        [DataRow("<p style=\"margin: 0\"><img src=\"logo.svg\" width=\"80\" height=\"37\" alt=\"\"> IMAGE</p>", 1.6)]
        public async Task LoadAsync_HtmlDocument_MeasuresPrintedHeight(string body, double zoom)
        {
            // Arrange
            var html       = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><style>html, body { margin: 0; }"
                + " body { font: 13px/1.3 serif; }</style></head><body>" + body + "</body></html>";
            var document   = new PdfDocumentOptions();
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromHtml(html, GetHeaderFooterPagePath(string.Empty)));
            pageObject.Web.Zoom = zoom;
            document.Objects.Add(pageObject);
            var context = await TestBrowser.GetHost().CreateContextAsync();
            int fittingPages;
            int shorterPages;
            double height;

            try
            {
                var header = await LoadHeaderFooterAsync(context, document, pageObject, HeaderFooterPosition.Header,
                    NoKnownValues(), (level, message) => { }, CancellationToken.None);

                Assert.IsNotNull(header);
                height = header.GetHeight(pageObject.Header);

                // Act
                var width = HeaderFooterRenderer.GetStripWidth(document);
                fittingPages = CountPages(await PrintAsync(header.Page, width, height + MEASURETOLERANCE, zoom));
                shorterPages = CountPages(await PrintAsync(header.Page, width, height - 2 * MEASURETOLERANCE, zoom));
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.IsTrue(height > 20 * zoom, $"Height: {height}");
            Assert.AreEqual(1, fittingPages);
            Assert.AreEqual(2, shorterPages);
        }

        /// <summary>
        /// V6: the strips of an HTML document receive the values of the variables and of the replacements in the elements with
        /// their class; the scripts of the document ran once, at the loading, and the images and the canvases are printed on
        /// every strip
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_HtmlDocument_FillsClassesOfVariablesAndReplacements()
        {
            // Arrange
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromFile(GetHeaderFooterPagePath(HEADERFILE)));
            pageObject.Replacements[CUSTOMERREPLACEMENT] = "ACME";
            var values = CreateValues(3, "Title", CUSTOMERREPLACEMENT, "ACME");

            // Act
            var result = await LoadAndPrintAsync(pageObject, HeaderFooterPosition.Header, values);

            // Assert: the logo is drawn as a filled path, the canvas as an image
            Assert.IsNotNull(result.Strip);
            Assert.HasCount(1, result.Strip.Parts);
            Assert.IsEmpty(result.Warnings);

            using (var reader = TestPdf.Open(result.Strip.Parts[0].Pdf))
            {
                Assert.AreEqual(3, reader.NumberOfPages);

                foreach (var page in reader.GetPages())
                {
                    Assert.AreEqual($"PAGE{page.Number}OF3CUSTOMERACMERUNS1", page.Text);
                    Assert.AreEqual(1, page.GetImages().Count());
                    Assert.AreEqual(1, page.Paths.Count(path => path.IsFilled));
                }
            }
        }

        /// <summary>
        /// Interventions 007 and 008: a second replication, for the next block of strips, replaces the copies of the first with
        /// copies of the content as it was loaded, with the values of the new pages and the drawing of the canvases
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ReplicateAsync_CalledAgain_ReplacesCopiesFromLoadedContent()
        {
            // Arrange
            var document   = new PdfDocumentOptions();
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromFile(GetHeaderFooterPagePath(HEADERFILE)));
            document.Objects.Add(pageObject);
            var context = await TestBrowser.GetHost().CreateContextAsync();
            IReadOnlyList<double> first;
            IReadOnlyList<double> second;
            string state;

            try
            {
                var header = await LoadHeaderFooterAsync(context, document, pageObject, HeaderFooterPosition.Header,
                    NoKnownValues(), (level, message) => { }, CancellationToken.None);

                Assert.IsNotNull(header);

                // Act
                first  = await HeaderFooterRenderer.ReplicateAsync(header, CreateValues(2, "Title"), CancellationToken.None);
                second = await HeaderFooterRenderer.ReplicateAsync(header, CreateValues(3, "Title"), CancellationToken.None);
                state  = await header.Page.EvaluateExpressionAsync<string>(
                    "Array.from(document.body.children).map(c => "
                    + "c.querySelector('canvas').getContext('2d').getImageData(8, 8, 1, 1).data[0] + ':' "
                    + "+ c.querySelector('.page').textContent).join(' ')");
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.HasCount(2, first);
            CollectionAssert.AreEqual(new[] { first[0], first[0], first[0] }, second.ToArray());
            Assert.AreEqual("255:1 255:2 255:3", state);
        }

        /// <summary>
        /// V6: the replication does not run the scripts of the document again and copies the drawing of the canvases, with the
        /// JavaScript of the page enabled; with the JavaScript disabled the scripts never run, the canvas stays blank and the
        /// values of the variables are written anyway
        /// </summary>
        /// <param name="enableJavaScript">JavaScript of the object</param>
        /// <param name="expected">Expected runs of the scripts, red component of the canvases and pages of the copies</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true, "1|RUNS1:255:1 RUNS1:255:2")]
        [DataRow(false, "0|RUNS0:0:1 RUNS0:0:2")]
        public async Task ReplicateAsync_ScriptsAndCanvases_CopiesWithoutRunningScripts(bool enableJavaScript, string expected)
        {
            // Arrange
            var document   = new PdfDocumentOptions();
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromFile(GetHeaderFooterPagePath(HEADERFILE)));
            pageObject.Web.EnableJavaScript = enableJavaScript;
            document.Objects.Add(pageObject);
            var context = await TestBrowser.GetHost().CreateContextAsync();
            string state;

            try
            {
                var header = await LoadHeaderFooterAsync(context, document, pageObject, HeaderFooterPosition.Header,
                    NoKnownValues(), (level, message) => { }, CancellationToken.None);

                Assert.IsNotNull(header);

                // Act
                await HeaderFooterRenderer.ReplicateAsync(header, CreateValues(2, "Title"), CancellationToken.None);
                state = await header.Page.EvaluateExpressionAsync<string>(
                    "(window.runCount || 0) + '|' + Array.from(document.querySelectorAll('body > div')).map(c => "
                    + "c.querySelector('#runs').textContent + ':' "
                    + "+ c.querySelector('canvas').getContext('2d').getImageData(8, 8, 1, 1).data[0] + ':' "
                    + "+ c.querySelector('.page').textContent).join(' ')");
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.AreEqual(expected, state);
        }

        /// <summary>
        /// V6: a fixed element of the document is printed once on each strip, not once for each copy on every page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_FixedElement_PrintsOncePerStrip()
        {
            // Arrange
            var html       = "<!DOCTYPE html><html><head></head><body style=\"margin: 0\"><p style=\"margin: 0\">PAGE<span class=\"page\">0"
                + "</span></p><div style=\"position: fixed; top: 0; right: 0\">FIXEDTOKEN</div></body></html>";
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromHtml(html));

            // Act
            var result = await LoadAndPrintAsync(pageObject, HeaderFooterPosition.Header, CreateValues(3, "Title"));

            // Assert
            using (var reader = TestPdf.Open(result.Strip!.Parts[0].Pdf))
            {
                Assert.AreEqual(3, reader.NumberOfPages);

                foreach (var page in reader.GetPages())
                {
                    Assert.AreEqual($"PAGE{page.Number}FIXEDTOKEN", page.Text);
                }
            }
        }

        /// <summary>
        /// V3: with the background of the object a background color of the document fills the strip; without a color, or
        /// without the background of the object, the strip has no filled area and the page below stays visible
        /// </summary>
        /// <param name="background">Background of the object</param>
        /// <param name="color">True to give the document a background color</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true, true)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        public async Task PrintAsync_HtmlBackground_FillsStripOnlyWithColorAndBackground(bool background, bool color)
        {
            // Arrange
            var style      = color ? " style=\"background: rgb(255, 204, 0)\"" : string.Empty;
            var html       = "<!DOCTYPE html><html" + style + "><head></head><body style=\"margin: 0\"><p style=\"margin: 0\">TOKEN</p>"
                + "</body></html>";
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromHtml(html));
            pageObject.Web.Background = background;

            // Act
            var result = await LoadAndPrintAsync(pageObject, HeaderFooterPosition.Header, CreateValues(2, "Title"));

            // Assert
            using (var reader = TestPdf.Open(result.Strip!.Parts[0].Pdf))
            {
                foreach (var page in reader.GetPages())
                {
                    var filled = page.Paths.Where(path => path.IsFilled).Select(path => path.GetBoundingRectangle()!.Value).ToList();

                    if (background && color)
                    {
                        Assert.HasCount(1, filled);
                        Assert.AreEqual(A4STRIPWIDTH, filled[0].Width, ROUNDINGTOLERANCE);
                        Assert.AreEqual(result.Strip.Height, filled[0].Height, ROUNDINGTOLERANCE);
                    }
                    else
                    {
                        Assert.IsEmpty(filled);
                    }
                }
            }
        }

        /// <summary>
        /// The zoom of the object scales the strip and its text, and the document is laid out on the width of the strip
        /// divided by the zoom: a text aligned to the right ends at the right edge of the strip
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_HtmlZoom_ScalesStripAndText()
        {
            // Arrange: a line of 20 pixels with a font of 10 pixels, zoom 1.5
            var html       = "<!DOCTYPE html><html><head></head><body style=\"margin: 0\"><p style=\"margin: 0; font: 10px/20px sans-serif;"
                + " text-align: right\">ZOOMTOKEN</p></body></html>";
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromHtml(html));
            pageObject.Web.Zoom = 1.5;

            // Act
            var result = await LoadAndPrintAsync(pageObject, HeaderFooterPosition.Header, CreateValues(1, "Title"));

            // Assert
            Assert.AreEqual(20 * 0.75 * 1.5, result.Strip!.Height, TOLERANCE);

            using (var reader = TestPdf.Open(result.Strip.Parts[0].Pdf))
            {
                var word = TestPdf.FindWord(reader.GetPage(1), "ZOOMTOKEN");
                Assert.AreEqual(10 * 0.75 * 1.5, word.Letters[0].PointSize, 0.1);
                Assert.AreEqual(A4STRIPWIDTH, word.BoundingBox.Right, MEASURETOLERANCE);
            }
        }

        /// <summary>
        /// A value of an HTML document higher than the content measured at the loading is clipped, with a warning that lists
        /// its pages
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task PrintAsync_HtmlValueHigherThanStrip_ClipsWithWarning()
        {
            // Arrange
            var html       = "<!DOCTYPE html><html><head></head><body style=\"margin: 0\"><p style=\"margin: 0; font: 12px/16px sans-serif\">"
                + "<span class=\"note\">SAMPLE</span></p></body></html>";
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromHtml(html));
            pageObject.Replacements["note"] = "short";
            var values = CreateValues(3, "Title", "note", "short");
            ((Dictionary<string, string>)values[2])["note"] = LONGTEXT + " " + LONGTEXT;

            // Act
            var result = await LoadAndPrintAsync(pageObject, HeaderFooterPosition.Header, values);

            // Assert
            Assert.HasCount(1, result.Warnings);
            Assert.Contains(" 3 ", result.Warnings[0]);
            Assert.AreEqual(16 * 0.75, result.Strip!.Height, TOLERANCE);
        }

        /// <summary>
        /// An HTML document that cannot be loaded, with the error handling Abort of the object, stops the conversion
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_HtmlLoadErrorWithAbort_ThrowsLoadFailed()
        {
            // Arrange
            var document   = new PdfDocumentOptions();
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromUrl(GetNotFoundUrl()));
            document.Objects.Add(pageObject);
            var context = await TestBrowser.GetHost().CreateContextAsync();
            ConversionException exception;

            try
            {
                // Act
                exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => LoadHeaderFooterAsync(context,
                    document, pageObject, HeaderFooterPosition.Header, NoKnownValues(), (level, message) => { },
                    CancellationToken.None));
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
        }

        /// <summary>
        /// An HTML document that cannot be loaded, with the error handling Skip of the object, is left out with a warning;
        /// with Ignore it is measured as it was loaded, with a warning
        /// </summary>
        /// <param name="errorHandling">Load error handling of the object</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(LoadErrorHandling.Skip)]
        [DataRow(LoadErrorHandling.Ignore)]
        public async Task LoadAsync_HtmlLoadError_AppliesErrorHandlingOfObject(LoadErrorHandling errorHandling)
        {
            // Arrange
            var document   = new PdfDocumentOptions();
            var warnings   = new ConcurrentQueue<string>();
            var pageObject = CreatePageObject(header => header.Html = HtmlSource.FromUrl(GetNotFoundUrl()));
            pageObject.Load.ErrorHandling = errorHandling;
            document.Objects.Add(pageObject);
            var context = await TestBrowser.GetHost().CreateContextAsync();
            HeaderFooterDocument? header;

            try
            {
                // Act
                header = await LoadHeaderFooterAsync(context, document, pageObject, HeaderFooterPosition.Header,
                    NoKnownValues(), (level, message) =>
                    {
                        if (level == MessageLevel.Warning)
                        {
                            warnings.Enqueue(message);
                        }
                    }, CancellationToken.None);
            }
            finally
            {
                await context.CloseAsync();
            }

            // Assert
            Assert.HasCount(1, warnings);

            if (errorHandling == LoadErrorHandling.Skip)
            {
                Assert.IsNull(header);
            }
            else
            {
                Assert.IsNotNull(header);
                Assert.IsGreaterThan(0, header.ContentHeight);
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Creates the values of the variables page, topage and title for the pages of an object
        /// </summary>
        /// <param name="pageCount">Number of pages</param>
        /// <param name="title">Value of the title</param>
        /// <returns>Values of each page, as changeable dictionaries</returns>
        private static IReadOnlyList<IReadOnlyDictionary<string, string>> CreateValues(int pageCount, string title)
            => Enumerable.Range(1, pageCount)
                .Select(page => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
                {
                    ["page"]   = page.ToString(CultureInfo.InvariantCulture),
                    ["topage"] = pageCount.ToString(CultureInfo.InvariantCulture),
                    ["title"]  = title,
                })
                .ToList();

        /// <summary>
        /// Creates the values of the variables page, topage and title and of a replacement for the pages of an object
        /// </summary>
        /// <param name="pageCount">Number of pages</param>
        /// <param name="title">Value of the title</param>
        /// <param name="replacement">Name of the replacement</param>
        /// <param name="value">Value of the replacement on every page</param>
        /// <returns>Values of each page, as changeable dictionaries</returns>
        private static IReadOnlyList<IReadOnlyDictionary<string, string>> CreateValues(int pageCount, string title,
            string replacement, string value)
        {
            var result = CreateValues(pageCount, title);

            foreach (var pageValues in result)
            {
                ((Dictionary<string, string>)pageValues)[replacement] = value;
            }

            return result;
        }

        /// <summary>
        /// Returns the full path of a test page of the headers and footers
        /// </summary>
        /// <param name="fileName">Name of the file; empty for the folder</param>
        /// <returns>Full path</returns>
        private static string GetHeaderFooterPagePath(string fileName)
            => TestPdf.GetPagePath(HEADERFOOTERFOLDER, fileName);

        /// <summary>
        /// Returns the URL of the test server that answers with the HTTP status 404
        /// </summary>
        /// <returns>Absolute URL</returns>
        private static string GetNotFoundUrl()
            => TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "404");

        /// <summary>
        /// Loads the header or footer of an object on an A4 page in a new context of the shared browser and prints its strips
        /// </summary>
        /// <param name="pageObject">Object with the header or footer</param>
        /// <param name="position">Header or footer</param>
        /// <param name="values">Values of the variables of each page</param>
        /// <param name="knownValues">Values known before the printing, with which the text model is measured; null for none</param>
        /// <returns>Printed strips and warnings of loading and printing</returns>
        private static async Task<(PrintedStrip? Strip, List<string> Warnings)> LoadAndPrintAsync(PdfObjectOptions pageObject,
            HeaderFooterPosition position, IReadOnlyList<IReadOnlyDictionary<string, string>> values,
            IReadOnlyDictionary<string, string>? knownValues = null)
        {
            PrintedStrip? strip;
            var document = new PdfDocumentOptions();
            var warnings = new ConcurrentQueue<string>();
            var context  = await TestBrowser.GetHost().CreateContextAsync();
            document.Objects.Add(pageObject);
            Action<MessageLevel, string> report = (level, message) =>
            {
                if (level == MessageLevel.Warning)
                {
                    warnings.Enqueue(message);
                }
            };

            try
            {
                var headerFooter = await LoadHeaderFooterAsync(context, document, pageObject, position,
                    knownValues ?? NoKnownValues(), report, CancellationToken.None);

                Assert.IsNotNull(headerFooter);
                var stripObject = new StripObject(HeaderFooterRenderer.GetOptions(pageObject, position), values,
                    pageObject.Description);
                var strips      = await HeaderFooterRenderer.PrintAsync(headerFooter, document, new[] { stripObject }, report,
                    CancellationToken.None);

                Assert.HasCount(1, strips);
                strip = strips[0];
            }
            finally
            {
                await context.CloseAsync();
            }

            return (strip, warnings.ToList());
        }

        /// <summary>
        /// Creates the key of the header or footer of an object and loads its document, as the conversion does
        /// </summary>
        /// <param name="context">Browser context, closed by the caller</param>
        /// <param name="document">Options of the document</param>
        /// <param name="pageObject">Object with the header or footer</param>
        /// <param name="position">Header or footer</param>
        /// <param name="knownValues">Values known before the printing, with which the text model is generated</param>
        /// <param name="report">Receives the messages</param>
        /// <param name="cancellationToken">Cancels the loading</param>
        /// <returns>Loaded and measured document; null if it was skipped or could not be measured</returns>
        private static Task<HeaderFooterDocument?> LoadHeaderFooterAsync(IBrowserContext context, PdfDocumentOptions document,
            PdfObjectOptions pageObject, HeaderFooterPosition position, IReadOnlyDictionary<string, string> knownValues,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
            => HeaderFooterRenderer.LoadAsync(context, document, new TemplateTab(context, document),
                HeaderFooterRenderer.CreateKey(pageObject, position, knownValues),
                pageObject.Description, report, cancellationToken);

        /// <summary>
        /// Loads the text header of an object as a variant of a tab of the text models, with the names of the variables
        /// </summary>
        /// <param name="context">Browser context, closed by the caller</param>
        /// <param name="document">Options of the document</param>
        /// <param name="templates">Tab of the text models</param>
        /// <param name="pageObject">Object with the text header</param>
        /// <returns>Loaded and measured variant</returns>
        private static async Task<HeaderFooterDocument> LoadHeaderFooterAsync(IBrowserContext context, PdfDocumentOptions document,
            TemplateTab templates, PdfObjectOptions pageObject)
        {
            var result = await HeaderFooterRenderer.LoadAsync(context, document, templates,
                HeaderFooterRenderer.CreateKey(pageObject, HeaderFooterPosition.Header, NoKnownValues()), pageObject.Description,
                (level, message) => { }, CancellationToken.None);

            Assert.IsNotNull(result);

            return result;
        }

        /// <summary>
        /// Creates the keys of three variants of text models: a header with a short title, a header with a title that wraps on
        /// several lines, a footer with a larger font
        /// </summary>
        /// <returns>Keys of the variants, in this order</returns>
        private static IReadOnlyList<HeaderFooterKey> CreateTemplateVariantKeys()
        {
            var header = CreatePageObject(options => { options.Left = "[title]"; options.Right = "[page]"; });
            var footer = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>"));
            footer.Footer.Center   = "[page]/[topage]";
            footer.Footer.FontSize = 24;

            return new[]
            {
                HeaderFooterRenderer.CreateKey(header, HeaderFooterPosition.Header, new Dictionary<string, string> { ["title"] = "Short" }),
                HeaderFooterRenderer.CreateKey(header, HeaderFooterPosition.Header, new Dictionary<string, string> { ["title"] = LONGTEXT }),
                HeaderFooterRenderer.CreateKey(footer, HeaderFooterPosition.Footer, NoKnownValues()),
            };
        }

        /// <summary>
        /// Creates the values known before the printing of an object without values, so the text model is measured with the
        /// names of the variables
        /// </summary>
        /// <returns>Empty values</returns>
        private static IReadOnlyDictionary<string, string> NoKnownValues()
            => new Dictionary<string, string>();

        /// <summary>
        /// Creates a page object with a header set by an action
        /// </summary>
        /// <param name="setHeader">Sets the options of the header</param>
        /// <returns>Page object</returns>
        private static PdfObjectOptions CreatePageObject(Action<HeaderFooterOptions> setHeader)
        {
            var result = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>"));
            setHeader(result.Header);

            return result;
        }

        /// <summary>
        /// Loads the header of an object on an A4 page in a new context of the shared browser and returns its height
        /// </summary>
        /// <param name="pageObject">Object with the header</param>
        /// <returns>Height of the strip in points</returns>
        private static async Task<double> LoadAndMeasureAsync(PdfObjectOptions pageObject)
        {
            double result;
            var    document = new PdfDocumentOptions();
            var    warnings = new ConcurrentQueue<string>();
            var    context  = await TestBrowser.GetHost().CreateContextAsync();
            document.Objects.Add(pageObject);

            try
            {
                var header = await LoadHeaderFooterAsync(context, document, pageObject, HeaderFooterPosition.Header,
                    NoKnownValues(), (level, message) =>
                    {
                        if (level == MessageLevel.Warning)
                        {
                            warnings.Enqueue(message);
                        }
                    }, CancellationToken.None);

                Assert.IsNotNull(header);
                result = header.GetHeight(pageObject.Header);
            }
            finally
            {
                await context.CloseAsync();
            }

            Assert.IsEmpty(warnings);

            return result;
        }

        /// <summary>
        /// Loads an HTML document in a new context of the shared browser and measures its body
        /// </summary>
        /// <param name="html">HTML of the document</param>
        /// <param name="enableJavaScript">JavaScript of the page</param>
        /// <returns>Height in CSS pixels and inline style of the body after the measure</returns>
        private static async Task<(double Height, string Style)> MeasureHtmlAsync(string html, bool enableJavaScript)
        {
            (double Height, string Style) result;
            var context = await TestBrowser.GetHost().CreateContextAsync();

            try
            {
                var page = await context.NewPageAsync();
                await page.SetJavaScriptEnabledAsync(enableJavaScript);
                await page.SetContentAsync(html);

                var height = await HeaderFooterRenderer.MeasureAsync(page, CancellationToken.None);
                var style  = await page.EvaluateExpressionAsync<string>("document.body.getAttribute('style') || ''");

                result = (height, style);
            }
            finally
            {
                await context.CloseAsync();
            }

            return result;
        }

        /// <summary>
        /// Prints a loaded document on pages of the given size without margins
        /// </summary>
        /// <param name="page">Loaded document</param>
        /// <param name="width">Width of the pages in points</param>
        /// <param name="height">Height of the pages in points</param>
        /// <param name="scale">Zoom of the printing</param>
        /// <returns>Content of the PDF</returns>
        private static Task<byte[]> PrintAsync(IPage page, double width, double height, double scale)
            => page.PdfDataAsync(new PdfOptions
            {
                Width             = ToInchText(width),
                Height            = ToInchText(height),
                MarginOptions     = new PuppeteerSharp.Media.MarginOptions { Top = "0in", Right = "0in", Bottom = "0in", Left = "0in" },
                Scale             = (decimal)scale,
                PreferCSSPageSize = false,
            });

        /// <summary>
        /// Converts points into the text in inches read by PuppeteerSharp
        /// </summary>
        /// <param name="points">Length in points</param>
        /// <returns>Length in inches with the unit</returns>
        private static string ToInchText(double points)
            => (points / POINTSPERINCH).ToString("0.##########", CultureInfo.InvariantCulture) + INCHUNIT;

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
