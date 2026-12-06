using System;
using System.Collections.Generic;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Printed object as seen by the numbering of the pages and by the outline: its options, its number of pages, its title,
    /// its headings and the positions of their markers
    /// </summary>
    internal sealed class NumberedObject
    {
        #region Properties

        /// <summary>
        /// Options of the object: kind, origin, replacements and inclusion in the outline
        /// </summary>
        public PdfObjectOptions                          Options   { get; }
        /// <summary>
        /// Number of pages printed for the object, in one copy of the document
        /// </summary>
        public int                                       PageCount { get; }
        /// <summary>
        /// Title written by the browser in the PDF of the object (the title of the page); empty if the page has none
        /// </summary>
        public string                                    Title     { get; }
        /// <summary>
        /// Headings of the object for the outline, in the order of the document; empty if they were not read
        /// </summary>
        public IReadOnlyList<OutlineHeading>             Headings  { get; }
        /// <summary>
        /// Position of each marker of the object with an annotation in its printed PDF, by index of the marker
        /// </summary>
        public IReadOnlyDictionary<int, MarkerPosition> Markers   { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a numbered object without headings
        /// </summary>
        /// <param name="options">Options of the object</param>
        /// <param name="pageCount">Number of pages printed for the object</param>
        /// <param name="title">Title of the object; empty if the page has none</param>
        public NumberedObject(PdfObjectOptions options, int pageCount, string title)
            : this(options, pageCount, title, Array.Empty<OutlineHeading>(), new Dictionary<int, MarkerPosition>())
        {
        }

        /// <summary>
        /// Creates a numbered object with its headings
        /// </summary>
        /// <param name="options">Options of the object</param>
        /// <param name="pageCount">Number of pages printed for the object</param>
        /// <param name="title">Title of the object; empty if the page has none</param>
        /// <param name="headings">Headings of the object, in the order of the document</param>
        /// <param name="markers">Position of each marker with an annotation, by index of the marker</param>
        public NumberedObject(PdfObjectOptions options, int pageCount, string title, IReadOnlyList<OutlineHeading> headings,
            IReadOnlyDictionary<int, MarkerPosition> markers)
        {
            Options   = options;
            PageCount = pageCount;
            Title     = title;
            Headings  = headings;
            Markers   = markers;
        }

        #endregion
    }
}
