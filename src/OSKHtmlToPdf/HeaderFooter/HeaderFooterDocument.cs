using OSKHtmlToPdf.Options;
using PuppeteerSharp;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Loaded and measured document of a header or footer, whose tab stays open until its strips are printed
    /// </summary>
    /// <remarks>
    /// The document depends only on its key: the spacing and the line, which place its strips on the pages of an object, come
    /// from the options of the header or footer of each object. A text model is a variant of the tab of the text models of the
    /// conversion (<see cref="TemplateTab"/>), shared with the other text models: its tab is acquired, with the variant shown,
    /// before each use, and is closed after the printing of all the variants.
    /// </remarks>
    internal sealed class HeaderFooterDocument
    {
        #region Properties

        /// <summary>
        /// Key of the document: position, source and options with which it was loaded
        /// </summary>
        public HeaderFooterKey Key { get; }

        /// <summary>
        /// Header or footer
        /// </summary>
        public HeaderFooterPosition Position
            => Key.Position;

        /// <summary>
        /// Rendering options with which the document was loaded and is printed: zoom and background
        /// </summary>
        public WebOptions Web
            => Key.Web;

        /// <summary>
        /// Tab of the loaded document; for a text model, the tab of the text models, which shows this variant only while
        /// acquired (<see cref="Templates"/>)
        /// </summary>
        public IPage Page { get; }

        /// <summary>
        /// Tab of the text models that hosts the document, for a text model; null for an HTML document, which has a tab of its own
        /// </summary>
        public TemplateTab? Templates { get; }

        /// <summary>
        /// Height of the content of the body as it was loaded, in CSS pixels, without the zoom: height of each copy of the
        /// content in the strips; 0 without content
        /// </summary>
        public double ContentHeight { get; }

        /// <summary>
        /// Height of the content on the page in points, with the zoom and without the line
        /// </summary>
        public double ContentPoints
            => HeaderFooterRenderer.GetStripHeight(ContentHeight, Web.Zoom, false);

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a loaded and measured document
        /// </summary>
        /// <param name="key">Key of the document</param>
        /// <param name="page">Tab of the loaded document</param>
        /// <param name="templates">Tab of the text models that hosts the document, for a text model; null for an HTML
        /// document</param>
        /// <param name="contentHeight">Height of the content of the body in CSS pixels, without the zoom</param>
        public HeaderFooterDocument(HeaderFooterKey key, IPage page, TemplateTab? templates, double contentHeight)
        {
            Key           = key;
            Page          = page;
            Templates     = templates;
            ContentHeight = contentHeight;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Gets the height of the strip of the document on the pages of an object, with the line of its header or footer
        /// </summary>
        /// <param name="options">Header or footer of the object</param>
        /// <returns>Height in points</returns>
        public double GetHeight(HeaderFooterOptions options)
            => HeaderFooterRenderer.GetStripHeight(ContentHeight, Web.Zoom, options.Line);

        /// <summary>
        /// Gets the space taken by the strip of the document on the pages of an object, from the edge of the margin to the
        /// content: height of the strip with the line and spacing of its header or footer
        /// </summary>
        /// <param name="options">Header or footer of the object</param>
        /// <returns>Space in points</returns>
        public double GetExtent(HeaderFooterOptions options)
            => GetHeight(options) + options.Spacing.ToPoints();

        #endregion
    }
}
