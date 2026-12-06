using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Tests.TestSupport;
using PdfSharp.Pdf.Advanced;
using UglyToad.PdfPig.Actions;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;
using PdfArray = PdfSharp.Pdf.PdfArray;
using PdfDictionary = PdfSharp.Pdf.PdfDictionary;
using PdfPage = PdfSharp.Pdf.PdfPage;
using PdfRectangle = PdfSharp.Pdf.PdfRectangle;
using XPoint = PdfSharp.Drawing.XPoint;
using XRect = PdfSharp.Drawing.XRect;

namespace OSKHtmlToPdf.Tests.Composition
{
    /// <summary>
    /// Tests of the strips of headers and footers drawn over the pages, on synthetic PDFs: areas of strips and lines, position
    /// and text of the strips read with PdfPig, copies, content streams shared by the copies (V10), grayscale and compression
    /// after the strips, links of the strips with their area moved, their destinations and the link options of their object
    /// </summary>
    [TestClass]
    public class StripOverlayTests
    {
        #region Constants

        /// <summary>
        /// Width and height of the A4 pages of the options, in points
        /// </summary>
        private const double PAGEWIDTH  = 210 * TestPdf.POINTSPERMILLIMETER;
        private const double PAGEHEIGHT = 297 * TestPdf.POINTSPERMILLIMETER;

        /// <summary>
        /// Height of the pages of the synthetic objects created by PDFsharp, in points
        /// </summary>
        private const double OBJECTPAGEHEIGHT = 842;

        /// <summary>
        /// Margins of the tests, in points
        /// </summary>
        private const double TOPMARGIN    = 60;
        private const double BOTTOMMARGIN = 50;
        private const double SIDEMARGIN   = 30;

        /// <summary>
        /// Height of the strips of the tests and their spacing, in points
        /// </summary>
        private const double STRIPHEIGHT = 14;
        private const double SPACING     = 6;

        /// <summary>
        /// Tolerance on the positions calculated, in points
        /// </summary>
        private const double TOLERANCE = 0.0001;

        /// <summary>
        /// Tolerance on the positions read with PdfPig, in points
        /// </summary>
        private const double READTOLERANCE = 0.01;

        /// <summary>
        /// Content of the page of the first synthetic object
        /// </summary>
        private const string PAGECONTENT = "BT /F1 24 Tf 72 720 Td (PAGEA) Tj ET";

        /// <summary>
        /// URLs of the objects, of the document of the footer and of the external links of the tests of the links
        /// </summary>
        private const string FIRSTURL    = "https://example.com/first.html";
        private const string SECONDURL   = "https://example.com/second.html";
        private const string FOOTERURL   = "https://example.com/footer.html";
        private const string EXTERNALURL = "https://example.org/";

        /// <summary>
        /// Area of the first link of a strip page, in points from its bottom left corner; the following links are moved to the
        /// right by <see cref="STRIPLINKSTEP"/>
        /// </summary>
        private const double STRIPLINKLEFT   = 10;
        private const double STRIPLINKBOTTOM = 6;
        private const double STRIPLINKRIGHT  = 50;
        private const double STRIPLINKTOP    = 16;
        private const double STRIPLINKSTEP   = 60;

        /// <summary>
        /// Pages of a copy of the linked objects: OWNA and MARKA of the first object, STARTB of the second
        /// </summary>
        private const int LINKEDCOPYLENGTH = 3;

        /// <summary>
        /// Length of the header and of the checksum of the zlib format, in bytes
        /// </summary>
        private const int ZLIBHEADERLENGTH   = 2;
        private const int ZLIBCHECKSUMLENGTH = 4;

        #endregion

        #region Methods

        #region Areas

        /// <summary>
        /// The header ends its spacing, line included, above the top margin; it is as wide as the page between the left and
        /// right margins
        /// </summary>
        /// <param name="line">Line of the header</param>
        /// <param name="expectedTop">Expected top of the strip from the top of the page</param>
        [TestMethod]
        [DataRow(false, TOPMARGIN - SPACING - STRIPHEIGHT)]
        [DataRow(true, TOPMARGIN - SPACING - HeaderFooterRenderer.LINETHICKNESS - STRIPHEIGHT)]
        public void GetStripArea_Header_EndsSpacingAboveTopMargin(bool line, double expectedTop)
        {
            // Arrange
            var strip = new PrintedStrip(HeaderFooterPosition.Header, Array.Empty<StripPart>(), STRIPHEIGHT, SPACING, line);

            // Act
            var area = StripOverlay.GetStripArea(strip, CreateMargins(), PAGEWIDTH, PAGEHEIGHT);

            // Assert
            Assert.AreEqual(expectedTop, area.Y, TOLERANCE);
            Assert.AreEqual(STRIPHEIGHT, area.Height, TOLERANCE);
            Assert.AreEqual(SIDEMARGIN, area.X, TOLERANCE);
            Assert.AreEqual(PAGEWIDTH - 2 * SIDEMARGIN, area.Width, TOLERANCE);
        }

