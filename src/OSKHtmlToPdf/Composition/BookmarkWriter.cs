using System.Collections.Generic;
using OSKHtmlToPdf.Outline;
using PdfSharp.Pdf;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Writes the bookmarks of the composed document from the outline of the printed objects
    /// </summary>
    /// <remarks>
    /// The bookmarks are the entries under the entries of the objects (<see cref="OutlineBuilder.GetBookmarks"/>), nested as in
    /// the outline up to the depth of the options, and closed. Each bookmark leads to its heading in the <b>first copy</b> of the
    /// document, with an <c>/XYZ</c> view on the top of the marker raised by the top margin of the object
    /// (<see cref="AnnotationRewriter.GetViewTop"/>), the same view of the links between objects and of the links of the tables
    /// of contents (<see cref="OutlineLinks.GetEntryDestination"/>); left and zoom stay unchanged. An entry without marker (the
    /// entry of a table of contents) leads to the top of the first page of its object.
    /// </remarks>
    internal static class BookmarkWriter
    {
        #region Constants

        /// <summary>
        /// Value of left and zoom of the view that leaves them unchanged
        /// </summary>
        private const double UNCHANGEDVIEW = 0;

        #endregion

        #region Methods

        /// <summary>
        /// Writes the bookmarks
        /// </summary>
        /// <param name="composed">Composed document, with the pages imported</param>
        /// <param name="objectEntries">Entries of the printed objects (<see cref="OutlineBuilder.Build"/>)</param>
        /// <param name="depth">Number of levels of the bookmarks; 0 for none</param>
        /// <param name="objects">Printed objects, in the order of the entries, with the margins with which they were printed</param>
        /// <param name="firstCopyPages">Pages of each object in the first copy of the composed document, in order</param>
        /// <returns>Number of bookmarks written</returns>
        public static int Write(PdfDocument composed, IReadOnlyList<OutlineEntry> objectEntries, int depth,
            IReadOnlyList<PrintedObject> objects, IReadOnlyList<IReadOnlyList<PdfPage>> firstCopyPages)
        {
            var bookmarks = OutlineBuilder.GetBookmarks(objectEntries, depth);

            // Last bookmark written at each level: the parent of the bookmarks of the level below
            var parents = new List<PdfOutline>();

            foreach (var (entry, level) in bookmarks)
            {
                var (page, top) = OutlineLinks.GetEntryDestination(entry, objects, firstCopyPages);
                var collection  = level == 1 ? composed.Outlines : parents[level - 2].Outlines;
                var bookmark    = collection.Add(entry.Title, page, false);

                bookmark.PageDestinationType = PdfPageDestinationType.Xyz;
                bookmark.Left                = UNCHANGEDVIEW;
                bookmark.Top                 = top;
                bookmark.Zoom                = UNCHANGEDVIEW;

                // The bookmarks are in depth-first order: the bookmark of this level replaces the previous one as parent
                if (parents.Count >= level)
                {
                    parents.RemoveRange(level - 1, parents.Count - level + 1);
                }

                parents.Add(bookmark);
            }

            return bookmarks.Count;
        }

        #endregion
    }
}
