using System.Text;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// Settings of a page object needed to create its origins, before the other page options: the origin of the object
    /// cannot change after the object is created, and the origins of its header and footer documents depend on the encoding
    /// </summary>
    internal sealed class SourceSettings
    {
        #region Properties

        /// <summary>
        /// Encoding of the local file or of the standard input (--encoding), also used for the header and footer documents
        /// that are local files; null to detect it
        /// </summary>
        public Encoding? Encoding   { get; set; }
        /// <summary>
        /// Path or URL of the HTML document of the header (--header-html), as written; null for none
        /// </summary>
        public string?   HeaderHtml { get; set; }
        /// <summary>
        /// Path or URL of the HTML document of the footer (--footer-html), as written; null for none
        /// </summary>
        public string?   FooterHtml { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the settings with no encoding and no header or footer document
        /// </summary>
        public SourceSettings()
        {
            Encoding   = null;
            HeaderHtml = null;
            FooterHtml = null;
        }

        #endregion
    }
}
