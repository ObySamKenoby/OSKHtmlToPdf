using System.Collections.Generic;
using System.Linq;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Rendering;
using OSKHtmlToPdf.Tests.TestSupport;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace OSKHtmlToPdf.Tests.Composition
{
    /// <summary>
    /// Tests of the rewriting of the named destinations on synthetic PDFs: the pages are imported into a new document as the
    /// composition does, then the links are rewritten
    /// </summary>
    [TestClass]
    public class AnnotationRewriterTests
    {
        #region Constants

        private const string HEADINGNAME = "/heading";
        private const string MISSINGNAME = "/missing";
        private const string LINKURI     = "https://example.com/";

        /// <summary>
        /// Keys of the annotations of a page and of the page that owns an annotation
        /// </summary>
        private const string ANNOTSKEY    = "/Annots";
        private const string OWNERPAGEKEY = "/P";

        /// <summary>
        /// Ordinate of the destinations, in points from the bottom of the page
        /// </summary>
        private const double DESTINATIONTOP = 691.92;

        /// <summary>
        /// Zoom of an object printed at its size
        /// </summary>
        private const double NOZOOM = 1;

        #endregion

        #region Methods

        /// <summary>
        /// A link to a named destination becomes an explicit destination to the imported page, with the same view
        /// </summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void RewriteNamedDestinations_NamedLink_PointsToImportedPageWithSameView(bool destinationAsDictionary)
        {
            // Arrange
            using (var source = SyntheticPdf.CreateDocument(null, "LINKS", "HEADING"))
            {
                SyntheticPdf.AddNamedLink(source, 0, HEADINGNAME);
                SyntheticPdf.AddNamedDestination(source, HEADINGNAME, 1, DESTINATIONTOP, destinationAsDictionary);

                using (var composed = new PdfDocument())
                using (var imported = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    var pages = ImportPages(composed, imported);

                    // Act
                    var result = AnnotationRewriter.RewriteNamedDestinations(composed, imported, pages, NOZOOM);

                    // Assert
                    var destination = pages[0].Annotations[0].Elements.GetArray(SyntheticPdf.DESTKEY);
                    Assert.AreEqual(1, result);
                    Assert.IsNotNull(destination);
                    Assert.AreSame(pages[1].Reference, destination.Elements[0]);
                    Assert.AreEqual(SyntheticPdf.XYZVIEW, destination.Elements.GetName(1));
                    Assert.AreEqual(0, destination.Elements.GetReal(2));
                    Assert.AreEqual(DESTINATIONTOP, destination.Elements.GetReal(3), 0.001);
                    Assert.AreEqual(0, destination.Elements.GetReal(4));
                }
            }
        }

        /// <summary>
        /// With a zoom the distance of the destination from the top of the page, written by the browser without zoom, is
        /// multiplied by the zoom; the other items of the view stay
        /// </summary>
        [TestMethod]
        [DataRow(1.5, 616.92)]
        [DataRow(0.7, 736.92)]
        public void RewriteNamedDestinations_Zoom_ScalesDistanceFromTopOfPage(double zoom, double expectedTop)
        {
            // Arrange: the page of PDFsharp is 841.92 points high (A4), the destination 150 points below its top
            using (var source = SyntheticPdf.CreateDocument(null, "LINKS", "HEADING"))
            {
                SyntheticPdf.AddNamedLink(source, 0, HEADINGNAME);
                SyntheticPdf.AddNamedDestination(source, HEADINGNAME, 1, DESTINATIONTOP);

                using (var composed = new PdfDocument())
                using (var imported = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    var pages   = ImportPages(composed, imported);
                    var pageTop = AnnotationRewriter.GetPageTop(pages[1]);

                    // Act
                    AnnotationRewriter.RewriteNamedDestinations(composed, imported, pages, zoom);

                    // Assert
                    var destination = pages[0].Annotations[0].Elements.GetArray(SyntheticPdf.DESTKEY)!;
                    Assert.AreEqual(SyntheticPdf.XYZVIEW, destination.Elements.GetName(1));
                    Assert.AreEqual(pageTop - (pageTop - DESTINATIONTOP) * zoom, destination.Elements.GetReal(3), 0.001);
                    Assert.AreEqual(expectedTop, destination.Elements.GetReal(3), 0.1);
                    Assert.AreEqual(0, destination.Elements.GetInteger(4));
                }
            }
        }

        /// <summary>
        /// Another kind of view, or a view without numeric ordinate, stays unchanged with any zoom
        /// </summary>
        [TestMethod]
        public void ScaleView_ViewNotXyz_ReturnsSameItems()
        {
            // Arrange
            var view = new PdfItem[] { new PdfName("/Fit") };

            // Act
            var result = AnnotationRewriter.ScaleView(view, 1.5, 841.92);

            // Assert
            Assert.AreSame(view, result);
        }

        /// <summary>
        /// A link to a name that the object does not define has no destination and is removed
        /// </summary>
        [TestMethod]
        public void RewriteNamedDestinations_UndefinedName_RemovesLink()
        {
            // Arrange
            using (var source = SyntheticPdf.CreateDocument(null, "LINKS", "HEADING"))
            {
                SyntheticPdf.AddNamedLink(source, 0, MISSINGNAME);
                SyntheticPdf.AddNamedLink(source, 0, HEADINGNAME);
                SyntheticPdf.AddNamedDestination(source, HEADINGNAME, 1, DESTINATIONTOP);

                using (var composed = new PdfDocument())
                using (var imported = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    var pages = ImportPages(composed, imported);

                    // Act
                    var result = AnnotationRewriter.RewriteNamedDestinations(composed, imported, pages, NOZOOM);

                    // Assert: only the link to the defined name remains
                    Assert.AreEqual(1, result);
                    Assert.AreEqual(1, pages[0].Annotations.Count);
                    Assert.IsNotNull(pages[0].Annotations[0].Elements.GetArray(SyntheticPdf.DESTKEY));
                }
            }
        }

        /// <summary>
        /// A link to a page that was not imported has no destination in the composed document and is removed
        /// </summary>
        [TestMethod]
        public void RewriteNamedDestinations_PageNotImported_RemovesLink()
        {
            // Arrange
            using (var source = SyntheticPdf.CreateDocument(null, "LINKS", "HEADING"))
            {
                SyntheticPdf.AddNamedLink(source, 0, HEADINGNAME);
                SyntheticPdf.AddNamedDestination(source, HEADINGNAME, 1, DESTINATIONTOP);

                using (var composed = new PdfDocument())
                using (var imported = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    var pages = new List<PdfPage> { composed.AddPage(imported.Pages[0]) };

                    // Act
                    var result = AnnotationRewriter.RewriteNamedDestinations(composed, imported, pages, NOZOOM);

                    // Assert
                    Assert.AreEqual(0, result);
                    Assert.AreEqual(0, pages[0].Annotations.Count);
                }
            }
        }

        /// <summary>
        /// The links without a named destination, such as the links to a URL, stay unchanged
        /// </summary>
        [TestMethod]
        public void RewriteNamedDestinations_UriLink_StaysUnchanged()
        {
            // Arrange
            using (var source = SyntheticPdf.CreateDocument(null, "LINKS"))
            {
                SyntheticPdf.AddUriLink(source, 0, LINKURI);

                using (var composed = new PdfDocument())
                using (var imported = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    var pages = ImportPages(composed, imported);

                    // Act
                    var result = AnnotationRewriter.RewriteNamedDestinations(composed, imported, pages, NOZOOM);

                    // Assert
                    var annotation = pages[0].Annotations[0];
                    Assert.AreEqual(0, result);
                    Assert.AreEqual(LINKURI, annotation.Elements.GetDictionary("/A")!.Elements.GetString("/URI"));
                    Assert.IsFalse(annotation.Elements.ContainsKey(SyntheticPdf.DESTKEY));
                }
            }
        }

        /// <summary>
        /// The pages without annotations do not receive an empty array of annotations
        /// </summary>
        [TestMethod]
        public void RewriteNamedDestinations_PagesWithoutAnnotations_AddsNoAnnotations()
        {
            // Arrange
            using (var composed = new PdfDocument())
            using (var imported = SyntheticPdf.Open(SyntheticPdf.Create(null, "FIRST", "SECOND")))
            {
                var pages = ImportPages(composed, imported);

                // Act
                AnnotationRewriter.RewriteNamedDestinations(composed, imported, pages, NOZOOM);

                // Assert
                Assert.IsFalse(pages.Any(page => page.Elements.ContainsKey("/Annots")));
            }
        }

        /// <summary>
        /// A page imported twice shares its annotations with the first import: the second import gets clones, with its own
        /// page in /P, and the original gets back the first page, which PDFsharp replaced with the last page imported
        /// </summary>
        [TestMethod]
        public void DetachSharedAnnotations_PageImportedTwice_ClonesAnnotationsOfSecondImport()
        {
            // Arrange
            using (var source = SyntheticPdf.CreateDocument(null, "LINKS"))
            {
                SyntheticPdf.AddNamedLink(source, 0, HEADINGNAME);
                SyntheticPdf.AddUriLink(source, 0, LINKURI);
                SetOwnerPages(source);

                using (var composed = new PdfDocument())
                using (var imported = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    var annotationPages = new Dictionary<PdfReference, PdfPage>();

                    // Act
                    var firstPage    = composed.AddPage(imported.Pages[0]);
                    var firstResult  = AnnotationRewriter.DetachSharedAnnotations(composed, firstPage, annotationPages);
                    var secondPage   = composed.AddPage(imported.Pages[0]);
                    var secondResult = AnnotationRewriter.DetachSharedAnnotations(composed, secondPage, annotationPages);

                    // Assert
                    var firstAnnotations  = GetAnnotationReferences(firstPage);
                    var secondAnnotations = GetAnnotationReferences(secondPage);
                    Assert.AreEqual(0, firstResult);
                    Assert.AreEqual(2, secondResult);
                    Assert.HasCount(2, secondAnnotations);
                    Assert.IsFalse(firstAnnotations.Intersect(secondAnnotations).Any());
                    Assert.IsTrue(firstAnnotations.All(reference => GetOwnerPage(reference) == firstPage.Reference));
                    Assert.IsTrue(secondAnnotations.All(reference => GetOwnerPage(reference) == secondPage.Reference));
                    Assert.AreEqual(HEADINGNAME, GetAnnotation(secondAnnotations[0]).Elements.GetName(SyntheticPdf.DESTKEY));
                    Assert.AreEqual(LINKURI, GetAnnotation(secondAnnotations[1]).Elements.GetDictionary("/A")!.Elements.GetString("/URI"));
                }
            }
        }

        /// <summary>
        /// An indirect array of annotations, which the imports of the same page would share, becomes a direct array of each
        /// page
        /// </summary>
        [TestMethod]
        public void DetachSharedAnnotations_IndirectAnnotationArray_GivesEveryPageItsOwnArray()
        {
            // Arrange
            using (var source = SyntheticPdf.CreateDocument(null, "LINKS"))
            {
                SyntheticPdf.AddNamedLink(source, 0, HEADINGNAME);

                var page  = source.Pages[0];
                var array = new PdfArray(source, page.Elements.GetArray(ANNOTSKEY)!.Elements.ToArray());
                source.Internals.AddObject(array);
                page.Elements[ANNOTSKEY] = array.Reference;

                using (var composed = new PdfDocument())
                using (var imported = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    var annotationPages = new Dictionary<PdfReference, PdfPage>();
                    var pages           = new[] { composed.AddPage(imported.Pages[0]), composed.AddPage(imported.Pages[0]) };

                    // Act
                    foreach (var importedPage in pages)
                    {
                        AnnotationRewriter.DetachSharedAnnotations(composed, importedPage, annotationPages);
                    }

                    // Assert
                    Assert.IsTrue(pages.All(importedPage => importedPage.Elements[ANNOTSKEY] is PdfArray));
                    Assert.AreNotSame(pages[0].Elements[ANNOTSKEY], pages[1].Elements[ANNOTSKEY]);
                    Assert.AreNotSame(GetAnnotationReferences(pages[0])[0], GetAnnotationReferences(pages[1])[0]);
                }
            }
        }

        /// <summary>
        /// The pages without annotations stay without annotations
        /// </summary>
        [TestMethod]
        public void DetachSharedAnnotations_PageWithoutAnnotations_AddsNoAnnotations()
        {
            // Arrange
            using (var composed = new PdfDocument())
            using (var imported = SyntheticPdf.Open(SyntheticPdf.Create(null, "PAGE")))
            {
                var annotationPages = new Dictionary<PdfReference, PdfPage>();
                var pages           = new[] { composed.AddPage(imported.Pages[0]), composed.AddPage(imported.Pages[0]) };

                // Act
                var result = pages.Sum(page => AnnotationRewriter.DetachSharedAnnotations(composed, page, annotationPages));

                // Assert
                Assert.AreEqual(0, result);
                Assert.IsFalse(pages.Any(page => page.Elements.ContainsKey(ANNOTSKEY)));
            }
        }

        /// <summary>
        /// The annotations of the markers are removed, the other links stay in their order
        /// </summary>
        [TestMethod]
        public void RemoveMarkers_PageWithMarkersAndLinks_RemovesOnlyMarkers()
        {
            // Arrange
            using (var source = SyntheticPdf.CreateDocument(null, "LINKS"))
            {
                SyntheticPdf.AddUriLink(source, 0, ElementLocator.GetMarkerUri(0, 0));
                SyntheticPdf.AddUriLink(source, 0, LINKURI);
                SyntheticPdf.AddUriLink(source, 0, ElementLocator.GetMarkerUri(1, 4));
                SyntheticPdf.AddNamedLink(source, 0, HEADINGNAME);

                using (var composed = new PdfDocument())
                using (var imported = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    var page = ImportPages(composed, imported)[0];

                    // Act
                    var result = AnnotationRewriter.RemoveMarkers(page);

                    // Assert
                    var annotations = GetAnnotationReferences(page).Select(GetAnnotation).ToArray();
                    Assert.AreEqual(2, result);
                    Assert.HasCount(2, annotations);
                    Assert.AreEqual(LINKURI, annotations[0].Elements.GetDictionary("/A")!.Elements.GetString("/URI"));
                    Assert.AreEqual(HEADINGNAME, annotations[1].Elements.GetName(SyntheticPdf.DESTKEY));
                }
            }
        }

        /// <summary>
        /// A page with only markers loses its array of annotations; a page without annotations stays without
        /// </summary>
        [TestMethod]
        public void RemoveMarkers_OnlyMarkersOrNoAnnotations_LeavesNoAnnotationArray()
        {
            // Arrange
            using (var source = SyntheticPdf.CreateDocument(null, "MARKERS", "EMPTY"))
            {
                SyntheticPdf.AddUriLink(source, 0, ElementLocator.GetMarkerUri(0, 0));

                using (var composed = new PdfDocument())
                using (var imported = SyntheticPdf.Open(SyntheticPdf.Save(source)))
                {
                    var pages = ImportPages(composed, imported);

                    // Act
                    var result = pages.Sum(AnnotationRewriter.RemoveMarkers);

                    // Assert
                    Assert.AreEqual(1, result);
                    Assert.IsFalse(pages.Any(page => page.Elements.ContainsKey(ANNOTSKEY)));
                }
            }
        }

        #region Helper methods

        /// <summary>
        /// Writes in every annotation of the document the page that owns it (/P), as PDFsharp writes it on import
        /// </summary>
        /// <param name="document">Document</param>
        private static void SetOwnerPages(PdfDocument document)
        {
            foreach (var page in document.Pages.Cast<PdfPage>())
            {
                foreach (var reference in GetAnnotationReferences(page))
                {
                    GetAnnotation(reference).Elements[OWNERPAGEKEY] = page.Reference;
                }
            }
        }

        /// <summary>
        /// Gets the references of the annotations of a page
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>References of the annotations, in order</returns>
        private static PdfReference[] GetAnnotationReferences(PdfPage page)
            => page.Elements.GetArray(ANNOTSKEY)!.Elements.Cast<PdfReference>().ToArray();

        /// <summary>
        /// Gets the annotation dictionary of a reference
        /// </summary>
        /// <param name="reference">Reference of the annotation</param>
        /// <returns>Annotation dictionary</returns>
        private static PdfDictionary GetAnnotation(PdfReference reference)
            => (PdfDictionary)reference.Value;

        /// <summary>
        /// Gets the page that owns an annotation (/P)
        /// </summary>
        /// <param name="reference">Reference of the annotation</param>
        /// <returns>Reference of the page</returns>
        private static PdfItem GetOwnerPage(PdfReference reference)
            => GetAnnotation(reference).Elements[OWNERPAGEKEY]!;

        /// <summary>
        /// Imports all the pages of a document into the composed document
        /// </summary>
        /// <param name="composed">Composed document</param>
        /// <param name="imported">Document opened in import mode</param>
        /// <returns>Imported pages, in order</returns>
        private static List<PdfPage> ImportPages(PdfDocument composed, PdfDocument imported)
            => imported.Pages.Cast<PdfPage>().Select(composed.AddPage).ToList();

        #endregion

        #endregion
    }
}
