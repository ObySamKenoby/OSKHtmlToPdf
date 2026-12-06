using System.Collections.Generic;

namespace OSKHtmlToPdf.Outline
{
    /// <summary>
    /// Item of the outline of a converted document: the item of a printed object or one of its headings, with the number of
    /// its page and the nested items
    /// </summary>
    public sealed class OutlineItem
    {
        #region Properties

        /// <summary>
        /// Title of the item: the title of the page for the item of an object, the title of the table of contents for the
        /// item of a table of contents, the rendered text of the heading for a heading
        /// </summary>
        public string                     Title      { get; }
        /// <summary>
        /// Number of the page of the item, with the numbering of the variable <c>[page]</c> of headers and footers: position
        /// of the page in the document, from 1, plus <see cref="Options.PdfDocumentOptions.PageOffset"/>; the item of an
        /// object is on its first page
        /// </summary>
        public long                       PageNumber { get; }
        /// <summary>
        /// Items nested in this one, in the order of the document
        /// </summary>
        public IReadOnlyList<OutlineItem> Children   { get; }
        /// <summary>
        /// Identifier of the item in the outline, from 0 in depth-first order: the number of its <c>link</c> and
        /// <c>backLink</c> in the XML
        /// </summary>
        internal int                      Id         { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates an item of the outline
        /// </summary>
        /// <param name="id">Identifier of the item in the outline</param>
        /// <param name="title">Title of the item</param>
        /// <param name="pageNumber">Number of the page of the item</param>
        /// <param name="children">Items nested in this one, in order</param>
        internal OutlineItem(int id, string title, long pageNumber, IReadOnlyList<OutlineItem> children)
        {
            Id         = id;
            Title      = title;
            PageNumber = pageNumber;
            Children   = children;
        }

        #endregion
    }
}