        /// <summary>
        /// The footer starts its spacing, line included, below the bottom margin
        /// </summary>
        /// <param name="line">Line of the footer</param>
        /// <param name="expectedTop">Expected top of the strip from the top of the page</param>
        [TestMethod]
        [DataRow(false, PAGEHEIGHT - BOTTOMMARGIN + SPACING)]
        [DataRow(true, PAGEHEIGHT - BOTTOMMARGIN + SPACING + HeaderFooterRenderer.LINETHICKNESS)]
        public void GetStripArea_Footer_StartsSpacingBelowBottomMargin(bool line, double expectedTop)
        {
            // Arrange
            var strip = new PrintedStrip(HeaderFooterPosition.Footer, Array.Empty<StripPart>(), STRIPHEIGHT, SPACING, line);

            // Act
            var area = StripOverlay.GetStripArea(strip, CreateMargins(), PAGEWIDTH, PAGEHEIGHT);

            // Assert
            Assert.AreEqual(expectedTop, area.Y, TOLERANCE);
            Assert.AreEqual(STRIPHEIGHT, area.Height, TOLERANCE);
        }

        /// <summary>
        /// The line is 1 CSS pixel thick, at the spacing from the content: above it for the header, below for the footer
        /// </summary>
        /// <param name="isHeader">True for a header, false for a footer</param>
        /// <param name="expectedTop">Expected top of the line from the top of the page</param>
        [TestMethod]
        [DataRow(true, TOPMARGIN - SPACING - HeaderFooterRenderer.LINETHICKNESS)]
        [DataRow(false, PAGEHEIGHT - BOTTOMMARGIN + SPACING)]
        public void GetLineArea_Position_IsAtSpacingFromContent(bool isHeader, double expectedTop)
        {
            // Arrange
            var position = isHeader ? HeaderFooterPosition.Header : HeaderFooterPosition.Footer;
            var strip    = new PrintedStrip(position, Array.Empty<StripPart>(), STRIPHEIGHT, SPACING, true);

            // Act
            var area = StripOverlay.GetLineArea(strip, CreateMargins(), PAGEWIDTH, PAGEHEIGHT);

            // Assert
            Assert.AreEqual(expectedTop, area.Y, TOLERANCE);
            Assert.AreEqual(HeaderFooterRenderer.LINETHICKNESS, area.Height, TOLERANCE);
            Assert.AreEqual(SIDEMARGIN, area.X, TOLERANCE);
            Assert.AreEqual(PAGEWIDTH - 2 * SIDEMARGIN, area.Width, TOLERANCE);
        }

        #endregion

        #region Composition

        /// <summary>
        /// Each page of each copy receives the strip of its index once, at the position of the strip; the part of the strip
        /// page beyond the height of the strip is clipped
        /// </summary>
        /// <param name="collate">True to collate the copies</param>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Compose_HeaderWithTwoCopies_DrawsStripOfEachPageOnceAtPosition(bool collate)
        {
            // Arrange: the strip pages are 4 points higher than the strip, like the pages rounded up by the browser
            var stripWidth = PAGEWIDTH - 2 * SIDEMARGIN;
            var strips     = SyntheticPdf.CreateStrips(stripWidth, STRIPHEIGHT + 4, "STRIPA", "STRIPB");
            var printed    = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA", "PAGEB"));
            printed.Header = new PrintedStrip(HeaderFooterPosition.Header, strips, STRIPHEIGHT, SPACING, false);
            var options    = new PdfDocumentOptions { Copies = 2, Collate = collate, Compression = false };

            // Act
            var result = PdfComposer.Compose(new[] { printed }, options, IgnoreMessage);

            // Assert: the bottom of the strip is the spacing above the top margin, from the top of the page
            var expectedBottom = OBJECTPAGEHEIGHT - (TOPMARGIN - SPACING) + SyntheticPdf.STRIPTEXTBOTTOM;

            using (var document = TestPdf.Open(result))
            {
                var pages = document.GetPages().ToList();
                Assert.HasCount(4, pages);

                foreach (var page in pages)
                {
                    var pageToken  = page.GetWords().Single(word => word.Text.StartsWith("PAGE", StringComparison.Ordinal));
                    var stripWord  = page.GetWords().Single(word => word.Text.StartsWith("STRIP", StringComparison.Ordinal));
                    var stripToken = "STRIP" + pageToken.Text.Substring("PAGE".Length);
                    Assert.AreEqual(stripToken, stripWord.Text);
                    Assert.AreEqual(SIDEMARGIN + SyntheticPdf.STRIPTEXTLEFT, stripWord.Letters[0].StartBaseLine.X, READTOLERANCE);
                    Assert.AreEqual(expectedBottom - 4, stripWord.Letters[0].StartBaseLine.Y, READTOLERANCE);
                }
            }
        }

        /// <summary>
        /// V10: the copies of a page share their original content stream, which the strips do not change; each copy has its
        /// own content with a single call of the strip
        /// </summary>
        [TestMethod]
        public void Compose_FooterWithTwoCopies_KeepsSharedContentUnchanged()
        {
            // Arrange
            var strips  = SyntheticPdf.CreateStrips(PAGEWIDTH - 2 * SIDEMARGIN, STRIPHEIGHT, "STRIPA");
            var printed = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA"));
            printed.Footer = new PrintedStrip(HeaderFooterPosition.Footer, strips, STRIPHEIGHT, SPACING, true);
            var options = new PdfDocumentOptions { Copies = 2, Compression = false };

            // Act
            var result = PdfComposer.Compose(new[] { printed }, options, IgnoreMessage);

            // Assert
            using (var document = SyntheticPdf.Open(result))
            {
                var first  = GetContentReferences(document.Pages[0]);
                var second = GetContentReferences(document.Pages[1]);
                var shared = first.Intersect(second).ToList();
                Assert.HasCount(1, shared);
                Assert.AreEqual(PAGECONTENT, GetText(shared[0]).Trim());
                Assert.AreEqual(1, CountFormCalls(first.Except(shared)));
                Assert.AreEqual(1, CountFormCalls(second.Except(shared)));
            }

            Assert.AreEqual("PAGEA STRIPA PAGEA STRIPA", TestPdf.GetText(result).Replace("PAGEASTRIPA", "PAGEA STRIPA"));
        }

