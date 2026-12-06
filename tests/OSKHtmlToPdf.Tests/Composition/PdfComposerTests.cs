using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Tests.TestSupport;
using PdfArray = PdfSharp.Pdf.PdfArray;
using PdfDictionary = PdfSharp.Pdf.PdfDictionary;
using PdfPage = PdfSharp.Pdf.PdfPage;
using PdfSharp.Pdf.Advanced;
using UglyToad.PdfPig.Actions;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Composition
{
    /// <summary>
    /// Tests of the composition on synthetic PDFs: summary of the printed PDFs, order of the pages, links between objects and
    /// link options, title, creator and compression
    /// </summary>
    [TestClass]
    public class PdfComposerTests
    {
        #region Constants

        private const string FIRSTTITLE  = "First object";
        private const string SECONDTITLE = "Second object";

        /// <summary>
        /// Title with characters outside ASCII and outside Latin-1
        /// </summary>
        private const string NONASCIITITLE = "Perché € – Ελληνικά";

        /// <summary>
        /// Name and ordinate of the destination of the internal links
        /// </summary>
        private const string TARGETNAME = "/target";
        private const double TARGETTOP  = 700;

        /// <summary>
        /// URL of the external links
        /// </summary>
        private const string LINKURI = "https://example.com/";

        /// <summary>
        /// URLs of the two objects of the tests of the links between objects
        /// </summary>
        private const string FIRSTURL  = "https://example.com/first.html";
        private const string SECONDURL = "https://example.com/second.html";

        /// <summary>
        /// Ordinate of the top edge of the pages created by PDFsharp (A4), in points from the bottom
        /// </summary>
        private const double PAGETOP = 842;

        /// <summary>
        /// Number of pages of a copy of the linked objects (<see cref="CreateLinkedObjects"/>)
        /// </summary>
        private const int LINKEDPAGECOUNT = 3;

        #endregion

        #region Methods

        #region Pages

        /// <summary>
        /// The pages of the objects are imported in the order of the objects and of their pages
        /// </summary>
        [TestMethod]
        public void Compose_TwoObjects_ImportsPagesInOrder()
        {
            // Arrange
            var objectPdfs = new[]
            {
                SyntheticPdf.Create(FIRSTTITLE, "PAGEA1", "PAGEA2"),
                SyntheticPdf.Create(SECONDTITLE, "PAGEB1"),
            };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var texts = document.GetPages().Select(page => page.Text).ToArray();
                CollectionAssert.AreEqual(new[] { "PAGEA1", "PAGEA2", "PAGEB1" }, texts);
            }
        }

        /// <summary>
        /// The summary of a printed PDF has its number of pages and its title, empty if it has none
        /// </summary>
        /// <param name="title">Title of the PDF; null for none</param>
        /// <param name="expectedTitle">Expected title</param>
        [TestMethod]
        [DataRow(FIRSTTITLE, FIRSTTITLE)]
        [DataRow(null, "")]
        public void ReadPrinted_PrintedPdf_ReturnsPageCountAndTitle(string? title, string expectedTitle)
        {
            // Arrange
            var pdf = SyntheticPdf.Create(title, "PAGEA", "PAGEB", "PAGEC");

            // Act
            var summary = PdfComposer.ReadPrinted(pdf, 0);

            // Assert
            Assert.AreEqual(3, summary.PageCount);
            Assert.AreEqual(expectedTitle, summary.Title);
            Assert.IsEmpty(summary.Markers);
        }

        /// <summary>
        /// The summary of a printed PDF contains the positions of the markers of its object, and not of other objects
        /// </summary>
        [TestMethod]
        public void ReadPrinted_PdfWithMarkers_ReturnsMarkersOfObject()
        {
            // Arrange
            byte[] pdf;

            using (var source = SyntheticPdf.CreateDocument(FIRSTTITLE, "PAGEA", "PAGEB"))
            {
                SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(2, 4));
                SyntheticPdf.AddUriLink(source, 0, ElementLocator.GetMarkerUri(1, 0));
                pdf = SyntheticPdf.Save(source);
            }

            // Act
            var summary = PdfComposer.ReadPrinted(pdf, 2);

            // Assert
            Assert.HasCount(1, summary.Markers);
            Assert.AreEqual(1, summary.Markers[4].PageIndex);
            Assert.AreEqual(SyntheticPdf.LINKTOP, summary.Markers[4].Top);
        }

        /// <summary>
        /// At least one printed PDF is required
        /// </summary>
        [TestMethod]
        public void Compose_NoObjects_ThrowsArgumentException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => PdfComposer.Compose(CreatePrintedObjects(Array.Empty<byte[]>()), new PdfDocumentOptions(), IgnoreMessage));
        }

        /// <summary>
        /// A printed PDF that cannot be read makes the composition fail
        /// </summary>
        [TestMethod]
        public void Compose_InvalidPdf_Throws()
        {
            // Arrange
            var objectPdfs = new[] { new byte[] { 1, 2, 3 } };

            // Act and assert
            Assert.Throws<Exception>(() => PdfComposer.Compose(CreatePrintedObjects(objectPdfs), new PdfDocumentOptions(), IgnoreMessage));
        }

        /// <summary>
        /// The internal links of every object point to the pages of the same object, also when two objects define the same
        /// destination name (as two printed pages with the same id do)
        /// </summary>
        [TestMethod]
        public void Compose_TwoObjectsWithSameDestinationName_LinksPointToOwnObject()
        {
            // Arrange
            var objectPdfs = new[] { CreateObjectWithInternalLink("A"), CreateObjectWithInternalLink("B") };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), new PdfDocumentOptions(), IgnoreMessage);

            // Assert: pages LINKSA, TARGETA, LINKSB, TARGETB
            using (var document = TestPdf.Open(result))
            {
                var targets = new[] { 1, 3 }
                    .Select(pageNumber => document.GetPage(pageNumber).GetAnnotations().Single().Action)
                    .Cast<GoToAction>()
                    .Select(action => action.Destination.PageNumber)
                    .ToArray();
                CollectionAssert.AreEqual(new[] { 2, 4 }, targets);
            }
        }

        #endregion

        #region Copies

        /// <summary>
        /// With collation the whole sequence of the pages is repeated for each copy
        /// </summary>
        [TestMethod]
        public void GetPageOrder_Collated_RepeatsWholeSequence()
        {
            // Act
            var result = PdfComposer.GetPageOrder(new[] { 2, 1 }, 2, true);

            // Assert
            var expected = new[] { (0, 0, 0), (0, 0, 1), (0, 1, 0), (1, 0, 0), (1, 0, 1), (1, 1, 0) };
            CollectionAssert.AreEqual(expected, result);
        }

        /// <summary>
        /// Without collation every page is repeated for each copy before the next one, also across the objects
        /// </summary>
        [TestMethod]
        public void GetPageOrder_NotCollated_RepeatsEachPage()
        {
            // Act
            var result = PdfComposer.GetPageOrder(new[] { 2, 1 }, 2, false);

            // Assert
            var expected = new[] { (0, 0, 0), (1, 0, 0), (0, 0, 1), (1, 0, 1), (0, 1, 0), (1, 1, 0) };
            CollectionAssert.AreEqual(expected, result);
        }

        /// <summary>
        /// With one copy the order is the one of the objects and of their pages, collated or not
        /// </summary>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void GetPageOrder_OneCopy_KeepsOrderOfObjects(bool collate)
        {
            // Act
            var result = PdfComposer.GetPageOrder(new[] { 2, 1 }, 1, collate);

            // Assert
            var expected = new[] { (0, 0, 0), (0, 0, 1), (0, 1, 0) };
            CollectionAssert.AreEqual(expected, result);
        }

        /// <summary>
        /// The copies of the pages of all the objects follow the collation
        /// </summary>
        [TestMethod]
        [DataRow(true, new[] { "PAGEA1", "PAGEA2", "PAGEB1", "PAGEA1", "PAGEA2", "PAGEB1" })]
        [DataRow(false, new[] { "PAGEA1", "PAGEA1", "PAGEA2", "PAGEA2", "PAGEB1", "PAGEB1" })]
        public void Compose_TwoCopies_ImportsPagesInOrderOfCollation(bool collate, string[] expectedTexts)
        {
            // Arrange
            var objectPdfs = new[]
            {
                SyntheticPdf.Create(FIRSTTITLE, "PAGEA1", "PAGEA2"),
                SyntheticPdf.Create(SECONDTITLE, "PAGEB1"),
            };
            var options    = new PdfDocumentOptions { Copies = 2, Collate = collate };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), options, IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var texts = document.GetPages().Select(page => page.Text).ToArray();
                CollectionAssert.AreEqual(expectedTexts, texts);
            }
        }

        /// <summary>
        /// Every copy has its own internal links, which point to the pages of the same object and of the same copy
        /// </summary>
        /// <remarks>
        /// Collated pages: LINKSA, TARGETA, LINKSB, TARGETB, then the second copy. Not collated: LINKSA, LINKSA, TARGETA,
        /// TARGETA, LINKSB, LINKSB, TARGETB, TARGETB.
        /// </remarks>
        [TestMethod]
        [DataRow(true, new[] { 1, 3, 5, 7 }, new[] { 2, 4, 6, 8 })]
        [DataRow(false, new[] { 1, 2, 5, 6 }, new[] { 3, 4, 7, 8 })]
        public void Compose_TwoCopiesWithInternalLinks_LinksPointToSameCopy(bool collate, int[] linkPages, int[] expectedTargets)
        {
            // Arrange
            var objectPdfs = new[] { CreateObjectWithInternalLink("A"), CreateObjectWithInternalLink("B") };
            var options    = new PdfDocumentOptions { Copies = 2, Collate = collate };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), options, IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var targets = linkPages
                    .Select(pageNumber => document.GetPage(pageNumber).GetAnnotations().Single().Action)
                    .Cast<GoToAction>()
                    .Select(action => action.Destination.PageNumber)
                    .ToArray();
                Assert.AreEqual(8, document.NumberOfPages);
                CollectionAssert.AreEqual(expectedTargets, targets);
            }
        }

        /// <summary>
        /// The annotations of the markers are removed from every copy and are not written in the file; the other links stay
        /// </summary>
        [TestMethod]
        public void Compose_TwoCopiesWithMarkers_RemovesMarkersFromFile()
        {
            // Arrange
            var    markerUri = ElementLocator.GetMarkerUri(0, 0);
            byte[] objectPdf;

            using (var source = SyntheticPdf.CreateDocument(FIRSTTITLE, "PAGEA"))
            {
                SyntheticPdf.AddUriLink(source, 0, markerUri);
                SyntheticPdf.AddUriLink(source, 0, LINKURI);
                objectPdf = SyntheticPdf.Save(source);
            }

            var options = new PdfDocumentOptions { Copies = 2, Compression = false };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(new[] { objectPdf }), options, IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var uris = document.GetPages()
                    .SelectMany(page => page.GetAnnotations())
                    .Select(annotation => ((UriAction)annotation.Action!).Uri)
                    .ToArray();
                CollectionAssert.AreEqual(new[] { LINKURI, LINKURI }, uris);
            }

            Assert.DoesNotContain(ElementLocator.MARKERHOST, Encoding.ASCII.GetString(result));
        }

        #endregion

        #region Links between objects

        /// <summary>
        /// The links to another object point to the marker of their destination, raised by the top margin as the browser does
        /// for the internal links, or to the start of the object without fragment, in the same copy, collated or not; the
        /// external links stay links to their URL
        /// </summary>
        /// <remarks>
        /// Pages of a copy: LINKSA (first object), STARTB and TARGETB (second object, with the marker on TARGETB).
        /// </remarks>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Compose_LinksBetweenObjects_PointToDestinationInSameCopy(bool collate)
        {
            // Arrange
            var options = new PdfDocumentOptions { Copies = 2, Collate = collate };
            var objects = CreateLinkedObjects(new[] { SECONDURL + "#target", SECONDURL, LINKURI },
                new[] { FragmentResolution.Marked }, true);

            // Act
            var result = PdfComposer.Compose(objects, options, IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                for (var copy = 0; copy < options.Copies; copy++)
                {
                    var annotations = document.GetPage(GetCopyPageNumber(options, LINKEDPAGECOUNT, copy, 0)).GetAnnotations().ToArray();
                    var toTarget    = ((GoToAction)annotations[0].Action!).Destination;
                    var toStart     = ((GoToAction)annotations[1].Action!).Destination;
                    Assert.HasCount(3, annotations);
                    Assert.AreEqual(GetCopyPageNumber(options, LINKEDPAGECOUNT, copy, 2), toTarget.PageNumber);
                    Assert.AreEqual(SyntheticPdf.LINKTOP + options.Margins.Top.ToPoints(), toTarget.Coordinates.Top!.Value, 0.01);
                    Assert.AreEqual(GetCopyPageNumber(options, LINKEDPAGECOUNT, copy, 1), toStart.PageNumber);
                    Assert.AreEqual(PAGETOP, toStart.Coordinates.Top!.Value, 0.01);
                    Assert.AreEqual(LINKURI, ((UriAction)annotations[2].Action!).Uri);
                }
            }
        }

        /// <summary>
        /// The ordinate of a destination is raised by the top margin with which its object was printed, grown for its header,
        /// not by the margin of the document options
        /// </summary>
        [TestMethod]
        public void Compose_DestinationInObjectWithGrownMargin_UsesMarginOfObject()
        {
            // Arrange: document margins of 10 mm, second object printed with a top margin of 20 mm
            var options = new PdfDocumentOptions();
            var margins = new Margins { Top = new Length(20, LengthUnit.Millimeter) };
            var objects = CreateLinkedObjects(new[] { SECONDURL + "#target" }, new[] { FragmentResolution.Marked }, true, margins);

            // Act
            var result = PdfComposer.Compose(objects, options, IgnoreMessage);

            // Assert: pages LINKSA, STARTB, TARGETB
            using (var document = TestPdf.Open(result))
            {
                var destination = ((GoToAction)document.GetPage(1).GetAnnotations().Single().Action!).Destination;
                Assert.AreEqual(3, destination.PageNumber);
                Assert.AreEqual(SyntheticPdf.LINKTOP + margins.Top.ToPoints(), destination.Coordinates.Top!.Value, 0.01);
            }
        }

        /// <summary>
        /// The ordinate of a destination raised by the top margin stops at the top of the page
        /// </summary>
        [TestMethod]
        public void Compose_DestinationWithinTopMargin_StopsAtTopOfPage()
        {
            // Arrange: the marker is 122 points below the top of the page, the margin of the object is 50 mm (141.73 points)
            var options = new PdfDocumentOptions();
            var margins = new Margins { Top = new Length(50, LengthUnit.Millimeter) };
            var objects = CreateLinkedObjects(new[] { SECONDURL + "#target" }, new[] { FragmentResolution.Marked }, true, margins);

            // Act
            var result = PdfComposer.Compose(objects, options, IgnoreMessage);

            // Assert: pages LINKSA, STARTB, TARGETB
            using (var document = TestPdf.Open(result))
            {
                var destination = ((GoToAction)document.GetPage(1).GetAnnotations().Single().Action!).Destination;
                Assert.AreEqual(3, destination.PageNumber);
                Assert.AreEqual(PAGETOP, destination.Coordinates.Top!.Value, 0.01);
            }
        }

        /// <summary>
        /// A destination that does not exist, or whose marker was not printed (hidden element), leads to the start of the
        /// object with a diagnostic message; the top of the document leads there without message
        /// </summary>
        [TestMethod]
        public void Compose_MissingOrHiddenDestination_PointsToStartWithDebugMessage()
        {
            // Arrange
            var messages = new List<(MessageLevel Level, string Text)>();
            var objects  = CreateLinkedObjects(new[] { SECONDURL + "#missing", SECONDURL + "#hidden", SECONDURL + "#top" },
                new[] { FragmentResolution.Missing, FragmentResolution.Marked, FragmentResolution.DocumentTop }, false);

            // Act
            var result = PdfComposer.Compose(objects, new PdfDocumentOptions(), (level, message) => messages.Add((level, message)));

            // Assert: pages LINKSA, STARTB, TARGETB
            using (var document = TestPdf.Open(result))
            {
                var destinations = document.GetPage(1).GetAnnotations()
                    .Select(annotation => ((GoToAction)annotation.Action!).Destination)
                    .ToArray();
                Assert.HasCount(3, destinations);
                Assert.IsTrue(destinations.All(destination => destination.PageNumber == 2));
                Assert.IsTrue(destinations.All(destination => Math.Abs(destination.Coordinates.Top!.Value - PAGETOP) < 0.01));
            }

            Assert.HasCount(2, messages);
            Assert.IsTrue(messages.All(message => message.Level == MessageLevel.Debug));
            StringAssert.Contains(messages[0].Text, "missing");
            StringAssert.Contains(messages[1].Text, "hidden");
        }

        /// <summary>
        /// The link options of an object remove its internal links (to its own elements and to the other objects) or its
        /// external links; a page left without links has no annotations
        /// </summary>
        [TestMethod]
        [DataRow(true, true, 2, 1)]
        [DataRow(false, true, 0, 1)]
        [DataRow(true, false, 2, 0)]
        [DataRow(false, false, 0, 0)]
        public void Compose_LinkOptions_KeepOnlyEnabledLinks(bool internalLinks, bool externalLinks, int expectedInternal,
            int expectedExternal)
        {
            // Arrange: the first object links to its own second page, to the second object and to an external URL
            byte[] firstPdf;

            using (var source = SyntheticPdf.CreateDocument(FIRSTTITLE, "LINKSA", "TARGETA"))
            {
                SyntheticPdf.AddNamedLink(source, 0, TARGETNAME);
                SyntheticPdf.AddNamedDestination(source, TARGETNAME, 1, TARGETTOP);
                SyntheticPdf.AddUriLink(source, 0, SECONDURL);
                SyntheticPdf.AddUriLink(source, 0, LINKURI);
                firstPdf = SyntheticPdf.Save(source);
            }

            var links   = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, new[] { FIRSTURL + "#target", SECONDURL, LINKURI }),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });
            var first   = TestPrintedObject.Create(firstPdf, 0, CreatePageOptions(), new Margins(), links[0],
                Array.Empty<FragmentResolution>());
            var second  = TestPrintedObject.Create(SyntheticPdf.Create(SECONDTITLE, "STARTB"), 1, CreatePageOptions(), new Margins(),
                links[1], Array.Empty<FragmentResolution>());
            first.Options.InternalLinks = internalLinks;
            first.Options.ExternalLinks = externalLinks;

            // Act
            var result = PdfComposer.Compose(new[] { first, second }, new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var actions = document.GetPage(1).GetAnnotations().Select(annotation => annotation.Action).ToArray();
                Assert.AreEqual(expectedInternal, actions.OfType<GoToAction>().Count());
                Assert.AreEqual(expectedExternal, actions.OfType<UriAction>().Count());
            }

            using (var document = SyntheticPdf.Open(result))
            {
                Assert.AreEqual(expectedInternal + expectedExternal > 0, document.Pages[0].Elements.ContainsKey("/Annots"));
            }
        }

        #endregion

        #region Metadata

        /// <summary>
        /// Without a title in the options, or with an empty title, the title is the one of the first printed object
        /// </summary>
        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        public void Compose_NoTitle_UsesTitleOfFirstObject(string? title)
        {
            // Arrange
            var objectPdfs = new[] { SyntheticPdf.Create(FIRSTTITLE, "PAGEA"), SyntheticPdf.Create(SECONDTITLE, "PAGEB") };
            var options    = new PdfDocumentOptions { Title = title };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), options, IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                Assert.AreEqual(FIRSTTITLE, document.Information.Title);
            }
        }

        /// <summary>
        /// The title of the options replaces the one of the objects, also with characters outside Latin-1
        /// </summary>
        [TestMethod]
        public void Compose_ExplicitTitle_WritesTitle()
        {
            // Arrange
            var objectPdfs = new[] { SyntheticPdf.Create(FIRSTTITLE, "PAGEA") };
            var options    = new PdfDocumentOptions { Title = NONASCIITITLE };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), options, IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                Assert.AreEqual(NONASCIITITLE, document.Information.Title);
            }
        }

        /// <summary>
        /// Without a title in the options and in the first object the document has no title
        /// </summary>
        [TestMethod]
        public void Compose_FirstObjectWithoutTitle_WritesNoTitle()
        {
            // Arrange
            var objectPdfs = new[] { SyntheticPdf.Create(null, "PAGEA"), SyntheticPdf.Create(SECONDTITLE, "PAGEB") };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                Assert.IsTrue(string.IsNullOrEmpty(document.Information.Title));
            }
        }

        /// <summary>
        /// The document title is the title of the options, or the title of the first object if the options have none
        /// </summary>
        [TestMethod]
        [DataRow(null, "First", "First")]
        [DataRow("", "First", "First")]
        [DataRow("Options", "First", "Options")]
        [DataRow(null, "", "")]
        public void GetDocumentTitle_OptionsAndFirstObject_ReturnsTitleOfDocument(string? title, string firstObjectTitle, string expected)
        {
            // Act
            var result = PdfComposer.GetDocumentTitle(title, firstObjectTitle);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The creator is the name and the version of the library, without build metadata; the producer is PDFsharp
        /// </summary>
        [TestMethod]
        public void Compose_Document_WritesCreatorAndProducer()
        {
            // Arrange
            var objectPdfs = new[] { SyntheticPdf.Create(FIRSTTITLE, "PAGEA") };
            var version    = typeof(PdfConverter).Assembly.GetName().Version!;

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            using (var document = TestPdf.Open(result))
            {
                var expectedPrefix = $"OSKHtmlToPdf {version.Major}.{version.Minor}.{version.Build}";
                StringAssert.StartsWith(document.Information.Creator, expectedPrefix);
                Assert.DoesNotContain("+", document.Information.Creator);
                StringAssert.Contains(document.Information.Producer, "PDFsharp");
            }
        }

        #endregion

        #region Compression

        /// <summary>
        /// With the compression the uncompressed streams of the objects get the Flate filter, and the text stays readable
        /// </summary>
        [TestMethod]
        public void Compose_CompressionEnabled_CompressesStreams()
        {
            // Arrange
            var objectPdfs = new[] { SyntheticPdf.Create(FIRSTTITLE, "PAGEA", "PAGEB") };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            using (var document = SyntheticPdf.Open(result))
            {
                var filters = SyntheticPdf.GetContentStreams(document).Select(stream => stream.Elements.GetName(SyntheticPdf.FILTERKEY));
                CollectionAssert.AreEqual(new[] { SyntheticPdf.FLATEDECODE, SyntheticPdf.FLATEDECODE }, filters.ToArray());
            }

            Assert.AreEqual("PAGEA PAGEB", TestPdf.GetText(result));
        }

        /// <summary>
        /// Without the compression the uncompressed streams stay without filter
        /// </summary>
        [TestMethod]
        public void Compose_CompressionDisabled_LeavesStreamsWithoutFilter()
        {
            // Arrange
            var objectPdfs = new[] { SyntheticPdf.Create(FIRSTTITLE, "PAGEA", "PAGEB") };
            var options    = new PdfDocumentOptions { Compression = false };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), options, IgnoreMessage);

            // Assert
            using (var document = SyntheticPdf.Open(result))
            {
                var hasFilter = SyntheticPdf.GetContentStreams(document).Any(stream => stream.Elements.ContainsKey(SyntheticPdf.FILTERKEY));
                Assert.IsFalse(hasFilter);
            }

            Assert.AreEqual("PAGEA PAGEB", TestPdf.GetText(result));
        }

        #endregion

        #region Grayscale

        /// <summary>
        /// With the grayscale every page of every copy has the graphics state with the Saturation blend mode and its compressed
        /// overlay as last content stream, and the text stays extractable
        /// </summary>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Compose_GrayscaleWithTwoCopies_AddsOverlayToEveryPage(bool collate)
        {
            // Arrange
            var objectPdfs = new[] { SyntheticPdf.Create(FIRSTTITLE, "PAGEA"), SyntheticPdf.Create(SECONDTITLE, "PAGEB") };
            var options    = new PdfDocumentOptions { Grayscale = true, Copies = 2, Collate = collate };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), options, IgnoreMessage);

            // Assert
            using (var document = SyntheticPdf.Open(result))
            {
                Assert.AreEqual(4, document.PageCount);

                foreach (var page in document.Pages)
                {
                    var contents = (PdfArray)page.Elements["/Contents"]!;
                    var overlay  = (PdfDictionary)((PdfReference)contents.Elements[contents.Elements.Count - 1]).Value;
                    CollectionAssert.AreEqual(new[] { GrayscaleOverlay.SATURATIONBLENDMODE }, SyntheticPdf.GetBlendModes(page));
                    Assert.AreEqual(SyntheticPdf.FLATEDECODE, overlay.Elements.GetName(SyntheticPdf.FILTERKEY));
                }
            }

            StringAssert.Contains(TestPdf.GetText(result), "PAGEA");
            StringAssert.Contains(TestPdf.GetText(result), "PAGEB");
        }

        /// <summary>
        /// Without the grayscale the pages have no graphics state with a blend mode
        /// </summary>
        [TestMethod]
        public void Compose_GrayscaleDisabled_AddsNoBlendState()
        {
            // Arrange
            var objectPdfs = new[] { SyntheticPdf.Create(FIRSTTITLE, "PAGEA", "PAGEB") };

            // Act
            var result = PdfComposer.Compose(CreatePrintedObjects(objectPdfs), new PdfDocumentOptions(), IgnoreMessage);

            // Assert
            using (var document = SyntheticPdf.Open(result))
            {
                Assert.IsTrue(document.Pages.Cast<PdfPage>().All(page => SyntheticPdf.GetBlendModes(page).Length == 0));
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Creates the printed objects of PDFs without links, with the default options
        /// </summary>
        /// <param name="objectPdfs">PDFs of the objects</param>
        /// <returns>Printed objects, in the same order</returns>
        private static PrintedObject[] CreatePrintedObjects(IEnumerable<byte[]> objectPdfs)
            => objectPdfs
                .Select((pdf, index) => TestPrintedObject.Create(pdf, index, CreatePageOptions(), new Margins(), new ObjectLinks(),
                    Array.Empty<FragmentResolution>()))
                .ToArray();

        /// <summary>
        /// Creates the options of a page object, whose origin is not used by the composition
        /// </summary>
        /// <returns>Options of the object</returns>
        private static PdfObjectOptions CreatePageOptions()
            => PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>"));

        /// <summary>
        /// Creates two linked objects: the first (FIRSTURL), with the page LINKSA and the links, and the second (SECONDURL),
        /// with the pages STARTB and TARGETB and the destinations of the links
        /// </summary>
        /// <param name="links">URLs of the links of the first object, written as link annotations on its page</param>
        /// <param name="resolutions">Result of the search of each destination of the second object</param>
        /// <param name="withMarker">True to write on TARGETB the marker of the first destination</param>
        /// <param name="targetMargins">Margins with which the second object was printed; null for the default margins</param>
        /// <returns>Printed objects</returns>
        private static PrintedObject[] CreateLinkedObjects(string[] links, FragmentResolution[] resolutions, bool withMarker,
            Margins? targetMargins = null)
        {
            byte[] firstPdf;
            byte[] secondPdf;
            var    objectLinks = ObjectLinks.Resolve(new[]
            {
                new ScannedObject(new[] { FIRSTURL }, links),
                new ScannedObject(new[] { SECONDURL }, Array.Empty<string>()),
            });

            using (var source = SyntheticPdf.CreateDocument(FIRSTTITLE, "LINKSA"))
            {
                foreach (var link in links)
                {
                    SyntheticPdf.AddUriLink(source, 0, link);
                }

                firstPdf = SyntheticPdf.Save(source);
            }

            using (var source = SyntheticPdf.CreateDocument(SECONDTITLE, "STARTB", "TARGETB"))
            {
                if (withMarker)
                {
                    SyntheticPdf.AddUriLink(source, 1, ElementLocator.GetMarkerUri(1, 0));
                }

                secondPdf = SyntheticPdf.Save(source);
            }

            Assert.HasCount(resolutions.Length, objectLinks[1].Destinations);

            return new[]
            {
                TestPrintedObject.Create(firstPdf, 0, CreatePageOptions(), new Margins(), objectLinks[0],
                    Array.Empty<FragmentResolution>()),
                TestPrintedObject.Create(secondPdf, 1, CreatePageOptions(), targetMargins ?? new Margins(), objectLinks[1], resolutions),
            };
        }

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
        /// Ignores a message of the composition
        /// </summary>
        /// <param name="level">Level of the message</param>
        /// <param name="message">Text of the message</param>
        private static void IgnoreMessage(MessageLevel level, string message)
        {
        }

        /// <summary>
        /// Creates a printed object of two pages, LINKS and TARGET followed by the suffix, with a link from the first to the
        /// named destination "/target" on the second
        /// </summary>
        /// <param name="suffix">Suffix of the tokens of the pages</param>
        /// <returns>Content of the PDF</returns>
        private static byte[] CreateObjectWithInternalLink(string suffix)
        {
            byte[] result;

            using (var document = SyntheticPdf.CreateDocument(null, "LINKS" + suffix, "TARGET" + suffix))
            {
                SyntheticPdf.AddNamedLink(document, 0, TARGETNAME);
                SyntheticPdf.AddNamedDestination(document, TARGETNAME, 1, TARGETTOP);
                result = SyntheticPdf.Save(document);
            }

            return result;
        }

        #endregion

        #endregion
    }
}
