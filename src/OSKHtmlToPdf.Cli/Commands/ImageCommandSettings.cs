using System;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// Settings of the image command given by its options: options of the image and of the browser, the format chosen with
    /// --format and the cookie file
    /// </summary>
    internal sealed class ImageCommandSettings : ConversionCommandSettings
    {
        #region Properties

        /// <summary>
        /// Options of the image, with the origin of the input
        /// </summary>
        public ImageOptions      Image        { get; }
        /// <summary>
        /// Loading, appearance and requests of the image, changed by the page options shared with the pdf command
        /// </summary>
        public CommonPageOptions Page         { get; }
        /// <summary>
        /// Format given with --format; null to take it from the extension of the output
        /// </summary>
        public ImageFormat?      Format       { get; set; }
        /// <summary>
        /// Tells whether --quality is given, to warn when the format ignores it
        /// </summary>
        public bool              QualityGiven { get; set; }

        /// <inheritdoc/>
        public override NetworkOptions Network => Image.Network;

        /// <inheritdoc/>
        public override TimeSpan Timeout
        {
            get => Image.Timeout;
            set => Image.Timeout = value;
        }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the settings with the default options of the library for the given input
        /// </summary>
        /// <param name="source">Origin of the input</param>
        public ImageCommandSettings(HtmlSource source)
        {
            Image        = new ImageOptions(source);
            Page         = new CommonPageOptions(Image.Load, Image.Web, Image.Requests);
            Format       = null;
            QualityGiven = false;
        }

        #endregion
    }
}