        /// <summary>
        /// A strip without content draws only its line, as a filled rectangle at the spacing from the content
        /// </summary>
        [TestMethod]
        public void Compose_LineOnly_DrawsLine()
        {
            // Arrange
            var printed = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA"));
            printed.Header = new PrintedStrip(HeaderFooterPosition.Header, Array.Empty<StripPart>(), 0, SPACING, true);

            // Act
            var result = PdfComposer.Compose(new[] { printed }, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var path   = document.GetPage(1).Paths.Single(candidate => candidate.IsFilled);
                var bounds = path.GetBoundingRectangle()!.Value;
                Assert.AreEqual(OBJECTPAGEHEIGHT - (TOPMARGIN - SPACING), bounds.Bottom, READTOLERANCE);
                Assert.AreEqual(HeaderFooterRenderer.LINETHICKNESS, bounds.Height, READTOLERANCE);
                Assert.AreEqual(SIDEMARGIN, bounds.Left, READTOLERANCE);
            }
        }

        /// <summary>
        /// A strip PDF with fewer pages than its object cannot be composed
        /// </summary>
        [TestMethod]
        public void Compose_StripWithFewerPages_Throws()
        {
            // Arrange
            var printed = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA", "PAGEB"));
            printed.Header = new PrintedStrip(HeaderFooterPosition.Header, SyntheticPdf.CreateStrips(100, STRIPHEIGHT, "STRIPA"),
                STRIPHEIGHT, SPACING, false);

            // Act and assert
            Assert.ThrowsExactly<InvalidOperationException>(
                () => PdfComposer.Compose(new[] { printed }, new PdfDocumentOptions(), IgnoreMessage));
        }

        /// <summary>
        /// With the grayscale the overlay is the last content stream, after the strips, so the strips turn gray too; with the
        /// compression every content stream is compressed, the ones of the strips included
        /// </summary>
        [TestMethod]
        public void Compose_GrayscaleAndCompression_ApplyAfterStrips()
        {
            // Arrange
            var printed = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA"));
            printed.Header = new PrintedStrip(HeaderFooterPosition.Header,
                SyntheticPdf.CreateStrips(PAGEWIDTH - 2 * SIDEMARGIN, STRIPHEIGHT, "STRIPA"), STRIPHEIGHT, SPACING, true);
            var options = new PdfDocumentOptions { Grayscale = true };

            // Act
            var result = PdfComposer.Compose(new[] { printed }, options, IgnoreMessage);

            // Assert
            using (var document = SyntheticPdf.Open(result))
            {
                var contents = GetContentReferences(document.Pages[0]);
                var overlay  = (PdfDictionary)contents[contents.Count - 1].Value;
                Assert.Contains(GrayscaleOverlay.STATENAME + " gs", Encoding.ASCII.GetString(overlay.Stream.UnfilteredValue));
                Assert.Contains("Do", Encoding.ASCII.GetString(((PdfDictionary)contents[contents.Count - 2].Value).Stream.UnfilteredValue));
                Assert.IsTrue(contents.All(content =>
                    ((PdfDictionary)content.Value).Elements.GetName(SyntheticPdf.FILTERKEY) == SyntheticPdf.FLATEDECODE));
            }

            StringAssert.Contains(TestPdf.GetText(result), "STRIPA");
        }

