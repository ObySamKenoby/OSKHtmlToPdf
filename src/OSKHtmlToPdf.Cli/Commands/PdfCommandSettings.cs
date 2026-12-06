using System;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// Settings of the pdf command given by the global options: options of the document and of the browser, and the files
    /// read and written by the command besides the inputs and the PDF
    /// </summary>
    internal sealed class PdfCommandSettings : ConversionCommandSettings
    {
        #region Properties

        /// <summary>
        /// Options of the document, to which the objects of the command line are added
        /// </summary>
        public PdfDocumentOptions Document                 { get; }
        /// <summary>
        /// Full path of the file that receives the XML of the outline after a successful conversion (--dump-outline); null to
        /// write no outline
        /// </summary>
        public string?            DumpOutline              { get; set; }
        /// <summary>
        /// Writes the default XSL style sheet of the table of contents on the standard output instead of converting
        /// (--dump-default-toc-xsl)
        /// </summary>
        public bool               DumpDefaultTocStyleSheet { get; set; }

        /// <inheritdoc/>
        public override NetworkOptions Network => Document.Network;

        /// <inheritdoc/>
        public override TimeSpan Timeout
        {
            get => Document.Timeout;
            set => Document.Timeout = value;
        }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the settings with the default options of the library, without outline and cookie files and with the
        /// conversion
        /// </summary>
        public PdfCommandSettings()
        {
            Document                 = new PdfDocumentOptions();
            DumpOutline              = null;
            DumpDefaultTocStyleSheet = false;
        }

        #endregion
    }
}
