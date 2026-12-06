using System.Collections.Generic;
using OSKHtmlToPdf.Rendering;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Values read once from the PDF printed by the browser for an object (<see cref="PdfComposer.ReadPrinted"/>): number of
    /// pages, title and positions of the markers, needed by the numbering and by the outline before the composition
    /// </summary>
    internal sealed class PrintedSummary
    {
        #region Properties

        /// <summary>
        /// Number of pages of the PDF
        /// </summary>
        public int                                      PageCount { get; }
        /// <summary>
        /// Title written by the browser (the title of the page); empty if the page has none
        /// </summary>
        public string                                   Title     { get; }
        /// <summary>
        /// Position of each marker of the object with an annotation, by index of the marker
        /// </summary>
        public IReadOnlyDictionary<int, MarkerPosition> Markers   { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the summary of a printed PDF
        /// </summary>
        /// <param name="pageCount">Number of pages</param>
        /// <param name="title">Title of the PDF; empty if the page has none</param>
        /// <param name="markers">Position of each marker with an annotation, by index of the marker</param>
        public PrintedSummary(int pageCount, string title, IReadOnlyDictionary<int, MarkerPosition> markers)
        {
            PageCount = pageCount;
            Title     = title;
            Markers   = markers;
        }

        #endregion
    }
}
