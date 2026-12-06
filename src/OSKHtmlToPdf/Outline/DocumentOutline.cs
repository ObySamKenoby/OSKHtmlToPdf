using System.Collections.Generic;

namespace OSKHtmlToPdf.Outline
{
    /// <summary>
    /// Outline of a converted document: for each printed object, in order, an item with its headings nested by level, with
    /// the page numbers of the document
    /// </summary>
    /// <remarks>
    /// <para>
    /// The items of the first level are the printed objects, covers and objects excluded from the outline included (without
    /// headings); they are not bookmarks. The headings <c>h1</c>-<c>h6</c> of an object are nested with a stack of levels: a
    /// heading becomes a child of the last previous heading of a lower level, so the depth follows the nesting and not the
    /// number of the tag. The outline contains all the levels, independently of
    /// <see cref="Options.PdfDocumentOptions.OutlineDepth"/> and <see cref="Options.PdfDocumentOptions.Outline"/>.
    /// </para>
    /// <para>
    /// <see cref="ToXml"/> writes the format of the table of contents: the input of its XSL style sheet.
    /// </para>
    /// </remarks>
    public sealed class DocumentOutline
    {
        #region Properties

        /// <summary>
        /// Items of the printed objects, in the order of the document
        /// </summary>
        public IReadOnlyList<OutlineItem> Items { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the outline of a document
        /// </summary>
        /// <param name="items">Items of the printed objects, in order</param>
        internal DocumentOutline(IReadOnlyList<OutlineItem> items)
        {
            Items = items;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Writes the outline in XML: root <c>outline</c> in the namespace <c>http://wkhtmltopdf.org/outline</c> and nested
        /// <c>item</c> elements with the attributes <c>title</c>, <c>page</c>, <c>link</c> and <c>backLink</c>
        /// </summary>
        /// <remarks>
        /// <c>link</c> is an absolute placeholder URL, to use as it is as <c>href</c> of a link in the table of contents: the
        /// link leads to the item in the PDF. <c>backLink</c> is an HTML identifier, to use as <c>id</c> of the item in the
        /// table of contents: the links from the headings back to the table of contents lead to it.
        /// </remarks>
        /// <returns>XML document with its declaration, encoding UTF-8</returns>
        /// <example>
        /// <code>
        /// &lt;?xml version="1.0" encoding="utf-8"?&gt;
        /// &lt;outline xmlns="http://wkhtmltopdf.org/outline"&gt;
        ///   &lt;item title="Book" page="1" link="https://outline.oskhtmltopdf.invalid/0" backLink="oskhtmltopdf-outline-0"&gt;
        ///     &lt;item title="Chapter 1" page="1" link="https://outline.oskhtmltopdf.invalid/1" backLink="oskhtmltopdf-outline-1" /&gt;
        ///   &lt;/item&gt;
        /// &lt;/outline&gt;
        /// </code>
        /// </example>
        public string ToXml()
            => OutlineXml.Write(this);

        #endregion
    }
}