        /// <summary>
        /// Intervento 010: PDFsharp writes the content of the form of a strip with its Flate encoder, without the Adler-32
        /// checksum, also when the compression is disabled. With the compression every Flate stream of the composed PDF, the
        /// forms of the strips included, has the complete zlib format; without the compression no stream is compressed
        /// </summary>
        /// <param name="compression">Compression of the streams</param>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Compose_StripsWithCopies_WritesFormsInCompleteZlibFormatOrUncompressed(bool compression)
        {
            // Arrange: synthetic PDFs without compressed streams
            var stripWidth = PAGEWIDTH - 2 * SIDEMARGIN;
            var printed    = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA", "PAGEB"));
            printed.Header = new PrintedStrip(HeaderFooterPosition.Header,
                SyntheticPdf.CreateStrips(stripWidth, STRIPHEIGHT, "HEADA", "HEADB"), STRIPHEIGHT, SPACING, true);
            printed.Footer = new PrintedStrip(HeaderFooterPosition.Footer,
                SyntheticPdf.CreateStrips(stripWidth, STRIPHEIGHT, "FOOTA", "FOOTB"), STRIPHEIGHT, SPACING, false);
            var options    = new PdfDocumentOptions { Copies = 2, Grayscale = true, Compression = compression };

            // Act
            var result = PdfComposer.Compose(new[] { printed }, options, IgnoreMessage);

            // Assert: the forms are in the document, with the compression in the complete zlib format
            using (var document = SyntheticPdf.Open(result))
            {
                var streams = document.Internals.GetAllObjects().OfType<PdfDictionary>()
                    .Where(dictionary => dictionary.Stream != null).ToList();
                var forms   = streams.Where(dictionary => dictionary.Elements.GetName("/Subtype") == "/Form").ToList();
                var flate   = streams.Where(dictionary => dictionary.Elements.GetName(SyntheticPdf.FILTERKEY) == SyntheticPdf.FLATEDECODE)
                    .ToList();
                Assert.HasCount(4, forms);

                if (compression)
                {
                    Assert.IsTrue(forms.All(form => flate.Contains(form)));
                    Assert.IsTrue(flate.All(dictionary => IsCompleteZlib(dictionary.Stream.Value)));
                }
                else
                {
                    Assert.IsEmpty(flate);
                }
            }

            // The strips are still readable, on every page of both copies
            using (var document = TestPdf.Open(result))
            {
                var words = document.GetPages()
                    .Select(page => string.Join(" ", page.GetWords().Select(word => word.Text).OrderBy(text => text, StringComparer.Ordinal)))
                    .ToArray();
                CollectionAssert.AreEqual(new[] { "FOOTA HEADA PAGEA", "FOOTB HEADB PAGEB", "FOOTA HEADA PAGEA", "FOOTB HEADB PAGEB" }, words);
            }
        }

