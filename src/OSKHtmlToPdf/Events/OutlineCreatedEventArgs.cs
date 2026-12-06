using System;
using OSKHtmlToPdf.Outline;

namespace OSKHtmlToPdf.Events
{
    /// <summary>
    /// Data of the outline of a converted document, final before the printing of headers and footers
    /// </summary>
    public class OutlineCreatedEventArgs : EventArgs
    {
        #region Properties

        /// <summary>
        /// Outline of the document, with all the levels and the page numbers of the document
        /// </summary>
        public DocumentOutline Outline { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the data of the outline of a document
        /// </summary>
        /// <param name="outline">Outline of the document</param>
        public OutlineCreatedEventArgs(DocumentOutline outline)
        {
            Outline = outline;
        }

        #endregion
    }
}
