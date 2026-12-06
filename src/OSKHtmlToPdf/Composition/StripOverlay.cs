using System;
using System.Collections.Generic;
using System.IO;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using OptionsDocument = OSKHtmlToPdf.Options.PdfDocumentOptions;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Draws the strips of the headers and footers over the pages of the composed document: the strip of each page of an
    /// object, a page of one of its strip PDFs (<see cref="PrintedStrip.Parts"/>), is drawn as a form on that page, in every
    /// copy, at the distance of its spacing from the content,
    /// the line between strip and content is drawn as a black rectangle 1 CSS pixel thick, and the links of the strip that
    /// open a URI are recreated on the page
    /// </summary>
    /// <remarks>
    /// <para>
    /// The positions are measured from the top of the page with the page size and the margins with which the object was
    /// printed: the header ends its spacing above the top margin, the footer starts its spacing below the bottom margin, and
    /// both are as wide as the page between the left and right margins. The browser rounds the size of the printed pages up
    /// to 1/300 of an inch and lays out from the top: the part of a page of a strip beyond its size is clipped.
    /// </para>
    /// <para>
    /// The forms keep text and graphics vectorial and extractable. Every strip PDF is opened once for the whole composition,
    /// also when several objects or several parts of an object share it, and its pages and resources are imported once, also with several copies. To call
    /// after the import of the pages and before grayscale and compression, so the strips turn gray with the rest and the
    /// streams that PDFsharp writes or decompresses are compressed.
    /// </para>
    /// <para>
    /// Drawing over a page, PDFsharp encloses its content between a save and a restore of the graphics state by changing its
    /// first and last content streams, which the copies of the page share (V10 of the plan of phase 4). The content of every
    /// page is therefore enclosed first in a new array, between two streams of its own that save and restore the graphics
    /// state: PDFsharp changes only those, and the original streams keep their operators; PDFsharp still decompresses them.
    /// </para>
    /// <para>
    /// PDFsharp writes the content of the form of every page of a strip compressed with its own Flate encoder, which omits the
    /// Adler-32 checksum (see <see cref="ZlibCompressor"/>), also when the compression of the document is disabled. The forms
    /// added to a page are therefore uncompressed after the drawing: the composition compresses them in the complete zlib
    /// format with the other streams, or leaves them uncompressed without compression (intervento 010).
    /// </para>
    /// <para>
    /// A form does not copy the annotations of its page: the links of a strip that open a URI are added to every page of every
    /// copy as new link annotations, with the area moved to the strip and clipped to it. To call before the rewriting of the
    /// links, so that the links of the strips to the objects of the document become destinations in the same copy and follow
    /// the link options of their object, like the links of the page. The internal links of the document of the strip are not
    /// recreated: they have no destination in the composed document.
    /// </para>
    /// </remarks>
    internal static class StripOverlay
    {
        #region Constants

        /// <summary>
        /// Content stream placed before the content of a page: saves the graphics state
        /// </summary>
        private const string SAVESTATECONTENT = "q\n";

        /// <summary>
        /// Content stream placed after the content of a page: restores the graphics state
        /// </summary>
        private const string RESTORESTATECONTENT = "\nQ\n";

        /// <summary>
        /// Key of the external objects (images and forms) in the resources of a page
        /// </summary>
        private const string XOBJECTKEY = "/XObject";

        /// <summary>
        /// Key of the filter of a PDF stream
        /// </summary>
        private const string FILTERKEY = "/Filter";

        /// <summary>
        /// Key of the parameters of the filter of a PDF stream
        /// </summary>
        private const string DECODEPARMSKEY = "/DecodeParms";

        #endregion

        #region Methods

        /// <summary>
        /// Draws the strips of every object over its pages, in every copy
        /// </summary>
        /// <param name="objects">Printed objects, with their margins and strips</param>
        /// <param name="importedPages">Pages of the composed document for each copy and each object, in the order of the
        /// pages of the object</param>
        /// <param name="document">Options of the document: page size</param>
        /// <returns>Number of strips drawn, lines included</returns>
        /// <exception cref="InvalidOperationException">A strip PDF has fewer pages than a part of its object needs</exception>
        /// <exception cref="Exception">A strip PDF cannot be read (exceptions of PDFsharp)</exception>
        public static int Apply(IReadOnlyList<PrintedObject> objects, IReadOnlyList<IReadOnlyList<IReadOnlyList<PdfPage>>> importedPages,
            OptionsDocument document)
        {
            var result     = 0;
            var pageWidth  = document.GetPageWidth().ToPoints();
            var pageHeight = document.GetPageHeight().ToPoints();

            // Forms by strip PDF: the arrays are compared by reference, so a PDF shared by several objects is opened once
            var forms = new Dictionary<byte[], XPdfForm>();

            try
            {
                for (var objectIndex = 0; objectIndex < objects.Count; objectIndex++)
                {
                    var printed = objects[objectIndex];

                    if (printed.Header != null || printed.Footer != null)
                    {
                        var pages = new List<IReadOnlyList<PdfPage>>();

                        foreach (var copy in importedPages)
                        {
                            pages.Add(copy[objectIndex]);
                        }

                        var headerForms = GetForms(forms, printed.Header, pages[0].Count);
                        var footerForms = GetForms(forms, printed.Footer, pages[0].Count);

                        result += DrawObjectStrips(printed, headerForms, footerForms, pages, pageWidth, pageHeight);
                    }
                }
            }
            finally
            {
                foreach (var form in forms.Values)
                {
                    form.Dispose();
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the area of the content of a strip on its page
        /// </summary>
        /// <param name="strip">Strip</param>
        /// <param name="margins">Margins with which the object was printed</param>
        /// <param name="pageWidth">Width of the page in points</param>
        /// <param name="pageHeight">Height of the page in points</param>
        /// <returns>Area in points from the top left corner of the page</returns>
        internal static XRect GetStripArea(PrintedStrip strip, Margins margins, double pageWidth, double pageHeight)
        {
            var lineThickness = strip.Line ? HeaderFooterRenderer.LINETHICKNESS : 0;
            var top           = strip.Position == HeaderFooterPosition.Header
                ? margins.Top.ToPoints() - strip.Spacing - lineThickness - strip.Height
                : pageHeight - margins.Bottom.ToPoints() + strip.Spacing + lineThickness;

            return new XRect(margins.Left.ToPoints(), top, GetStripWidth(margins, pageWidth), strip.Height);
        }

        /// <summary>
        /// Gets the area of the line of a strip on its page, between the strip and the content
        /// </summary>
        /// <param name="strip">Strip</param>
        /// <param name="margins">Margins with which the object was printed</param>
        /// <param name="pageWidth">Width of the page in points</param>
        /// <param name="pageHeight">Height of the page in points</param>
        /// <returns>Area in points from the top left corner of the page</returns>
        internal static XRect GetLineArea(PrintedStrip strip, Margins margins, double pageWidth, double pageHeight)
        {
            var top = strip.Position == HeaderFooterPosition.Header
                ? margins.Top.ToPoints() - strip.Spacing - HeaderFooterRenderer.LINETHICKNESS
                : pageHeight - margins.Bottom.ToPoints() + strip.Spacing;

            return new XRect(margins.Left.ToPoints(), top, GetStripWidth(margins, pageWidth), HeaderFooterRenderer.LINETHICKNESS);
        }

        /// <summary>
        /// Draws the header and the footer of an object over its pages
        /// </summary>
        /// <param name="printed">Printed object with its strips</param>
        /// <param name="headerForms">Forms of the parts of the header (<see cref="GetForms"/>)</param>
        /// <param name="footerForms">Forms of the parts of the footer (<see cref="GetForms"/>)</param>
        /// <param name="copies">Pages of the object in each copy</param>
        /// <param name="pageWidth">Width of the page in points</param>
        /// <param name="pageHeight">Height of the page in points</param>
        /// <returns>Number of strips drawn</returns>
        private static int DrawObjectStrips(PrintedObject printed, IReadOnlyList<XPdfForm> headerForms,
            IReadOnlyList<XPdfForm> footerForms, IReadOnlyList<IReadOnlyList<PdfPage>> copies, double pageWidth, double pageHeight)
        {
            var result = 0;

            foreach (var pages in copies)
            {
                for (var pageIndex = 0; pageIndex < pages.Count; pageIndex++)
                {
                    var page          = pages[pageIndex];
                    var previousForms = GetExternalObjectIds(page);

                    // Streams of the page only, which PDFsharp can change in place of the shared ones (see remarks)
                    PageContents.Enclose(page, PageContents.CreateStream(page.Owner, SAVESTATECONTENT),
                        PageContents.CreateStream(page.Owner, RESTORESTATECONTENT));

                    // A single graphics for header and footer: one content stream added to the page
                    using (var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append))
                    {
                        result += DrawStrip(graphics, printed.Header, headerForms, pageIndex, printed.Margins, pageWidth, pageHeight);
                        result += DrawStrip(graphics, printed.Footer, footerForms, pageIndex, printed.Margins, pageWidth, pageHeight);
                    }

                    UncompressNewForms(page, previousForms);

                    AddStripLinks(page, printed.Header, headerForms, pageIndex, printed.Margins, pageWidth, pageHeight);
                    AddStripLinks(page, printed.Footer, footerForms, pageIndex, printed.Margins, pageWidth, pageHeight);
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the forms of the parts of a strip, in order, opening each PDF at its first use, and checks that every part has
        /// a strip for every page of the object that it covers
        /// </summary>
        /// <param name="forms">Forms already opened, by PDF; receives the new forms, which the caller disposes</param>
        /// <param name="strip">Strip; null for none</param>
        /// <param name="pageCount">Number of pages of the object</param>
        /// <returns>Form of each part of the strip, in the order of <see cref="PrintedStrip.Parts"/>; empty without strip or
        /// without content</returns>
        /// <exception cref="InvalidOperationException">A PDF has fewer pages than its part needs</exception>
        private static IReadOnlyList<XPdfForm> GetForms(Dictionary<byte[], XPdfForm> forms, PrintedStrip? strip, int pageCount)
        {
            var result = new List<XPdfForm>();

            if (strip != null)
            {
                for (var partIndex = 0; partIndex < strip.Parts.Count; partIndex++)
                {
                    var part    = strip.Parts[partIndex];
                    var endPage = partIndex + 1 < strip.Parts.Count ? strip.Parts[partIndex + 1].ObjectPage : pageCount;

                    result.Add(GetForm(forms, part, endPage - part.ObjectPage));
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the form of the PDF of a part of a strip, opening the PDF at its first use, and checks that it has a strip for
        /// every page covered by the part
        /// </summary>
        /// <param name="forms">Forms already opened, by PDF; receives the new form, which the caller disposes</param>
        /// <param name="part">Part of the strip</param>
        /// <param name="pageCount">Number of pages of the object covered by the part</param>
        /// <returns>Form of the PDF of the part</returns>
        /// <exception cref="InvalidOperationException">The PDF has fewer pages than the part needs from its first
        /// page</exception>
        private static XPdfForm GetForm(Dictionary<byte[], XPdfForm> forms, StripPart part, int pageCount)
        {
            if (!forms.TryGetValue(part.Pdf, out var result))
            {
                using (var stream = new MemoryStream(part.Pdf, false))
                {
                    // PDFsharp reads the whole stream while opening: it can be closed right after
                    result = XPdfForm.FromStream(stream);
                }

                forms.Add(part.Pdf, result);
            }

            if (result.PageCount < part.FirstPage + pageCount)
            {
                throw new InvalidOperationException(
                    $"The strips have {result.PageCount} pages for {pageCount} pages of an object from page {part.FirstPage}.");
            }

            return result;
        }

        /// <summary>
        /// Selects in the form of its part the strip of a page of an object
        /// </summary>
        /// <param name="strip">Strip; null for none</param>
        /// <param name="forms">Forms of the parts of the strip (<see cref="GetForms"/>)</param>
        /// <param name="pageIndex">Index of the page in its object, from 0</param>
        /// <returns>Form of the part, positioned on the page of the strip; null without strip or without content</returns>
        private static XPdfForm? SelectPage(PrintedStrip? strip, IReadOnlyList<XPdfForm> forms, int pageIndex)
        {
            XPdfForm? result = null;

            if (strip != null)
            {
                var partIndex = strip.FindPart(pageIndex);

                if (partIndex >= 0)
                {
                    result           = forms[partIndex];
                    result.PageIndex = strip.Parts[partIndex].GetPdfPage(pageIndex);
                }
            }

            return result;
        }

        /// <summary>
        /// Draws a strip and its line over a page
        /// </summary>
        /// <param name="graphics">Graphics of the page</param>
        /// <param name="strip">Strip; null for none</param>
        /// <param name="forms">Forms of the parts of the strip (<see cref="GetForms"/>)</param>
        /// <param name="pageIndex">Index of the page in its object, from 0</param>
        /// <param name="margins">Margins with which the object was printed</param>
        /// <param name="pageWidth">Width of the page in points</param>
        /// <param name="pageHeight">Height of the page in points</param>
        /// <returns>1 if the strip was drawn, 0 without strip</returns>
        private static int DrawStrip(XGraphics graphics, PrintedStrip? strip, IReadOnlyList<XPdfForm> forms, int pageIndex,
            Margins margins, double pageWidth, double pageHeight)
        {
            var result = 0;

            if (strip != null)
            {
                var form = SelectPage(strip, forms, pageIndex);

                if (form != null)
                {
                    var area  = GetStripArea(strip, margins, pageWidth, pageHeight);
                    var state = graphics.Save();

                    graphics.IntersectClip(area);
                    graphics.DrawImage(form, area.X, area.Y, form.PointWidth, form.PointHeight);
                    graphics.Restore(state);
                }

                if (strip.Line)
                {
                    graphics.DrawRectangle(XBrushes.Black, GetLineArea(strip, margins, pageWidth, pageHeight));
                }

                result = 1;
            }

            return result;
        }

        /// <summary>
        /// Gets the identifiers of the external objects (images and forms) in the resources of a page
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>Identifiers of the objects referenced by the resources</returns>
        private static HashSet<PdfObjectID> GetExternalObjectIds(PdfPage page)
        {
            var result = new HashSet<PdfObjectID>();

            foreach (var externalObject in GetExternalObjects(page))
            {
                result.Add(externalObject.Reference!.ObjectID);
            }

            return result;
        }

        /// <summary>
        /// Gets the external objects (images and forms) in the resources of a page that are indirect objects; the entries of the
        /// resources can be references or the objects themselves
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>Dictionaries of the external objects</returns>
        private static List<PdfDictionary> GetExternalObjects(PdfPage page)
        {
            var result   = new List<PdfDictionary>();
            var xObjects = page.Resources.Elements.GetDictionary(XOBJECTKEY);

            if (xObjects != null)
            {
                foreach (var item in xObjects.Elements.Values)
                {
                    var dictionary = item is PdfReference reference ? reference.Value as PdfDictionary : item as PdfDictionary;

                    if (dictionary?.Reference != null)
                    {
                        result.Add(dictionary);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Uncompresses the forms that the drawing of the strips added to the resources of a page, compressed by PDFsharp
        /// without the Adler-32 checksum (see remarks); a form shared by several pages is uncompressed once, at its first page
        /// </summary>
        /// <param name="page">Page on which the strips were drawn</param>
        /// <param name="previousIds">Identifiers of the external objects of the page before the drawing
        /// (<see cref="GetExternalObjectIds"/>)</param>
        /// <returns>Number of forms uncompressed</returns>
        private static int UncompressNewForms(PdfPage page, HashSet<PdfObjectID> previousIds)
        {
            var result = 0;

            foreach (var form in GetExternalObjects(page))
            {
                if (!previousIds.Contains(form.Reference!.ObjectID) && form.Stream != null && form.Elements.ContainsKey(FILTERKEY))
                {
                    // The stream of the form belongs to the content of the strip page, from which PDFsharp takes it: a change of
                    // its value (also PdfStream.TryUncompress and the compression) would update filter and length of that
                    // content and leave the old ones in the form. The form receives a stream of its own, uncompressed
                    var data = form.Stream.UnfilteredValue;

                    form.Elements.Remove(FILTERKEY);
                    form.Elements.Remove(DECODEPARMSKEY);

                    // CreateStream requires a dictionary without stream; the property is annotated as not nullable, but null is
                    // its documented value for a dictionary without stream
                    form.Stream = null!;
                    form.CreateStream(data);
                    result++;
                }
            }

            return result;
        }

        /// <summary>
        /// Recreates on a page the links of the page of a strip that open a URI, which the form does not copy: same URI, with
        /// the area moved to the position of the strip and clipped to its area; the internal links of the document of the
        /// strip have no destination in the composed document and are not recreated
        /// </summary>
        /// <param name="page">Page of the composed document</param>
        /// <param name="strip">Strip; null for none</param>
        /// <param name="forms">Forms of the parts of the strip (<see cref="GetForms"/>)</param>
        /// <param name="pageIndex">Index of the page in its object, from 0</param>
        /// <param name="margins">Margins with which the object was printed</param>
        /// <param name="pageWidth">Width of the page in points</param>
        /// <param name="pageHeight">Height of the page in points</param>
        /// <returns>Number of links added</returns>
        private static int AddStripLinks(PdfPage page, PrintedStrip? strip, IReadOnlyList<XPdfForm> forms, int pageIndex,
            Margins margins, double pageWidth, double pageHeight)
        {
            var result = 0;
            var form   = SelectPage(strip, forms, pageIndex);

            if (strip != null && form != null)
            {
                var stripPage = form.Page!;
                var stripArea = GetStripArea(strip, margins, pageWidth, pageHeight);
                var pageTop   = AnnotationRewriter.GetPageTop(page);

                foreach (var (rectangle, uri) in AnnotationRewriter.ReadUriLinks(stripPage))
                {
                    var linkArea = GetLinkArea(rectangle, stripPage.MediaBox, stripArea);

                    if (linkArea.HasValue)
                    {
                        AnnotationRewriter.AddUriLink(page.Owner, page, ToPdfRectangle(linkArea.Value, pageTop), uri);
                        result++;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the area of a link of a strip on the page where the strip is drawn: the page of the strip is drawn with its
        /// top left corner at the top left corner of the area of the strip, at its size, and clipped to that area
        /// </summary>
        /// <param name="link">Area of the link on the page of the strip, in points from its bottom left corner</param>
        /// <param name="stripBox">Media box of the page of the strip</param>
        /// <param name="stripArea">Area of the strip on the page (<see cref="GetStripArea"/>), in points from the top left
        /// corner of the page</param>
        /// <returns>Area of the link in points from the top left corner of the page; null if the link is outside the area of
        /// the strip</returns>
        internal static XRect? GetLinkArea(PdfRectangle link, PdfRectangle stripBox, XRect stripArea)
        {
            XRect? result  = null;
            var    boxLeft = Math.Min(stripBox.X1, stripBox.X2);
            var    boxTop  = Math.Max(stripBox.Y1, stripBox.Y2);

            // Abscissas move by the left of the area, ordinates are measured downwards from the top of the area; then clipped
            var    left    = Math.Max(stripArea.Left, stripArea.Left + Math.Min(link.X1, link.X2) - boxLeft);
            var    right   = Math.Min(stripArea.Right, stripArea.Left + Math.Max(link.X1, link.X2) - boxLeft);
            var    top     = Math.Max(stripArea.Top, stripArea.Top + boxTop - Math.Max(link.Y1, link.Y2));
            var    bottom  = Math.Min(stripArea.Bottom, stripArea.Top + boxTop - Math.Min(link.Y1, link.Y2));

            if (right > left && bottom > top)
            {
                result = new XRect(left, top, right - left, bottom - top);
            }

            return result;
        }

        /// <summary>
        /// Converts an area from the top left corner of a page to a PDF rectangle from its bottom left corner
        /// </summary>
        /// <param name="area">Area in points from the top left corner of the page</param>
        /// <param name="pageTop">Ordinate of the top edge of the page</param>
        /// <returns>Rectangle in points from the bottom left corner of the page</returns>
        private static PdfRectangle ToPdfRectangle(XRect area, double pageTop)
            => new PdfRectangle(new XPoint(area.Left, pageTop - area.Bottom), new XPoint(area.Right, pageTop - area.Top));

        /// <summary>
        /// Gets the width of the strips: the width of the page between the left and right margins
        /// </summary>
        /// <param name="margins">Margins with which the object was printed</param>
        /// <param name="pageWidth">Width of the page in points</param>
        /// <returns>Width in points</returns>
        private static double GetStripWidth(Margins margins, double pageWidth)
            => pageWidth - margins.Left.ToPoints() - margins.Right.ToPoints();

        #endregion
    }
}