        /// <summary>
        /// The composed PDF with strips, two copies, grayscale and compression passes the structural check of qpdf without
        /// errors and warnings; inconclusive where qpdf is not available
        /// </summary>
        /// <param name="compression">Compression of the streams</param>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Compose_StripsWithCopiesAndGrayscale_PassesQpdfCheck(bool compression)
        {
            // Arrange
            var stripWidth = PAGEWIDTH - 2 * SIDEMARGIN;
            var printed    = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA", "PAGEB"));
            printed.Header = new PrintedStrip(HeaderFooterPosition.Header,
                SyntheticPdf.CreateStrips(stripWidth, STRIPHEIGHT, "HEADA", "HEADB"), STRIPHEIGHT, SPACING, true);
            printed.Footer = new PrintedStrip(HeaderFooterPosition.Footer,
                SyntheticPdf.CreateStrips(stripWidth, STRIPHEIGHT, "FOOTA", "FOOTB"), STRIPHEIGHT, SPACING, false);
            var options    = new PdfDocumentOptions { Copies = 2, Grayscale = true, Compression = compression };

            // Act
            var result = PdfComposer.Compose(new[] { printed }, options, IgnoreMessage);

            // Assert
            var check = Qpdf.Check(result);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        #endregion

        #region Shared strips

        /// <summary>
        /// Interventions 007 and 008: two objects that share the PDF of their strips receive each the strips from its first
        /// page, in every copy
        /// </summary>
        [TestMethod]
        public void Compose_ObjectsSharingStrips_DrawsStripsFromFirstPageOfEachObject()
        {
            // Arrange: the first object has one page, the second two
            var objects = CreateObjectsSharingStrips(true);
            var options = new PdfDocumentOptions { Copies = 2, Compression = false };

            // Act
            var result = PdfComposer.Compose(objects, options, IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var pages = document.GetPages().ToList();
                Assert.HasCount(6, pages);

                foreach (var page in pages)
                {
                    var pageToken = page.GetWords().Single(word => word.Text.StartsWith("PAGE", StringComparison.Ordinal));
                    var stripWord = page.GetWords().Single(word => word.Text.StartsWith("STRIP", StringComparison.Ordinal));
                    Assert.AreEqual("STRIP" + pageToken.Text.Substring("PAGE".Length), stripWord.Text);
                }
            }

            var check = Qpdf.Check(result);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        /// <summary>
        /// V2: a PDF of strips shared by two objects is opened once, so its font is imported once; the same content in two
        /// separate arrays is opened twice and its font imported twice
        /// </summary>
        [TestMethod]
        public void Compose_ObjectsSharingStrips_ImportsResourcesOnce()
        {
            // Arrange
            var shared   = CreateObjectsSharingStrips(true);
            var separate = CreateObjectsSharingStrips(false);
            var options  = new PdfDocumentOptions { Compression = false };

            // Act
            var sharedFonts   = CountFonts(PdfComposer.Compose(shared, options, IgnoreMessage));
            var separateFonts = CountFonts(PdfComposer.Compose(separate, options, IgnoreMessage));

            // Assert: one font for each object and one for the strips
            Assert.AreEqual(3, sharedFonts);
            Assert.AreEqual(sharedFonts + 1, separateFonts);
        }

        /// <summary>
        /// A PDF of strips with fewer pages than the object needs from its first page stops the drawing
        /// </summary>
        [TestMethod]
        public void Apply_SharedStripsShorterThanObject_Throws()
        {
            // Arrange: the second object starts at the last strip and has two pages
            var objects = CreateObjectsSharingStrips(true);
            var strips  = objects[1].Header!;
            objects[1].Header = new PrintedStrip(strips.Position, strips.Parts[0].Pdf, 2, strips.Height, strips.Spacing,
                strips.Line);

            // Act and assert
            Assert.ThrowsExactly<InvalidOperationException>(() => StripOverlay.Apply(objects,
                new[] { new[] { CreateImportedPages(1), CreateImportedPages(2) } }, new PdfDocumentOptions()));
        }

        #endregion

        #region Strips in several parts

        /// <summary>
        /// Intervento 015: an object with its strips in two PDFs receives on each page the strip of its part, in every copy,
        /// and the links of the strip only on the pages of their part
        /// </summary>
        [TestMethod]
        public void Compose_StripsInSeveralParts_DrawsStripOfEachPageFromItsPart()
        {
            // Arrange: the first part starts at the second strip of its PDF, the second covers the last page with a link
            var printed = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA", "PAGEB", "PAGEC"));
            var first   = SyntheticPdf.CreateStrips(PAGEWIDTH - 2 * SIDEMARGIN, STRIPHEIGHT, "STRIPX", "STRIPA", "STRIPB");
            var second  = SyntheticPdf.CreateStripDocument(PAGEWIDTH - 2 * SIDEMARGIN, STRIPHEIGHT, "STRIPC");
            SyntheticPdf.AddUriLink(second, 0, EXTERNALURL, CreateStripLinkRectangle(0));
            printed.Header = new PrintedStrip(HeaderFooterPosition.Header,
                new[] { new StripPart(first, 1, 0), new StripPart(SyntheticPdf.Save(second), 0, 2) }, STRIPHEIGHT, SPACING,
                false);
            var options = new PdfDocumentOptions { Copies = 2, Compression = false };

            // Act
            var result = PdfComposer.Compose(new[] { printed }, options, IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var pages = document.GetPages().ToList();
                Assert.HasCount(6, pages);

                foreach (var page in pages)
                {
                    var pageToken = page.GetWords().Single(word => word.Text.StartsWith("PAGE", StringComparison.Ordinal));
                    var stripWord = page.GetWords().Single(word => word.Text.StartsWith("STRIP", StringComparison.Ordinal));
                    var letter    = pageToken.Text.Substring("PAGE".Length);
                    Assert.AreEqual("STRIP" + letter, stripWord.Text);
                    Assert.HasCount(letter == "C" ? 1 : 0, page.GetAnnotations().ToList());
                }
            }

            var check = Qpdf.Check(result);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        /// <summary>
        /// Intervento 015: a part whose PDF has fewer strips than the pages it covers, up to the next part, stops the drawing
        /// </summary>
        [TestMethod]
        public void Apply_PartShorterThanItsPages_Throws()
        {
            // Arrange: the first part covers two pages with one strip
            var printed = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA", "PAGEB", "PAGEC"));
            var first   = SyntheticPdf.CreateStrips(PAGEWIDTH - 2 * SIDEMARGIN, STRIPHEIGHT, "STRIPA");
            var second  = SyntheticPdf.CreateStrips(PAGEWIDTH - 2 * SIDEMARGIN, STRIPHEIGHT, "STRIPC");
            printed.Header = new PrintedStrip(HeaderFooterPosition.Header,
                new[] { new StripPart(first, 0, 0), new StripPart(second, 0, 2) }, STRIPHEIGHT, SPACING, false);

            // Act and assert
            Assert.ThrowsExactly<InvalidOperationException>(() => StripOverlay.Apply(new[] { printed },
                new[] { new[] { CreateImportedPages(3) } }, new PdfDocumentOptions()));
        }

        #endregion

        #region Links

        /// <summary>
        /// The area of a link of a strip moves with the strip, measured from the top left corner of its page, and is clipped
        /// to the area of the strip; a link in the clipped part of the strip page has no area
        /// </summary>
        /// <param name="linkLeft">Left of the link on the strip page</param>
        /// <param name="linkBottom">Bottom of the link on the strip page</param>
        /// <param name="linkRight">Right of the link on the strip page</param>
        /// <param name="linkTop">Top of the link on the strip page</param>
        /// <param name="expected">Expected left, top, width and height on the page; empty for no area</param>
        [TestMethod]
        [DataRow(10, 6, 50, 16, new[] { 40d, 42, 40, 10 })]
        [DataRow(10, 0, 50, 8, new[] { 40d, 50, 40, 4 })]
        [DataRow(190, 6, 260, 16, new[] { 220d, 42, 10, 10 })]
        [DataRow(10, 0, 50, 3, new double[0])]
        public void GetLinkArea_LinkOnStripPage_MovesAndClipsToStripArea(double linkLeft, double linkBottom, double linkRight,
            double linkTop, double[] expected)
        {
            // Arrange: strip page 4 points higher than the strip, like the pages rounded up by the browser
            var link      = new PdfRectangle(new XPoint(linkLeft, linkBottom), new XPoint(linkRight, linkTop));
            var stripBox  = new PdfRectangle(new XPoint(0, 0), new XPoint(200, STRIPHEIGHT + 4));
            var stripArea = new XRect(SIDEMARGIN, 40, 200, STRIPHEIGHT);

            // Act
            var result = StripOverlay.GetLinkArea(link, stripBox, stripArea);

            // Assert
            if (expected.Length == 0)
            {
                Assert.IsNull(result);
            }
            else
            {
                Assert.IsNotNull(result);
                Assert.AreEqual(expected[0], result.Value.X, TOLERANCE);
                Assert.AreEqual(expected[1], result.Value.Y, TOLERANCE);
                Assert.AreEqual(expected[2], result.Value.Width, TOLERANCE);
                Assert.AreEqual(expected[3], result.Value.Height, TOLERANCE);
            }
        }

        /// <summary>
        /// The external link of a strip is recreated on every page of every copy, with the area moved to the strip; the
        /// internal link of the document of the strip is not recreated
        /// </summary>
        [TestMethod]
        public void Compose_StripWithLinks_RecreatesExternalLinkOnEveryCopy()
        {
            // Arrange: the link is 6 points above the bottom of a strip page 4 points higher than the strip
            var printed = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA"));
            printed.Header = new PrintedStrip(HeaderFooterPosition.Header,
                CreateLinkedStrips(EXTERNALURL, "/top"), STRIPHEIGHT, SPACING, false);
            var options = new PdfDocumentOptions { Copies = 2 };

            // Act
            var result = PdfComposer.Compose(new[] { printed }, options, IgnoreMessage);

            // Assert: the strip ends the spacing above the top margin, its page is drawn from its top
            var stripTop = OBJECTPAGEHEIGHT - (TOPMARGIN - SPACING - STRIPHEIGHT);

            using (var document = TestPdf.Open(result))
            {
                foreach (var page in document.GetPages())
                {
                    var link = page.GetAnnotations().Single();
                    Assert.AreEqual(EXTERNALURL, ((UriAction)link.Action!).Uri);
                    Assert.AreEqual(SIDEMARGIN + STRIPLINKLEFT, link.Rectangle.Left, READTOLERANCE);
                    Assert.AreEqual(SIDEMARGIN + STRIPLINKRIGHT, link.Rectangle.Right, READTOLERANCE);
                    Assert.AreEqual(stripTop - (STRIPHEIGHT + 4 - STRIPLINKTOP), link.Rectangle.Top, READTOLERANCE);
                    Assert.AreEqual(stripTop - (STRIPHEIGHT + 4 - STRIPLINKBOTTOM), link.Rectangle.Bottom, READTOLERANCE);
                }
            }
        }

        /// <summary>
        /// The links of a strip to the objects of the document point to the pages of the same copy: to the start of another
        /// object, also on a page whose only annotation was a position marker, and to the marker of an element of the object
        /// of the strip
        /// </summary>
        /// <param name="collate">True to collate the copies</param>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Compose_StripLinksToObjects_PointToSameCopy(bool collate)
        {
            // Arrange
            var objects = CreateObjectsWithLinkedFooter(new[] { SECONDURL, FIRSTURL + "#own" }, true, true);
            var options = new PdfDocumentOptions { Copies = 2, Collate = collate };

            // Act
            var result = PdfComposer.Compose(objects, options, IgnoreMessage);

            // Assert: a copy has OWNA, whose only annotation was a marker, MARKA, with the marker of the element, and STARTB;
            // both pages of the first object have the links of their strip
            using (var document = TestPdf.Open(result))
            {
                for (var copy = 0; copy < 2; copy++)
                {
                    var marked = GetCopyPageNumber(options, LINKEDCOPYLENGTH, copy, 1);

                    for (var pageIndex = 0; pageIndex < 2; pageIndex++)
                    {
                        var page  = document.GetPage(GetCopyPageNumber(options, LINKEDCOPYLENGTH, copy, pageIndex));
                        var links = page.GetAnnotations().Select(link => (GoToAction)link.Action!).ToArray();
                        Assert.HasCount(2, links);
                        Assert.AreEqual(GetCopyPageNumber(options, LINKEDCOPYLENGTH, copy, 2), links[0].Destination.PageNumber);
                        Assert.AreEqual(marked, links[1].Destination.PageNumber);
                        Assert.AreEqual(SyntheticPdf.LINKTOP + TOPMARGIN, links[1].Destination.Coordinates.Top!.Value, READTOLERANCE);
                    }
                }
            }
        }

        /// <summary>
        /// The links of a strip follow the link options of their object: the links to the objects are internal links, the
        /// links to a URL external links
        /// </summary>
        /// <param name="internalLinks">Internal links of the object</param>
        /// <param name="externalLinks">External links of the object</param>
        /// <param name="expectedInternal">Expected number of internal links</param>
        /// <param name="expectedExternal">Expected number of external links</param>
        [TestMethod]
        [DataRow(true, true, 1, 1)]
        [DataRow(false, true, 0, 1)]
        [DataRow(true, false, 1, 0)]
        public void Compose_StripLinks_FollowLinkOptionsOfObject(bool internalLinks, bool externalLinks, int expectedInternal,
            int expectedExternal)
        {
            // Arrange
            var objects = CreateObjectsWithLinkedFooter(new[] { SECONDURL, EXTERNALURL }, internalLinks, externalLinks);

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var actions = document.GetPage(1).GetAnnotations().Select(link => link.Action).ToArray();
                Assert.AreEqual(expectedInternal, actions.OfType<GoToAction>().Count());
                Assert.AreEqual(expectedExternal, actions.OfType<UriAction>().Count());
            }
        }

        /// <summary>
        /// The composed PDF with the links of the strips in two copies passes the structural check of qpdf without errors and
        /// warnings; inconclusive where qpdf is not available
        /// </summary>
        [TestMethod]
        public void Compose_StripLinksWithCopies_PassesQpdfCheck()
        {
            // Arrange
            var objects = CreateObjectsWithLinkedFooter(new[] { SECONDURL, FIRSTURL + "#own", EXTERNALURL }, true, true);

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions { Copies = 2, Grayscale = true }, IgnoreMessage);

            // Assert
            var check = Qpdf.Check(result);
            Assert.AreEqual(Qpdf.EXITCODESUCCESS, check.ExitCode, check.Output);
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Creates the margins of the tests
        /// </summary>
        /// <returns>Margins</returns>
        private static Margins CreateMargins()
            => new Margins(new Length(TOPMARGIN, LengthUnit.Point), new Length(SIDEMARGIN, LengthUnit.Point),
                new Length(BOTTOMMARGIN, LengthUnit.Point), new Length(SIDEMARGIN, LengthUnit.Point));

        /// <summary>
        /// Creates a printed object without links, with the margins of the tests
        /// </summary>
        /// <param name="pdf">PDF of the object</param>
        /// <returns>Printed object without strips</returns>
        private static PrintedObject CreatePrintedObject(byte[] pdf)
            => TestPrintedObject.Create(pdf, 0, PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>")), CreateMargins(),
                new ObjectLinks(), Array.Empty<FragmentResolution>());

        /// <summary>
        /// Creates two objects with the header from the same PDF of strips, STRIPA for the page PAGEA of the first object,
        /// STRIPB and STRIPC for the pages PAGEB and PAGEC of the second
        /// </summary>
        /// <param name="shared">True for a single array of the PDF; false for two arrays with the same content, as two
        /// documents printed separately</param>
        /// <returns>Printed objects</returns>
        private static PrintedObject[] CreateObjectsSharingStrips(bool shared)
        {
            var strips  = SyntheticPdf.CreateStrips(PAGEWIDTH - 2 * SIDEMARGIN, STRIPHEIGHT, "STRIPA", "STRIPB", "STRIPC");
            var first   = CreatePrintedObject(SyntheticPdf.Create(null, "PAGEA"));
            var second  = TestPrintedObject.Create(SyntheticPdf.Create(null, "PAGEB", "PAGEC"), 1,
                PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>")), CreateMargins(), new ObjectLinks(),
                Array.Empty<FragmentResolution>());
            first.Header  = new PrintedStrip(HeaderFooterPosition.Header, strips, 0, STRIPHEIGHT, SPACING, false);
            second.Header = new PrintedStrip(HeaderFooterPosition.Header, shared ? strips : (byte[])strips.Clone(), 1, STRIPHEIGHT,
                SPACING, true);

            return new[] { first, second };
        }

        /// <summary>
        /// Creates the pages of an object in a new document, as imported by the composition
        /// </summary>
        /// <param name="pageCount">Number of pages</param>
        /// <returns>Pages of the object</returns>
        private static PdfPage[] CreateImportedPages(int pageCount)
        {
            var document = new PdfSharp.Pdf.PdfDocument();

            return Enumerable.Range(0, pageCount).Select(index => document.AddPage()).ToArray();
        }

        /// <summary>
        /// Counts the font dictionaries of a PDF
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Number of indirect objects of type font</returns>
        private static int CountFonts(byte[] pdf)
        {
            int result;

            using (var document = SyntheticPdf.Open(pdf))
            {
                result = document.Internals.GetAllObjects()
                    .OfType<PdfDictionary>()
                    .Count(dictionary => dictionary.Elements.GetName("/Type") == "/Font");
            }

            return result;
        }

        /// <summary>
        /// Creates the PDF of the strips of a single page, 4 points higher than the strip, with a link to a URL and an internal
        /// link to a named destination
        /// </summary>
        /// <param name="uri">URL of the first link</param>
        /// <param name="name">Name of the destination of the second link, with the leading slash</param>
        /// <returns>Content of the PDF</returns>
        private static byte[] CreateLinkedStrips(string uri, string name)
        {
            byte[] result;

            using (var strips = SyntheticPdf.CreateStripDocument(PAGEWIDTH - 2 * SIDEMARGIN, STRIPHEIGHT + 4, "STRIPA"))
            {
                SyntheticPdf.AddUriLink(strips, 0, uri, CreateStripLinkRectangle(0));
                SyntheticPdf.AddNamedLink(strips, 0, name, CreateStripLinkRectangle(1));
                result = SyntheticPdf.Save(strips);
            }

            return result;
        }

        /// <summary>
        /// Creates two objects whose links are only in the footer of the first: the first object (FIRSTURL) has the pages OWNA,
        /// whose only annotation is a marker that no link uses, and MARKA, with the marker of the element <c>own</c>; the
        /// second object (SECONDURL) has the page STARTB
        /// </summary>
        /// <param name="links">URLs of the links of the footer, written on every strip page from left to right</param>
        /// <param name="internalLinks">Internal links of the first object</param>
        /// <param name="externalLinks">External links of the first object</param>
        /// <returns>Printed objects</returns>
        private static PrintedObject[] CreateObjectsWithLinkedFooter(string[] links, bool internalLinks, bool externalLinks)
        {
            byte[] firstPdf;
            byte[] stripsPdf;
            var    options     = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>"));
            var    objectLinks = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, Array.Empty<string>(),
                    new[] { new ScannedObject(new[] { FOOTERURL }, links) }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            options.InternalLinks = internalLinks;
            options.ExternalLinks = externalLinks;

            using (var source = SyntheticPdf.CreateDocument(null, "OWNA", "MARKA"))
            {
                SyntheticPdf.AddUriLink(source, 0, ElementLocator.GetMarkerUri(0, 1));
                SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(0, 0));
                firstPdf = SyntheticPdf.Save(source);
            }

            using (var strips = SyntheticPdf.CreateStripDocument(PAGEWIDTH - 2 * SIDEMARGIN, STRIPHEIGHT, "FOOTA", "FOOTB"))
            {
                for (var pageIndex = 0; pageIndex < strips.PageCount; pageIndex++)
                {
                    for (var index = 0; index < links.Length; index++)
                    {
                        SyntheticPdf.AddUriLink(strips, pageIndex, links[index], CreateStripLinkRectangle(index));
                    }
                }

                stripsPdf = SyntheticPdf.Save(strips);
            }

            var first = TestPrintedObject.Create(firstPdf, 0, options, CreateMargins(), objectLinks[0],
                objectLinks[0].Destinations.Select(destination => FragmentResolution.Marked).ToArray());
            first.Footer = new PrintedStrip(HeaderFooterPosition.Footer, stripsPdf, STRIPHEIGHT, SPACING, false);

            return new[]
            {
                first,
                TestPrintedObject.Create(SyntheticPdf.Create(null, "STARTB"), 1, PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>")),
                    CreateMargins(), objectLinks[1], Array.Empty<FragmentResolution>()),
            };
        }

        /// <summary>
        /// Creates the area of a link of a strip page
        /// </summary>
        /// <param name="index">Index of the link, from left to right</param>
        /// <returns>Area in points from the bottom left corner of the strip page</returns>
        private static PdfRectangle CreateStripLinkRectangle(int index)
            => new PdfRectangle(new XPoint(STRIPLINKLEFT + index * STRIPLINKSTEP, STRIPLINKBOTTOM),
                new XPoint(STRIPLINKRIGHT + index * STRIPLINKSTEP, STRIPLINKTOP));

        /// <summary>
        /// Gets the number of a page of a copy in the composed document, from the collation of the document
        /// </summary>
        /// <param name="options">Options of the document, with copies and collation</param>
        /// <param name="copyLength">Number of pages of a copy</param>
        /// <param name="copy">Copy, from 0</param>
        /// <param name="pageIndex">Index of the page in the copy</param>
        /// <returns>Page number, from 1</returns>
        private static int GetCopyPageNumber(PdfDocumentOptions options, int copyLength, int copy, int pageIndex)
            => options.Collate ? copy * copyLength + pageIndex + 1 : pageIndex * options.Copies + copy + 1;

        /// <summary>
        /// Gets the references to the content streams of a page
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>References, in order</returns>
        private static System.Collections.Generic.List<PdfReference> GetContentReferences(PdfPage page)
        {
            var contents = page.Elements["/Contents"];
            var array    = contents is PdfReference reference ? reference.Value as PdfArray : contents as PdfArray;

            return array == null
                ? new System.Collections.Generic.List<PdfReference> { (PdfReference)contents! }
                : array.Elements.Cast<PdfReference>().ToList();
        }

        /// <summary>
        /// Gets the text of a content stream, uncompressed
        /// </summary>
        /// <param name="reference">Reference to the content stream</param>
        /// <returns>Operators of the stream</returns>
        private static string GetText(PdfReference reference)
            => Encoding.ASCII.GetString(((PdfDictionary)reference.Value).Stream.UnfilteredValue);

        /// <summary>
        /// Counts the calls of forms (operator Do) in content streams
        /// </summary>
        /// <param name="references">References to the content streams</param>
        /// <returns>Number of calls</returns>
        private static int CountFormCalls(System.Collections.Generic.IEnumerable<PdfReference> references)
            => references.Sum(reference => GetText(reference).Split(new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                .Count(token => token == "Do"));

        /// <summary>
        /// Checks that the data of a stream are in the complete zlib format: header, deflate data and Adler-32 checksum of the
        /// uncompressed data, which the Flate encoder of PDFsharp omits
        /// </summary>
        /// <param name="data">Data of the stream, compressed</param>
        /// <returns>True if the checksum at the end is the one of the deflate data before it</returns>
        private static bool IsCompleteZlib(byte[] data)
        {
            bool result;

            try
            {
                using (var input = new MemoryStream(data, ZLIBHEADERLENGTH, data.Length - ZLIBHEADERLENGTH - ZLIBCHECKSUMLENGTH, false))
                using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
                using (var output = new MemoryStream())
                {
                    deflate.CopyTo(output);

                    var checksum = ZlibCompressor.ComputeAdler32(output.ToArray());
                    var written  = (uint)(data[data.Length - 4] << 24 | data[data.Length - 3] << 16 | data[data.Length - 2] << 8
                        | data[data.Length - 1]);
                    result = data[0] == ZlibCompressor.HEADERMETHOD && checksum == written;
                }
            }
            catch (InvalidDataException)
            {
                // Deflate data truncated where the checksum should start
                result = false;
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
