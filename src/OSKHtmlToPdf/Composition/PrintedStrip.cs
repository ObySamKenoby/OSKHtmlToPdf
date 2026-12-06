using System;
using System.Collections.Generic;
using OSKHtmlToPdf.HeaderFooter;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Strips of the header or of the footer of an object, ready for the composition: the PDFs printed by the browser, with one
    /// page for each page of the object, and the data to place them on the pages
    /// </summary>
    /// <remarks>
    /// The strips are printed in blocks of at most <see cref="HeaderFooterRenderer.MAXIMUMSTRIPSPERPRINT"/> strips, one PDF
    /// for each block. The objects that share the document of their header or footer share also the PDF of a block, with the
    /// strips of all of them in the order of the objects; an object with more pages than a block has its strips in several
    /// PDFs, one part for each (<see cref="Parts"/>). Each object has its own spacing and line.
    /// </remarks>
    internal sealed class PrintedStrip
    {
        #region Properties

        /// <summary>
        /// Header or footer
        /// </summary>
        public HeaderFooterPosition       Position { get; }
        /// <summary>
        /// Parts of the strips, in the order of the pages of the object, the first from its first page; empty if the strip
        /// has no content and only the line is drawn
        /// </summary>
        public IReadOnlyList<StripPart>   Parts    { get; }
        /// <summary>
        /// Height of the content of the strips in points, without the line; the part of a page of a PDF below this height is
        /// not drawn
        /// </summary>
        public double                     Height   { get; }
        /// <summary>
        /// Distance between the strip, line included, and the content of the page, in points
        /// </summary>
        public double                     Spacing  { get; }
        /// <summary>
        /// True to draw the line between strip and content
        /// </summary>
        public bool                       Line     { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the printed strips of a header or footer in a single PDF that starts with the strip of the first page of
        /// the object
        /// </summary>
        /// <param name="position">Header or footer</param>
        /// <param name="pdf">PDF of the strips; null if the strip has no content</param>
        /// <param name="height">Height of the content of the strips in points, without the line</param>
        /// <param name="spacing">Distance between strip and content in points</param>
        /// <param name="line">True to draw the line</param>
        public PrintedStrip(HeaderFooterPosition position, byte[]? pdf, double height, double spacing, bool line)
            : this(position, pdf, 0, height, spacing, line)
        {
        }

        /// <summary>
        /// Creates the printed strips of a header or footer in a single PDF
        /// </summary>
        /// <param name="position">Header or footer</param>
        /// <param name="pdf">PDF of the strips, possibly shared with other objects; null if the strip has no content</param>
        /// <param name="firstPage">Index in the PDF of the strip of the first page of the object, from 0</param>
        /// <param name="height">Height of the content of the strips in points, without the line</param>
        /// <param name="spacing">Distance between strip and content in points</param>
        /// <param name="line">True to draw the line</param>
        public PrintedStrip(HeaderFooterPosition position, byte[]? pdf, int firstPage, double height, double spacing, bool line)
            : this(position, pdf != null ? new[] { new StripPart(pdf, firstPage, 0) } : Array.Empty<StripPart>(), height,
                spacing, line)
        {
        }

        /// <summary>
        /// Creates the printed strips of a header or footer in one or more PDFs
        /// </summary>
        /// <param name="position">Header or footer</param>
        /// <param name="parts">Parts of the strips in the order of the pages of the object, the first from its first page;
        /// empty if the strip has no content</param>
        /// <param name="height">Height of the content of the strips in points, without the line</param>
        /// <param name="spacing">Distance between strip and content in points</param>
        /// <param name="line">True to draw the line</param>
        public PrintedStrip(HeaderFooterPosition position, IReadOnlyList<StripPart> parts, double height, double spacing,
            bool line)
        {
            Position = position;
            Parts    = parts;
            Height   = height;
            Spacing  = spacing;
            Line     = line;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Finds the part with the strip of a page of the object: the last part that starts at the page or before it
        /// </summary>
        /// <param name="pageIndex">Index of the page in the object, from 0</param>
        /// <returns>Index of the part in <see cref="Parts"/>; -1 without parts</returns>
        public int FindPart(int pageIndex)
        {
            var result = -1;

            for (var index = 0; index < Parts.Count && Parts[index].ObjectPage <= pageIndex; index++)
            {
                result = index;
            }

            return result;
        }

        #endregion
    }
}
