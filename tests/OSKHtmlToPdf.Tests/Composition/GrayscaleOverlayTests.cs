using System.IO;
using System.Linq;
using System.Text;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Tests.TestSupport;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace OSKHtmlToPdf.Tests.Composition
{
    /// <summary>
    /// Tests of the grayscale rectangle on synthetic PDFs: contents enclosed in a save and a restore of the graphics state,
    /// rectangle as large as the page, graphics state with the Saturation blend mode and its name in the resources
    /// </summary>
    [TestClass]
    public class GrayscaleOverlayTests
    {
        #region Constants

        /// <summary>
        /// Content stream that saves the graphics state before the content of the page
        /// </summary>
        private const string SAVESTATECONTENT = "q\n";

        /// <summary>
        /// Content stream of the rectangle over an A4 page created by PDFsharp, with the default name of the graphics state
        /// </summary>
        private const string A4OVERLAYCONTENT = "\nQ\nq\n/OSKGrayscale gs\n1 g\n0 0 595 842 re\nf\nQ\n";

        private const string CONTENTSKEY  = "/Contents";
        private const string RESOURCESKEY = "/Resources";
        private const string EXTGSTATEKEY = "/ExtGState";

        #endregion

        #region Methods

        #region Contents

        /// <summary>
        /// The content of every page becomes the stream that saves the graphics state, the original stream and the overlay
        /// that restores the state and paints the white rectangle as large as the page
        /// </summary>
        [TestMethod]
        public void Apply_TwoPages_EnclosesContentsAndPaintsOverlay()
        {
            // Arrange
            using (var document = SyntheticPdf.CreateDocument(null, "PAGEA", "PAGEB"))
            {
                var originals = SyntheticPdf.GetContentStreams(document);

                // Act
                var result = GrayscaleOverlay.Apply(document);

                // Assert
                Assert.AreEqual(2, result);

                for (var pageIndex = 0; pageIndex < document.PageCount; pageIndex++)
                {
                    var contents = GetContents(document.Pages[pageIndex]);
                    Assert.HasCount(3, contents);
                    Assert.AreEqual(SAVESTATECONTENT, GetText(contents[0]));
                    Assert.AreSame(originals[pageIndex], contents[1]);
                    Assert.AreEqual(A4OVERLAYCONTENT, GetText(contents[2]));
                }
            }
        }

        /// <summary>
        /// The streams of a content array, also indirect, stay in order between the two new streams, and the original array
        /// is not changed, because the copies of a page share it
        /// </summary>
        [TestMethod]
        public void Apply_IndirectContentArray_KeepsStreamsInOrderAndArrayUnchanged()
        {
            // Arrange: the content of the page is an indirect array of two streams
            using (var document = SyntheticPdf.CreateDocument(null, "PAGEA"))
            {
                var page   = document.Pages[0];
                var first  = SyntheticPdf.GetContentStreams(document)[0];
                var second = new PdfDictionary(document);
                var array  = new PdfArray(document);
                second.CreateStream(Encoding.ASCII.GetBytes("0 0 m 10 10 l S"));
                document.Internals.AddObject(second);
                document.Internals.AddObject(array);
                array.Elements.Add(first.Reference!);
                array.Elements.Add(second.Reference!);
                page.Elements[CONTENTSKEY] = array.Reference;

                // Act
                GrayscaleOverlay.Apply(document);

                // Assert
                var contents = GetContents(page);
                Assert.HasCount(4, contents);
                Assert.AreSame(first, contents[1]);
                Assert.AreSame(second, contents[2]);
                Assert.HasCount(2, array.Elements);
            }
        }

        /// <summary>
        /// The rectangle covers a media box that does not start at the origin
        /// </summary>
        [TestMethod]
        public void Apply_MediaBoxWithOffset_CoversMediaBox()
        {
            // Arrange
            using (var document = SyntheticPdf.CreateDocument(null, "PAGEA"))
            {
                var page = document.Pages[0];
                page.MediaBox = new PdfRectangle(new XPoint(10, 20), new XPoint(310.5, 420.25));

                // Act
                GrayscaleOverlay.Apply(document);

                // Assert
                StringAssert.Contains(GetText(GetContents(page)[2]), "\n10 20 300.5 400.25 re\n");
            }
        }

        /// <summary>
        /// Pages of the same size share the overlay, and all the pages share the stream that saves the state
        /// </summary>
        [TestMethod]
        public void Apply_PagesOfSameSize_ShareStreams()
        {
            // Arrange
            using (var document = SyntheticPdf.CreateDocument(null, "PAGEA", "PAGEB"))
            {
                // Act
                GrayscaleOverlay.Apply(document);

                // Assert
                var first  = GetContents(document.Pages[0]);
                var second = GetContents(document.Pages[1]);
                Assert.AreSame(first[0], second[0]);
                Assert.AreSame(first[2], second[2]);
            }
        }

        #endregion

        #region Graphics state

        /// <summary>
        /// The resources of every page get the graphics state with the Saturation blend mode under the name used by the overlay
        /// </summary>
        [TestMethod]
        public void Apply_Document_AddsSaturationStateToResources()
        {
            // Arrange
            using (var document = SyntheticPdf.CreateDocument(null, "PAGEA", "PAGEB"))
            {
                // Act
                GrayscaleOverlay.Apply(document);

                // Assert
                foreach (var page in document.Pages)
                {
                    var state = GetState(page, GrayscaleOverlay.STATENAME);
                    Assert.IsNotNull(state);
                    Assert.AreEqual(GrayscaleOverlay.SATURATIONBLENDMODE, state.Elements.GetName(GrayscaleOverlay.BLENDMODEKEY));
                }
            }
        }

        /// <summary>
        /// If the page already uses the name for another graphics state, the overlay uses the name followed by the first free
        /// number and the other state stays unchanged
        /// </summary>
        [TestMethod]
        public void Apply_NameAlreadyUsed_UsesNextFreeName()
        {
            // Arrange: the page uses the name and the name followed by 1
            using (var document = SyntheticPdf.CreateDocument(null, "PAGEA"))
            {
                var page   = document.Pages[0];
                var states = new PdfDictionary(document);
                var other  = new PdfDictionary(document);
                document.Internals.AddObject(other);
                states.Elements[GrayscaleOverlay.STATENAME]       = other.Reference;
                states.Elements[GrayscaleOverlay.STATENAME + "1"] = other.Reference;
                page.Resources.Elements[EXTGSTATEKEY]             = states;

                // Act
                GrayscaleOverlay.Apply(document);

                // Assert
                var expectedName = GrayscaleOverlay.STATENAME + "2";
                Assert.AreSame(other, GetState(page, GrayscaleOverlay.STATENAME));
                Assert.AreEqual(GrayscaleOverlay.SATURATIONBLENDMODE, GetState(page, expectedName)!.Elements.GetName(GrayscaleOverlay.BLENDMODEKEY));
                StringAssert.Contains(GetText(GetContents(page)[2]), "\n" + expectedName + " gs\n");
            }
        }

        /// <summary>
        /// Resources shared by two pages, as by the copies of a page, get the graphics state once, under the default name
        /// </summary>
        [TestMethod]
        public void Apply_SharedResources_AddsStateOnce()
        {
            // Arrange: the two pages share an indirect resource dictionary; the document is saved and opened again, because
            // the pages of PDFsharp keep the resources read before the change
            byte[] pdf;

            using (var document = SyntheticPdf.CreateDocument(null, "PAGEA", "PAGEB"))
            {
                var resources = document.Pages[0].Elements.GetDictionary(RESOURCESKEY)!;
                document.Internals.AddObject(resources);
                document.Pages[0].Elements[RESOURCESKEY] = resources.Reference;
                document.Pages[1].Elements[RESOURCESKEY] = resources.Reference;
                pdf = SyntheticPdf.Save(document);
            }

            using (var stream = new MemoryStream(pdf, false))
            using (var document = PdfReader.Open(stream, PdfDocumentOpenMode.Modify))
            {
                // Act
                GrayscaleOverlay.Apply(document);

                // Assert
                var resources = document.Pages[0].Elements.GetDictionary(RESOURCESKEY)!;
                var states    = resources.Elements.GetDictionary(EXTGSTATEKEY)!;
                Assert.AreSame(resources, document.Pages[1].Elements.GetDictionary(RESOURCESKEY));
                CollectionAssert.AreEqual(new[] { GrayscaleOverlay.STATENAME }, states.Elements.Keys.ToArray());
                StringAssert.Contains(GetText(GetContents(document.Pages[1])[2]), "\n" + GrayscaleOverlay.STATENAME + " gs\n");
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Gets the content streams of a page, from the direct array written by the overlay
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>Content stream dictionaries, in order</returns>
        private static PdfDictionary[] GetContents(PdfPage page)
            => ((PdfArray)page.Elements[CONTENTSKEY]!).Elements
                .Cast<PdfReference>()
                .Select(reference => (PdfDictionary)reference.Value)
                .ToArray();

        /// <summary>
        /// Gets the text of an uncompressed content stream
        /// </summary>
        /// <param name="stream">Content stream dictionary</param>
        /// <returns>Operators of the stream</returns>
        private static string GetText(PdfDictionary stream)
            => Encoding.ASCII.GetString(stream.Stream.Value);

        /// <summary>
        /// Gets a graphics state from the resources of a page
        /// </summary>
        /// <param name="page">Page</param>
        /// <param name="name">Name of the graphics state, with the leading slash</param>
        /// <returns>Graphics state dictionary; null if missing</returns>
        private static PdfDictionary? GetState(PdfPage page, string name)
            => page.Resources.Elements.GetDictionary(EXTGSTATEKEY)?.Elements.GetDictionary(name);

        #endregion

        #endregion
    }
}
