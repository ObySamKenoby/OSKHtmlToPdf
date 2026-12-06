using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;
using UglyToad.PdfPig.Actions;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of the entry point of the conversion: arguments, outputs, events, load errors, timeout, cancellation, concurrent
    /// conversions and synchronous counterparts; the links between objects are in PdfConverterTests.Links.cs
    /// </summary>
    [TestClass]
    public partial class PdfConverterTests
    {
        #region Constants

        private const string PAGEFILE    = "page.html";
        private const string ORIGINTOKEN = "ORIGINTOKEN";

        /// <summary>
        /// Timeout and JavaScript delay of the conversion stopped by the end of the browser, in seconds, and wait before the end
        /// of the browser, in milliseconds
        /// </summary>
        private const int STOPTIMEOUTSECONDS    = 30;
        private const int KILLDELAYMILLISECONDS = 1000;

        /// <summary>
        /// Title of the test page of the printing
        /// </summary>
        private const string PAGETITLE = "Rendering";

        /// <summary>
        /// Title with characters outside ASCII and outside Latin-1
        /// </summary>
        private const string NONASCIITITLE = "Perché € – Ελληνικά";

        /// <summary>
        /// First bytes of every PDF file
        /// </summary>
        private const string PDFHEADER = "%PDF-";

        private const int SHORTTIMEOUTMILLISECONDS = 1500;
        private const int MAXIMUMWAITMILLISECONDS  = 30000;

        /// <summary>
        /// Test pages of the composition: internal links on five pages, and visibility of the page written by its script
        /// </summary>
        private const string LINKSFILE      = "links.html";
        private const int    LINKSPAGECOUNT = 5;
        private const string VISIBILITYFILE = "visibility.html";

        /// <summary>
        /// Test page of the printing with two pages
        /// </summary>
        private const string TALLPAGEFILE = "tall.html";

        private const string COVERTITLE      = "Cover title";
        private const int    MANYOBJECTCOUNT = 20;

        /// <summary>
        /// Distance allowed between the ordinate of a destination and the top of its token, beyond the top margin, in points
        /// </summary>
        private const double DESTINATIONTOLERANCE = 5;

        #endregion

        #region Methods

        #region Arguments

        /// <summary>
        /// The converter needs a browser host
        /// </summary>
        [TestMethod]
        public void Constructor_NullHost_ThrowsArgumentNullException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentNullException>(() => new PdfConverter(null!));
        }

        /// <summary>
        /// A null document is rejected before the conversion
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void ConvertAsync_NullDocument_ThrowsArgumentNullException()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());

            // Act and assert
            Assert.ThrowsExactly<ArgumentNullException>(() => converter.ConvertAsync(null!));
        }

        /// <summary>
        /// Invalid options are rejected before the conversion, with a localized message
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void ConvertAsync_DocumentWithoutObjects_ThrowsArgumentException()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => converter.ConvertAsync(new PdfDocumentOptions()));
        }

        /// <summary>
        /// The output stream and the output path are required
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void ConvertAsync_NullOutput_ThrowsArgumentNullException()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var document  = CreateDocument();

            // Act and assert
            Assert.ThrowsExactly<ArgumentNullException>(() => converter.ConvertAsync(document, (Stream)null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => converter.ConvertAsync(document, (string)null!));
        }

        /// <summary>
        /// An empty output path is rejected before the conversion
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("")]
        [DataRow("   ")]
        public void ConvertAsync_EmptyOutputPath_ThrowsArgumentException(string outputPath)
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => converter.ConvertAsync(CreateDocument(), outputPath));
        }

        #endregion

        #region Outputs

        /// <summary>
        /// The conversion returns the content of a PDF with the text of the page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_Document_ReturnsPdf()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());

            // Act
            var pdf = await converter.ConvertAsync(CreateDocument());

            // Assert
            AssertPdfWithToken(pdf, ORIGINTOKEN);
        }

        /// <summary>
        /// The PDF is written to the stream, which stays open
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_Stream_WritesPdf()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());

            using (var output = new MemoryStream())
            {
                // Act
                await converter.ConvertAsync(CreateDocument(), output);

                // Assert
                Assert.IsTrue(output.CanWrite);
                AssertPdfWithToken(output.ToArray(), ORIGINTOKEN);
            }
        }

        /// <summary>
        /// A stream that cannot be written is an output error
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ReadOnlyStream_ThrowsOutputFailed()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());

            using (var output = new MemoryStream(new byte[1], false))
            {
                // Act
                var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(CreateDocument(), output));

                // Assert
                Assert.AreEqual(ConversionError.OutputFailed, exception.Error);
            }
        }

        /// <summary>
        /// The PDF is written to the file, replacing an existing one
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_OutputPath_WritesFile()
        {
            // Arrange
            var converter  = new PdfConverter(TestBrowser.GetHost());
            var outputPath = GetTemporaryPath();
            File.WriteAllText(outputPath, "previous content");

            try
            {
                // Act
                await converter.ConvertAsync(CreateDocument(), outputPath);

                // Assert
                AssertPdfWithToken(File.ReadAllBytes(outputPath), ORIGINTOKEN);
            }
            finally
            {
                File.Delete(outputPath);
            }
        }

        /// <summary>
        /// A failed conversion does not create the output file
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_OutputPathWithLoadError_DoesNotCreateFile()
        {
            // Arrange
            var converter  = new PdfConverter(TestBrowser.GetHost());
            var outputPath = GetTemporaryPath();
            var document   = TestPdf.CreateDocument(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "404")));

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(document, outputPath));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.IsFalse(File.Exists(outputPath));
        }

        /// <summary>
        /// A file that cannot be created is an output error that names the path
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_OutputPathInMissingFolder_ThrowsOutputFailed()
        {
            // Arrange
            var converter  = new PdfConverter(TestBrowser.GetHost());
            var outputPath = Path.Combine(GetTemporaryPath(), "page.pdf");

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(CreateDocument(), outputPath));

            // Assert
            Assert.AreEqual(ConversionError.OutputFailed, exception.Error);
            Assert.Contains(outputPath, exception.Message);
        }

        /// <summary>
        /// With the browser terminated from outside the conversion fails with the error of the browser no longer running,
        /// whatever error PuppeteerSharp throws
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_BrowserTerminated_ThrowsBrowserDisconnected()
        {
            // Arrange
            var host = TestBrowser.LaunchNewHost();

            try
            {
                using (var process = Process.GetProcessById(host.ProcessId!.Value))
                {
                    process.Kill();
                    process.WaitForExit();
                }

                var converter = new PdfConverter(host);

                // Act
                var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(CreateDocument()));

                // Assert
                Assert.AreEqual(ConversionError.BrowserDisconnected, exception.Error);
                Assert.IsFalse(host.IsConnected);
            }
            finally
            {
                await host.DisposeAsync();
            }
        }

        /// <summary>
        /// A conversion in progress stops as soon as the browser is terminated, without waiting for its timeout, also on .NET
        /// Framework, where the end of the connection is noticed late
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_BrowserTerminatedDuringConversion_StopsAtOnce()
        {
            // Arrange
            var host     = TestBrowser.LaunchNewHost();
            var document = CreateDocument();
            document.Timeout                         = TimeSpan.FromSeconds(STOPTIMEOUTSECONDS);
            document.Objects[0].Load.JavaScriptDelay = TimeSpan.FromSeconds(STOPTIMEOUTSECONDS);

            try
            {
                var converter  = new PdfConverter(host);
                var stopwatch  = Stopwatch.StartNew();
                var conversion = converter.ConvertAsync(document);

                // Act
                await Task.Delay(KILLDELAYMILLISECONDS);
                using (var process = Process.GetProcessById(host.ProcessId!.Value))
                {
                    process.Kill();
                }

                var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => conversion);

                // Assert
                Assert.AreEqual(ConversionError.BrowserDisconnected, exception.Error);
                Assert.IsLessThan(STOPTIMEOUTSECONDS * 1000 / 2, stopwatch.ElapsedMilliseconds);
            }
            finally
            {
                await host.DisposeAsync();
            }
        }

        #endregion

        #region Composition

        /// <summary>
        /// Without a title in the options the PDF has the title of the page, which the browser writes in the printed PDF
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_NoTitle_WritesTitleOfPage()
        {
            // Act
            var pdf = await TestPdf.ConvertAsync(CreateDocument());

            // Assert
            using (var document = TestPdf.Open(pdf))
            {
                Assert.AreEqual(PAGETITLE, document.Information.Title);
            }
        }

        /// <summary>
        /// The title of the options replaces the one of the page, also with characters outside Latin-1; the creator is the
        /// library
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ExplicitTitle_WritesTitleAndCreator()
        {
            // Arrange
            var document = CreateDocument();
            document.Title = NONASCIITITLE;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var result = TestPdf.Open(pdf))
            {
                Assert.AreEqual(NONASCIITITLE, result.Information.Title);
                StringAssert.StartsWith(result.Information.Creator, "OSKHtmlToPdf ");
            }
        }

        /// <summary>
        /// With and without compression the PDF is readable, with the text of the page; the compressed PDF is not larger
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_CompressionEnabledOrDisabled_ReturnsReadablePdf()
        {
            // Arrange
            var compressedDocument   = CreateDocument();
            var uncompressedDocument = CreateDocument();
            uncompressedDocument.Compression = false;

            // Act
            var compressed   = await TestPdf.ConvertAsync(compressedDocument);
            var uncompressed = await TestPdf.ConvertAsync(uncompressedDocument);

            // Assert
            AssertPdfWithToken(compressed, ORIGINTOKEN);
            AssertPdfWithToken(uncompressed, ORIGINTOKEN);
            Assert.IsLessThanOrEqualTo(uncompressed.Length, compressed.Length);
        }

        /// <summary>
        /// The composed PDF of a cover and a page with internal links passes the structural check of qpdf without errors and
        /// warnings, with and without compression, also with two copies (annotations cloned for the second copy) collated or
        /// not and with the grayscale; inconclusive where qpdf is not available
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true, 1, true, false)]
        [DataRow(false, 1, true, false)]
        [DataRow(true, 2, true, false)]
        [DataRow(false, 2, false, false)]
        [DataRow(true, 2, false, true)]
        [DataRow(false, 1, true, true)]
        public async Task ConvertAsync_CoverAndPageWithLinks_PassesQpdfCheck(bool compression, int copies, bool collate, bool grayscale)
        {
            // Arrange
            var document = new PdfDocumentOptions { Compression = compression, Copies = copies, Collate = collate, Grayscale = grayscale };
            document.Objects.Add(PdfObjectOptions.Cover(TestPdf.GetPageSource(PAGEFILE, false)));
            document.Objects.Add(PdfObjectOptions.Page(GetCompositionSource(LINKSFILE)));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            var check = Qpdf.Check(pdf);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        /// <summary>
        /// With the grayscale every page of a cover and a page of five pages has the graphics state with the Saturation blend
        /// mode, the text stays extractable at the same position and the internal links still work
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_Grayscale_AddsBlendToEveryPageAndKeepsTextAndLinks()
        {
            // Arrange
            var colorDocument = new PdfDocumentOptions();
            var grayDocument  = new PdfDocumentOptions { Grayscale = true };

            foreach (var document in new[] { colorDocument, grayDocument })
            {
                document.Objects.Add(PdfObjectOptions.Cover(TestPdf.GetPageSource(PAGEFILE, false)));
                document.Objects.Add(PdfObjectOptions.Page(GetCompositionSource(LINKSFILE)));
            }

            // Act
            var colorPdf = await TestPdf.ConvertAsync(colorDocument);
            var grayPdf  = await TestPdf.ConvertAsync(grayDocument);

            // Assert: blend on every page, same words at the same positions and same link destinations as in color
            using (var gray = SyntheticPdf.Open(grayPdf))
            {
                Assert.AreEqual(1 + LINKSPAGECOUNT, gray.PageCount);

                foreach (var page in gray.Pages.Cast<PdfSharp.Pdf.PdfPage>())
                {
                    CollectionAssert.Contains(SyntheticPdf.GetBlendModes(page), "/Saturation");
                }
            }

            using (var color = TestPdf.Open(colorPdf))
            using (var gray = TestPdf.Open(grayPdf))
            {
                for (var pageNumber = 1; pageNumber <= color.NumberOfPages; pageNumber++)
                {
                    var colorWords = color.GetPage(pageNumber).GetWords().Select(word => (word.Text, word.BoundingBox.Left, word.BoundingBox.Bottom));
                    var grayWords  = gray.GetPage(pageNumber).GetWords().Select(word => (word.Text, word.BoundingBox.Left, word.BoundingBox.Bottom));
                    var colorLinks = GetLinkDestinations(color.GetPage(pageNumber));
                    var grayLinks  = GetLinkDestinations(gray.GetPage(pageNumber));
                    CollectionAssert.AreEqual(colorWords.ToArray(), grayWords.ToArray(), "Page " + pageNumber);
                    CollectionAssert.AreEqual(colorLinks, grayLinks, "Page " + pageNumber);
                }
            }

            StringAssert.Contains(TestPdf.GetText(grayPdf), ORIGINTOKEN);
        }

        #endregion

        #region Multiple objects

        /// <summary>
        /// The pages of a cover and two page objects follow the order of the objects and of their pages; the title is the one
        /// of the first object
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_CoverAndTwoPages_ReturnsPagesInOrder()
        {
            // Arrange: the second object has two pages
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.Cover(CreateHtmlSource("COVERTOKEN", COVERTITLE)));
            document.Objects.Add(PdfObjectOptions.Page(TestPdf.GetPageSource(TALLPAGEFILE, false)));
            document.Objects.Add(PdfObjectOptions.Page(CreateHtmlSource("LASTOBJECTTOKEN")));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var result = TestPdf.Open(pdf))
            {
                var texts = result.GetPages().Select(page => page.Text).ToArray();
                CollectionAssert.AreEqual(new[] { "COVERTOKEN", "FIRSTPAGETOKEN", "LASTPAGETOKEN", "LASTOBJECTTOKEN" }, texts);
                Assert.AreEqual(COVERTITLE, result.Information.Title);
            }
        }

        /// <summary>
        /// An object skipped because of a load error between two other objects is left out with a warning, and the progress
        /// counts the objects in the loading and the loaded objects in the resolution of the links and in the printing
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_SkippedObjectBetweenTwo_PrintsOthersWithWarningAndProgress()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var warnings  = CollectWarnings(converter);
            var progress  = new ConcurrentQueue<string>();
            var document  = new PdfDocumentOptions();
            var skipped   = PdfObjectOptions.Page(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "404")));
            skipped.Load.ErrorHandling = LoadErrorHandling.Skip;
            document.Objects.Add(PdfObjectOptions.Page(CreateHtmlSource("FIRSTOBJECTTOKEN")));
            document.Objects.Add(skipped);
            document.Objects.Add(PdfObjectOptions.Page(CreateHtmlSource("THIRDOBJECTTOKEN")));
            converter.ProgressChanged += (sender, e) => progress.Enqueue($"{e.Phase} {e.CompletedObjects}/{e.TotalObjects}");

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            var expected = new[]
            {
                "LoadingPages 0/3", "LoadingPages 1/3", "LoadingPages 2/3", "LoadingPages 3/3",
                "ResolvingLinks 0/2", "ResolvingLinks 1/2", "ResolvingLinks 2/2",
                "PrintingPages 0/2", "PrintingPages 1/2", "PrintingPages 2/2",
                "ComposingDocument 0/1", "ComposingDocument 1/1",
            };
            Assert.AreEqual("FIRSTOBJECTTOKEN THIRDOBJECTTOKEN", TestPdf.GetText(pdf));
            Assert.HasCount(1, warnings);
            CollectionAssert.AreEqual(expected, progress.ToArray());
        }

        /// <summary>
        /// With every object skipped there is nothing to print
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_AllObjectsSkipped_ThrowsNoPageToPrint()
        {
            // Arrange
            var document = new PdfDocumentOptions();

            foreach (var status in new[] { "404", "500" })
            {
                var skipped = PdfObjectOptions.Page(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + status)));
                skipped.Load.ErrorHandling = LoadErrorHandling.Skip;
                document.Objects.Add(skipped);
            }

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => TestPdf.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.NoPageToPrint, exception.Error);
        }

        /// <summary>
        /// The internal links of every object point to the page of their destination in the same object, for an id with text,
        /// an empty anchor with name, an empty element with id and a table row; a link to a missing anchor has no annotation
        /// </summary>
        /// <remarks>
        /// The ordinate written by the browser is above the destination by about the top margin: the view shows the
        /// destination near the top of the window.
        /// </remarks>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TwoObjectsWithInternalLinks_LinksPointToDestinationsOfSameObject()
        {
            // Arrange
            var document  = new PdfDocumentOptions();
            var topMargin = document.Margins.Top.ToPoints();
            var targets   = new[] { "HEADINGTOKEN", "NAMEDTOKEN", "EMPTYIDTOKEN", "ROWTOKEN" };
            document.Objects.Add(PdfObjectOptions.Page(GetCompositionSource(LINKSFILE)));
            document.Objects.Add(PdfObjectOptions.Page(GetCompositionSource(LINKSFILE)));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: five pages for each object, the links on the first page of each object
            using (var result = TestPdf.Open(pdf))
            {
                Assert.AreEqual(2 * LINKSPAGECOUNT, result.NumberOfPages);

                foreach (var firstPage in new[] { 1, 1 + LINKSPAGECOUNT })
                {
                    var destinations = result.GetPage(firstPage).GetAnnotations()
                        .Select(annotation => ((GoToAction)annotation.Action!).Destination)
                        .ToArray();
                    Assert.HasCount(targets.Length, destinations);

                    for (var index = 0; index < targets.Length; index++)
                    {
                        var destination = destinations[index];
                        var word        = TestPdf.FindWord(result.GetPage(destination.PageNumber), targets[index]);
                        var offset      = destination.Coordinates.Top!.Value - word.BoundingBox.Top;
                        Assert.AreEqual(firstPage + 1 + index, destination.PageNumber, targets[index]);
                        Assert.IsInRange(0, topMargin + DESTINATIONTOLERANCE, offset, targets[index]);
                    }
                }
            }
        }

        /// <summary>
        /// With two copies of a cover and of the page of the internal links the pages follow the collation, and the internal
        /// links of every copy point to the pages of their destinations in the same copy
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task ConvertAsync_TwoCopiesWithInternalLinks_LinksPointToSameCopy(bool collate)
        {
            // Arrange: tokens of the pages of a copy, the cover and the five pages of the links
            var document   = new PdfDocumentOptions { Copies = 2, Collate = collate };
            var copyTokens = new[] { "COVERTOKEN", "LINKSTOKEN", "HEADINGTOKEN", "NAMEDTOKEN", "EMPTYIDTOKEN", "ROWTOKEN" };
            var copyLength = copyTokens.Length;
            document.Objects.Add(PdfObjectOptions.Cover(CreateHtmlSource("COVERTOKEN")));
            document.Objects.Add(PdfObjectOptions.Page(GetCompositionSource(LINKSFILE)));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: the links are on the second page of every copy and point to the following pages of the same copy
            using (var result = TestPdf.Open(pdf))
            {
                Assert.AreEqual(document.Copies * copyLength, result.NumberOfPages);

                for (var copy = 0; copy < document.Copies; copy++)
                {
                    for (var pageIndex = 0; pageIndex < copyLength; pageIndex++)
                    {
                        var pageNumber = GetCopyPageNumber(document, copyLength, copy, pageIndex);
                        TestPdf.FindWord(result.GetPage(pageNumber), copyTokens[pageIndex]);
                    }

                    var targets  = result.GetPage(GetCopyPageNumber(document, copyLength, copy, 1)).GetAnnotations()
                        .Select(annotation => ((GoToAction)annotation.Action!).Destination.PageNumber)
                        .ToArray();
                    var expected = Enumerable.Range(2, copyLength - 2)
                        .Select(pageIndex => GetCopyPageNumber(document, copyLength, copy, pageIndex))
                        .ToArray();
                    CollectionAssert.AreEqual(expected, targets, "Copy " + copy);
                }
            }
        }

        /// <summary>
        /// A page loaded before other objects stays visible for its scripts while the other objects are loaded in new tabs
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ObjectLoadedBeforeOthers_StaysVisible()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.Page(GetCompositionSource(VISIBILITYFILE)));
            document.Objects.Add(PdfObjectOptions.Page(TestPdf.GetPageSource(PAGEFILE, false)));
            document.Objects.Add(PdfObjectOptions.Page(TestPdf.GetPageSource(PAGEFILE, false)));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var result = TestPdf.Open(pdf))
            {
                Assert.AreEqual("VISIBILITYVISIBLE", result.GetPage(1).Text);
            }
        }

        /// <summary>
        /// A document of twenty objects is converted within the default timeout, with the pages in order
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_TwentyObjects_ReturnsPagesInOrder()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var tokens   = Enumerable.Range(1, MANYOBJECTCOUNT).Select(index => "OBJECTTOKEN" + index).ToArray();

            foreach (var token in tokens)
            {
                document.Objects.Add(PdfObjectOptions.Page(CreateHtmlSource(token)));
            }

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            using (var result = TestPdf.Open(pdf))
            {
                CollectionAssert.AreEqual(tokens, result.GetPages().Select(page => page.Text).ToArray());
            }
        }

        #endregion

        #region Events

        /// <summary>
        /// Each phase raises its start and the progress of its object, in order
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_Document_RaisesPhasesAndProgressInOrder()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var events    = new ConcurrentQueue<string>();
            converter.PhaseChanged    += (sender, e) => events.Enqueue(e.Phase.ToString());
            converter.ProgressChanged += (sender, e) => events.Enqueue($"{e.Phase} {e.CompletedObjects}/{e.TotalObjects}");

            // Act
            await converter.ConvertAsync(CreateDocument());

            // Assert
            var expected = new[]
            {
                "LoadingPages", "LoadingPages 0/1", "LoadingPages 1/1",
                "ResolvingLinks", "ResolvingLinks 0/1", "ResolvingLinks 1/1",
                "PrintingPages", "PrintingPages 0/1", "PrintingPages 1/1",
                "ComposingDocument", "ComposingDocument 0/1", "ComposingDocument 1/1",
            };
            CollectionAssert.AreEqual(expected, events.ToArray());
        }

        /// <summary>
        /// A page with text printed on a system with fonts raises no warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_PageWithText_RaisesNoWarning()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var warnings  = CollectWarnings(converter);

            // Act
            await converter.ConvertAsync(CreateDocument());

            // Assert
            Assert.IsEmpty(warnings);
        }

        /// <summary>
        /// A load error ignored is reported with a warning and the page is printed
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_LoadErrorWithIgnore_RaisesWarningAndPrints()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var warnings  = CollectWarnings(converter);
            var document  = TestPdf.CreateDocument(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "404")));
            document.Objects[0].Load.ErrorHandling = LoadErrorHandling.Ignore;

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            Assert.HasCount(1, warnings);
            AssertPdfWithToken(pdf, TestServer.STATUSTEXT + "404");
        }

        #endregion

        #region Errors, timeout and cancellation

        /// <summary>
        /// The only object skipped because of a load error leaves nothing to print
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_LoadErrorWithSkip_ThrowsNoPageToPrint()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var document  = TestPdf.CreateDocument(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.STATUSROUTE + "500")));
            document.Objects[0].Load.ErrorHandling = LoadErrorHandling.Skip;

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.NoPageToPrint, exception.Error);
        }

        /// <summary>
        /// A page that never answers ends with a timeout error within the timeout of the document
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_NoResponseWithTimeout_ThrowsTimeout()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var document  = TestPdf.CreateDocument(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.NORESPONSEROUTE)));
            var stopwatch = Stopwatch.StartNew();
            document.Timeout = TimeSpan.FromMilliseconds(SHORTTIMEOUTMILLISECONDS);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.Timeout, exception.Error);
            Assert.IsLessThan(MAXIMUMWAITMILLISECONDS, stopwatch.ElapsedMilliseconds);
        }

        /// <summary>
        /// The cancellation of the caller stops the conversion of a page that never answers
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_NoResponseCancelled_ThrowsOperationCanceledException()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var document  = TestPdf.CreateDocument(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.NORESPONSEROUTE)));

            using (var cancellation = new CancellationTokenSource(SHORTTIMEOUTMILLISECONDS))
            {
                // Act and assert
                await Assert.ThrowsAsync<OperationCanceledException>(() => converter.ConvertAsync(document, cancellation.Token));
            }
        }

        #endregion

        #region Concurrency and synchronous counterparts

        /// <summary>
        /// Concurrent conversions with the same converter produce each its own PDF
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ConcurrentConversions_ReturnOwnPdfs()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var tokens    = Enumerable.Range(1, 4).Select(index => "CONCURRENTTOKEN" + index).ToArray();

            // Act
            var pdfs = await Task.WhenAll(tokens.Select(token =>
                converter.ConvertAsync(TestPdf.CreateDocument(HtmlSource.FromHtml("<!DOCTYPE html><p>" + token + "</p>")))));

            // Assert
            for (var index = 0; index < tokens.Length; index++)
            {
                AssertPdfWithToken(pdfs[index], tokens[index]);
            }
        }

        /// <summary>
        /// The synchronous counterpart called from a thread with the synchronization context of a user interface completes
        /// without deadlocks, and the events are raised on thread pool threads
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void Convert_FromThreadWithSynchronizationContext_CompletesWithEventsOnThreadPool()
        {
            // Arrange
            var        converter    = new PdfConverter(TestBrowser.GetHost());
            var        document     = CreateDocument();
            var        eventThreads = new ConcurrentQueue<bool>();
            var        context      = new BlockedSynchronizationContext();
            byte[]?    pdf          = null;
            Exception? error        = null;
            converter.PhaseChanged += (sender, e) => eventThreads.Enqueue(Thread.CurrentThread.IsThreadPoolThread);
            // With a header and a table of contents the conversion runs every phase
            document.Objects[0].Header.Right = "[page]";
            document.Objects.Add(PdfObjectOptions.TableOfContents());

            var thread = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(context);

                try
                {
                    pdf = converter.Convert(document);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });

            // Act
            thread.Start();
            var completed = thread.Join(MAXIMUMWAITMILLISECONDS);

            // Assert
            Assert.IsTrue(completed, "The synchronous conversion did not complete: deadlock on the synchronization context");
            Assert.IsNull(error);
            Assert.IsNotNull(pdf);
            AssertPdfWithToken(pdf, ORIGINTOKEN);
            Assert.AreEqual(0, context.PostCount);
            // Every phase except the capture, which belongs only to the conversion to image
            Assert.HasCount(Enum.GetValues(typeof(ConversionPhase)).Length - 1, eventThreads);
            Assert.IsTrue(eventThreads.All(isThreadPoolThread => isThreadPoolThread));
        }

        /// <summary>
        /// The synchronous counterpart with an output path writes the file
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void Convert_OutputPath_WritesFile()
        {
            // Arrange
            var converter  = new PdfConverter(TestBrowser.GetHost());
            var outputPath = GetTemporaryPath();

            try
            {
                // Act
                converter.Convert(CreateDocument(), outputPath);

                // Assert
                AssertPdfWithToken(File.ReadAllBytes(outputPath), ORIGINTOKEN);
            }
            finally
            {
                File.Delete(outputPath);
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Creates a document with the test page of the printing as a local file
        /// </summary>
        /// <returns>Document</returns>
        private static PdfDocumentOptions CreateDocument()
            => TestPdf.CreateDocument(TestPdf.GetPageSource(PAGEFILE, false));

        /// <summary>
        /// Returns the origin of a test page of the composition, as a local file
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Origin of the page</returns>
        private static HtmlSource GetCompositionSource(string fileName)
            => HtmlSource.FromFile(TestPdf.GetPagePath(TestPdf.COMPOSITIONFOLDER, fileName));

        /// <summary>
        /// Creates the origin of a page in memory with a single token
        /// </summary>
        /// <param name="token">Text of the page</param>
        /// <param name="title">Title of the page; null for none</param>
        /// <returns>Origin of the page</returns>
        private static HtmlSource CreateHtmlSource(string token, string? title = null)
            => HtmlSource.FromHtml("<!DOCTYPE html><html><head><meta charset=\"utf-8\">"
                + (title != null ? "<title>" + title + "</title>" : string.Empty)
                + "</head><body><p>" + token + "</p></body></html>");

        /// <summary>
        /// Gets the number of a page of a copy in the composed document, from the collation of the document
        /// </summary>
        /// <param name="document">Options of the document, with copies and collation</param>
        /// <param name="copyLength">Number of pages of a copy</param>
        /// <param name="copy">Copy, from 0</param>
        /// <param name="pageIndex">Index of the page in the copy</param>
        /// <returns>Page number, from 1</returns>
        private static int GetCopyPageNumber(PdfDocumentOptions document, int copyLength, int copy, int pageIndex)
            => document.Collate ? copy * copyLength + pageIndex + 1 : pageIndex * document.Copies + copy + 1;

        /// <summary>
        /// Describes the links of a page: page number and ordinate of the destination of the links in the document, type of
        /// the action of the others
        /// </summary>
        /// <param name="page">Page of a PDF</param>
        /// <returns>Description of each link, in order</returns>
        private static string[] GetLinkDestinations(UglyToad.PdfPig.Content.Page page)
            => page.GetAnnotations()
                .Select(annotation => annotation.Action is GoToAction goTo
                    ? goTo.Destination.PageNumber + " " + goTo.Destination.Coordinates.Top
                    : annotation.Action?.Type.ToString() ?? string.Empty)
                .ToArray();

        /// <summary>
        /// Returns the path of a file that does not exist in the temporary folder
        /// </summary>
        /// <returns>Full path</returns>
        private static string GetTemporaryPath()
            => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");

        /// <summary>
        /// Collects the warnings raised by the converter
        /// </summary>
        /// <param name="converter">Converter</param>
        /// <returns>Queue of the warnings</returns>
        private static ConcurrentQueue<string> CollectWarnings(PdfConverter converter)
        {
            var result = new ConcurrentQueue<string>();

            converter.Message += (sender, e) =>
            {
                if (e.Level == MessageLevel.Warning)
                {
                    result.Enqueue(e.Message);
                }
            };

            return result;
        }

        /// <summary>
        /// Checks that the content is a PDF that contains the token
        /// </summary>
        /// <param name="pdf">Content to check</param>
        /// <param name="token">Text expected in the PDF</param>
        private static void AssertPdfWithToken(byte[] pdf, string token)
        {
            Assert.AreEqual(PDFHEADER, Encoding.ASCII.GetString(pdf, 0, PDFHEADER.Length));
            StringAssert.Contains(TestPdf.GetText(pdf), token);
        }

        #endregion

        #endregion
    }
}
