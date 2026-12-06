using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Object loaded in the browser and waiting to be printed: its options, its page, the documents of its header and footer
    /// and the margins with which it is printed
    /// </summary>
    /// <remarks>
    /// A table of contents has its place among the loaded objects from the start, without page: its HTML is generated and
    /// loaded after the printing of the pages, in the phase <see cref="Events.ConversionPhase.PrintingTableOfContents"/>.
    /// </remarks>
    internal sealed class LoadedObject
    {
        #region Properties

        /// <summary>
        /// Options of the object
        /// </summary>
        public PdfObjectOptions      Options { get; }
        /// <summary>
        /// Tab of the loaded page; null for a table of contents
        /// </summary>
        public IPage?                Page    { get; }
        /// <summary>
        /// Loaded document of the header; null if the object has no header, or its document was not loaded
        /// </summary>
        public HeaderFooterDocument? Header  { get; set; }
        /// <summary>
        /// Loaded document of the footer; null if the object has no footer, or its document was not loaded
        /// </summary>
        public HeaderFooterDocument? Footer  { get; set; }
        /// <summary>
        /// Margins with which the object is printed: the margins of the document, grown for the header and the footer
        /// (<see cref="EffectiveMargins"/>)
        /// </summary>
        public Margins               Margins { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a loaded object without header and footer
        /// </summary>
        /// <param name="options">Options of the object</param>
        /// <param name="page">Tab of the loaded page; null for a table of contents</param>
        /// <param name="margins">Margins of the document</param>
        public LoadedObject(PdfObjectOptions options, IPage? page, Margins margins)
        {
            Options = options;
            Page    = page;
            Header  = null;
            Footer  = null;
            Margins = margins;
        }

        #endregion
    }
}
