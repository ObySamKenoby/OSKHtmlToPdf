using System;
using System.Collections.Generic;
using System.Globalization;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Shows the pages of a composed document in shades of gray: paints over the content of every page a white rectangle as
    /// large as the page with the <c>Saturation</c> blend mode, whose result has the luminosity of the colors below and no
    /// saturation
    /// </summary>
    /// <remarks>
    /// <para>
    /// Text and graphics stay vectorial and extractable, and the effect covers images and shadings too. The colors stay in the
    /// file: the effect is in the display and in the printing, not in the data (an extracted image keeps its colors). The
    /// luminosity is the one of the PDF specification (0.30 R + 0.59 G + 0.11 B). The blend modes need PDF 1.4 (the composed
    /// document is 1.7); printing to a PostScript printer, a viewer can flatten the transparency into an image of the page.
    /// </para>
    /// <para>
    /// The rectangle is white because the areas that the page does not paint are transparent in the page group written by
    /// the browser: there the blend has no backdrop and the result is the color of the rectangle, so a white rectangle keeps
    /// them white. Elsewhere the color of the rectangle does not matter, because the saturation of every gray is zero.
    /// </para>
    /// <para>
    /// The original content is enclosed in a save and a restore of the graphics state, so the rectangle is painted in the
    /// default coordinates of the page whatever transformation the content leaves.
    /// </para>
    /// </remarks>
    internal static class GrayscaleOverlay
    {
        #region Constants

        /// <summary>
        /// Key of the graphics states in the resources of a page
        /// </summary>
        private const string EXTGSTATEKEY = "/ExtGState";

        /// <summary>
        /// Key and value of the type of a graphics state dictionary
        /// </summary>
        private const string TYPEKEY       = "/Type";
        private const string EXTGSTATETYPE = "/ExtGState";

        /// <summary>
        /// Key of the blend mode of a graphics state
        /// </summary>
        internal const string BLENDMODEKEY = "/BM";

        /// <summary>
        /// Blend mode of the rectangle: luminosity of the backdrop with the saturation of the rectangle (zero, for a gray)
        /// </summary>
        internal const string SATURATIONBLENDMODE = "/Saturation";

        /// <summary>
        /// Name of the graphics state of the rectangle in the resources of the pages; a number follows it if the page already
        /// uses the name for another graphics state
        /// </summary>
        internal const string STATENAME = "/OSKGrayscale";

        /// <summary>
        /// Content stream placed before the content of the page: saves the graphics state
        /// </summary>
        private const string SAVESTATECONTENT = "q\n";

        /// <summary>
        /// Content stream placed after the content of the page: restores the graphics state saved before the content, then
        /// fills with white (gray level 1) the rectangle of the page with the graphics state of the blend mode. Placeholders:
        /// name of the graphics state, left, bottom, width and height of the page
        /// </summary>
        private const string OVERLAYCONTENTFORMAT = "\nQ\nq\n{0} gs\n1 g\n{1} {2} {3} {4} re\nf\nQ\n";

        /// <summary>
        /// Format of the coordinates in the content streams
        /// </summary>
        private const string COORDINATEFORMAT = "0.####";

        #endregion

        #region Methods

        /// <summary>
        /// Paints the grayscale rectangle over every page of the document
        /// </summary>
        /// <remarks>
        /// To call after the import of all the pages and before the compression, which compresses the new content streams. The
        /// graphics state, the stream that saves the state and the overlays of the pages with the same size are shared.
        /// </remarks>
        /// <param name="document">Composed document</param>
        /// <returns>Number of pages changed</returns>
        public static int Apply(PdfDocument document)
        {
            var result   = 0;
            var state    = CreateBlendState(document);
            var prefix   = PageContents.CreateStream(document, SAVESTATECONTENT);
            var overlays = new Dictionary<string, PdfReference>();

            foreach (var page in document.Pages)
            {
                var stateName = AddBlendState(page, state);
                var content   = FormatOverlay(stateName, page.MediaBox);

                if (!overlays.TryGetValue(content, out var overlay))
                {
                    overlay = PageContents.CreateStream(document, content);
                    overlays.Add(content, overlay);
                }

                PageContents.Enclose(page, prefix, overlay);
                result++;
            }

            return result;
        }

        /// <summary>
        /// Creates the graphics state of the rectangle, with the <c>Saturation</c> blend mode, as an indirect object
        /// </summary>
        /// <param name="document">Composed document</param>
        /// <returns>Graphics state dictionary</returns>
        private static PdfDictionary CreateBlendState(PdfDocument document)
        {
            var result = new PdfDictionary(document);

            result.Elements[TYPEKEY]      = new PdfName(EXTGSTATETYPE);
            result.Elements[BLENDMODEKEY] = new PdfName(SATURATIONBLENDMODE);
            document.Internals.AddObject(result);

            return result;
        }

        /// <summary>
        /// Adds the graphics state of the rectangle to the resources of a page, under <see cref="STATENAME"/> or, if the page
        /// uses that name for another graphics state, under the name followed by the first free number
        /// </summary>
        /// <remarks>
        /// The resources can be shared by more pages, e.g. by the copies of a page: the name and the state are the same for all
        /// of them, so adding the state again changes nothing.
        /// </remarks>
        /// <param name="page">Page of the composed document</param>
        /// <param name="state">Graphics state of the rectangle</param>
        /// <returns>Name of the graphics state in the resources of the page, with the leading slash</returns>
        private static string AddBlendState(PdfPage page, PdfDictionary state)
        {
            var resources = page.Resources;
            var states    = resources.Elements.GetDictionary(EXTGSTATEKEY);
            var result    = STATENAME;
            var suffix    = 0;

            if (states == null)
            {
                states = new PdfDictionary(page.Owner);
                resources.Elements[EXTGSTATEKEY] = states;
            }

            while (states.Elements.ContainsKey(result) && states.Elements.GetReference(result) != state.Reference)
            {
                suffix++;
                result = STATENAME + suffix.ToString(CultureInfo.InvariantCulture);
            }

            states.Elements[result] = state.Reference;

            return result;
        }

        /// <summary>
        /// Formats the content stream that paints the rectangle over a page
        /// </summary>
        /// <param name="stateName">Name of the graphics state of the rectangle in the resources of the page</param>
        /// <param name="mediaBox">Media box of the page</param>
        /// <returns>Operators of the stream</returns>
        private static string FormatOverlay(string stateName, PdfRectangle mediaBox)
        {
            var left   = Math.Min(mediaBox.X1, mediaBox.X2);
            var bottom = Math.Min(mediaBox.Y1, mediaBox.Y2);
            var width  = Math.Abs(mediaBox.X2 - mediaBox.X1);
            var height = Math.Abs(mediaBox.Y2 - mediaBox.Y1);

            return string.Format(CultureInfo.InvariantCulture, OVERLAYCONTENTFORMAT, stateName,
                left.ToString(COORDINATEFORMAT, CultureInfo.InvariantCulture),
                bottom.ToString(COORDINATEFORMAT, CultureInfo.InvariantCulture),
                width.ToString(COORDINATEFORMAT, CultureInfo.InvariantCulture),
                height.ToString(COORDINATEFORMAT, CultureInfo.InvariantCulture));
        }

        #endregion
    }
}
