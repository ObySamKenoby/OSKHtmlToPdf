using System;
using System.Collections.Generic;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Links of the outline in the composed document: the links of the tables of contents to the headings and the links back
    /// from the headings to the entries of the first table of contents, all to the pages of the same copy
    /// </summary>
    /// <remarks>
    /// <para>
    /// The style sheet of a table of contents writes the link of each entry to the placeholder URL of the outline
    /// (<see cref="OutlineXml.GetLink"/>), which the browser prints as a link to a URI: on the pages of a table of contents
    /// these links become explicit destinations <c>/XYZ</c> to the position of the entry, with the view of the bookmarks
    /// (<see cref="GetEntryDestination"/>); a link to an unknown entry is removed.
    /// </para>
    /// <para>
    /// A heading of an object with links back (<see cref="OutlineBuilder.HasBackLinks"/>) gets a link without border to its
    /// entry in the first table of contents of the document: its position is the marker inserted in the element whose id is
    /// the <c>backLink</c> of the entry (<see cref="PrintedObject.EntryPositions"/>), with the same view. The area of the link
    /// goes from the left edge of the marker of the heading to the right margin of the object, and is as high as the marker:
    /// the lines of the first text node of the heading. Without a table of contents, or if the entry is not printed in it,
    /// the heading has no link back.
    /// </para>
    /// <para>
    /// The links are written before the filters of the objects (<see cref="AnnotationRewriter.FilterLinks"/>): they are
    /// internal links, so <see cref="PdfObjectOptions.InternalLinks"/> false removes them.
    /// </para>
    /// </remarks>
    internal static class OutlineLinks
    {
        #region Methods

        /// <summary>
        /// Rewrites the links of the pages of a table of contents to the placeholder URLs of the outline as explicit
        /// destinations to the entries, in the same copy; a link to an unknown entry is removed
        /// </summary>
        /// <param name="composed">Composed document that owns the pages</param>
        /// <param name="tocPages">Pages of the table of contents in the copy</param>
        /// <param name="entries">All the entries of the outline, by identifier (<see cref="OutlineBuilder.IndexEntries"/>)</param>
        /// <param name="objects">Printed objects, with the margins with which they were printed</param>
        /// <param name="copyPages">Pages of each object in the same copy, in the order of the objects</param>
        /// <returns>Number of links rewritten</returns>
        public static int RewriteTableOfContentsLinks(PdfDocument composed, IReadOnlyList<PdfPage> tocPages,
            IReadOnlyDictionary<int, OutlineEntry> entries, IReadOnlyList<PrintedObject> objects,
            IReadOnlyList<IReadOnlyList<PdfPage>> copyPages)
        {
            return AnnotationRewriter.RewriteUriLinks(composed, tocPages, OutlineXml.IsLink, uri =>
            {
                (PdfPage Page, double Top)? result = null;

                if (OutlineXml.TryGetLinkId(uri, out var id) && entries.TryGetValue(id, out var entry))
                {
                    result = GetEntryDestination(entry, objects, copyPages);
                }

                return result;
            });
        }

        /// <summary>
        /// Adds to the headings of an object the links back to their entries in a table of contents, in the same copy
        /// </summary>
        /// <param name="composed">Composed document that owns the pages</param>
        /// <param name="objectEntry">Entry of the object, with its headings (<see cref="OutlineBuilder.Build"/>)</param>
        /// <param name="printedObject">Printed object of the headings, with its margins</param>
        /// <param name="objectPages">Pages of the object in the copy</param>
        /// <param name="toc">First table of contents of the document, with the positions of its entries</param>
        /// <param name="tocPages">Pages of the table of contents in the copy</param>
        /// <returns>Number of links added</returns>
        public static int AddBackLinks(PdfDocument composed, OutlineEntry objectEntry, PrintedObject printedObject,
            IReadOnlyList<PdfPage> objectPages, PrintedObject toc, IReadOnlyList<PdfPage> tocPages)
        {
            var result      = 0;
            var rightMargin = printedObject.Margins.Right.ToPoints();
            var tocMargin   = toc.Margins.Top.ToPoints();

            foreach (var heading in OutlineBuilder.GetHeadingEntries(objectEntry))
            {
                var marker = heading.Marker;

                if (marker != null && marker.PageIndex < objectPages.Count
                    && toc.EntryPositions.TryGetValue(heading.Id, out var position) && position.PageIndex < tocPages.Count)
                {
                    var page       = objectPages[marker.PageIndex];
                    var right      = Math.Max(GetPageRight(page) - rightMargin, marker.Right);
                    var rectangle  = new PdfRectangle(new XPoint(marker.Left, marker.Bottom), new XPoint(right, marker.Top));
                    var targetPage = tocPages[position.PageIndex];
                    var top        = AnnotationRewriter.GetViewTop(position.Top, tocMargin, AnnotationRewriter.GetPageTop(targetPage));

                    AnnotationRewriter.AddDestinationLink(composed, page, rectangle, targetPage, top);
                    result++;
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the index of the first table of contents of the document, the destination of the links back from the headings
        /// </summary>
        /// <param name="objects">Printed objects, in the order of the document</param>
        /// <returns>Index of the first table of contents; null if the document has none</returns>
        public static int? FindFirstTableOfContents(IReadOnlyList<PrintedObject> objects)
        {
            int? result = null;

            for (var index = 0; index < objects.Count && !result.HasValue; index++)
            {
                if (objects[index].Options.Kind == PdfObjectKind.TableOfContents)
                {
                    result = index;
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the destination of an entry of the outline: the page of its marker, with the top of the marker raised by the
        /// top margin of its object (<see cref="AnnotationRewriter.GetViewTop"/>), or the top of the first page of its object
        /// for an entry without marker. The only rule of the view of bookmarks and links of the tables of contents
        /// </summary>
        /// <param name="entry">Entry of the outline</param>
        /// <param name="objects">Printed objects, with the margins with which they were printed</param>
        /// <param name="copyPages">Pages of each object in a copy of the composed document, in the order of the objects</param>
        /// <returns>Page of the composed document and ordinate shown at the top of the window</returns>
        internal static (PdfPage Page, double Top) GetEntryDestination(OutlineEntry entry, IReadOnlyList<PrintedObject> objects,
            IReadOnlyList<IReadOnlyList<PdfPage>> copyPages)
        {
            var page    = copyPages[entry.ObjectIndex][entry.PageIndex];
            var pageTop = AnnotationRewriter.GetPageTop(page);
            var top     = entry.Marker != null
                ? AnnotationRewriter.GetViewTop(entry.Marker.Top, objects[entry.ObjectIndex].Margins.Top.ToPoints(), pageTop)
                : pageTop;

            return (page, top);
        }

        /// <summary>
        /// Gets the abscissa of the right edge of a page
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>Right edge of the media box, in points from the left</returns>
        private static double GetPageRight(PdfPage page)
            => Math.Max(page.MediaBox.X1, page.MediaBox.X2);

        #endregion
    }
}
