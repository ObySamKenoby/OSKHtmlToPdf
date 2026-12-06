using System;
using System.Globalization;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Options of the rendering of the page of an object or of an image: JavaScript, background, media type, zoom and user style
    /// sheet
    /// </summary>
    public class WebOptions
    {
        #region Constants

        /// <summary>
        /// Minimum zoom factor accepted by Chromium when printing
        /// </summary>
        public const double MINIMUMZOOM = 0.1;

        /// <summary>
        /// Maximum zoom factor accepted by Chromium when printing
        /// </summary>
        public const double MAXIMUMZOOM = 2;

        /// <summary>
        /// Default zoom factor: the page is printed at its size
        /// </summary>
        private const double DEFAULTZOOM = 1;

        #endregion

        #region Properties

        /// <summary>
        /// Runs the scripts of the page; default true
        /// </summary>
        public bool      EnableJavaScript { get; set; }
        /// <summary>
        /// Prints the background colors and images; default true. Not used by <see cref="ImageOptions"/>: the image always has
        /// the backgrounds of the page
        /// </summary>
        public bool      Background       { get; set; }
        /// <summary>
        /// Emulated CSS media type; default <see cref="MediaType.Screen"/>, as in wkhtmltopdf
        /// </summary>
        public MediaType MediaType        { get; set; }
        /// <summary>
        /// Zoom factor of the printed page, between <see cref="MINIMUMZOOM"/> and <see cref="MAXIMUMZOOM"/>; default 1. In
        /// <see cref="ImageOptions"/> it is the device scale factor: a CSS pixel becomes <c>Zoom</c> pixels of the image
        /// </summary>
        public double    Zoom             { get; set; }
        /// <summary>
        /// Path or URL of a style sheet added after the style sheets of the page; null for none
        /// </summary>
        /// <remarks>
        /// Unlike wkhtmltopdf, where it was a user style sheet, it is added as the last author style sheet: its rules prevail
        /// over the rules of the page with the same specificity.
        /// </remarks>
        public string?   UserStyleSheet   { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the rendering options with the default values
        /// </summary>
        public WebOptions()
        {
            EnableJavaScript = true;
            Background       = true;
            MediaType        = MediaType.Screen;
            Zoom             = DEFAULTZOOM;
            UserStyleSheet   = null;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options
        /// </summary>
        /// <exception cref="ArgumentException">A value is not valid</exception>
        internal void Validate()
        {
            if (double.IsNaN(Zoom) || Zoom < MINIMUMZOOM || Zoom > MAXIMUMZOOM)
            {
                throw new ArgumentException(
                    string.Format(CultureInfo.CurrentCulture, Messages.OptionZoomOutOfRange, MINIMUMZOOM, MAXIMUMZOOM));
            }
        }

        #endregion
    }
}
