using System;
using System.Globalization;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Options of the conversion of an HTML page to an image: origin, format, size of the window, crop, quality, transparency,
    /// and the load, rendering, request and network options shared with the pages of a PDF
    /// </summary>
    /// <remarks>
    /// Width, height and crop are in pixels of the image. The zoom of <see cref="WebOptions.Zoom"/> is the device scale factor:
    /// the image keeps the width <see cref="Width"/> and the page is laid out on <c>Width / Zoom</c> CSS pixels, as with the
    /// zoom of a browser.
    /// </remarks>
    /// <example>
    /// <code>
    /// var options = new ImageOptions(HtmlSource.FromUrl("https://example.com"));
    /// options.Format = ImageFormat.Jpeg;
    /// options.Width  = 1280;
    /// options.Height = 720;
    /// </code>
    /// </example>
    public class ImageOptions
    {
        #region Constants

        /// <summary>
        /// Maximum width and height of the window and of the captured image, in pixels of the image: the limit of Chromium on the
        /// size of the captured surfaces
        /// </summary>
        public const int MAXIMUMSIZE = 16384;

        /// <summary>
        /// Minimum quality of the lossy formats
        /// </summary>
        public const int MINIMUMQUALITY = 0;

        /// <summary>
        /// Maximum quality of the lossy formats
        /// </summary>
        public const int MAXIMUMQUALITY = 100;

        /// <summary>
        /// Height of the window for the layout of the full page, in pixels of the image: 4:3 with the default width, as a
        /// screen; it is the height of the units <c>vh</c> and of the area of the elements with <c>position: fixed</c>
        /// </summary>
        internal const int FULLPAGEWINDOWHEIGHT = 768;

        /// <summary>
        /// Default width of the window, in pixels of the image, as in wkhtmltoimage
        /// </summary>
        private const int DEFAULTWIDTH = 1024;

        /// <summary>
        /// Default quality of the lossy formats, as in wkhtmltoimage
        /// </summary>
        private const int DEFAULTQUALITY = 94;

        #endregion

        #region Properties

        /// <summary>
        /// Origin of the HTML of the page
        /// </summary>
        public HtmlSource     Source      { get; }
        /// <summary>
        /// Load options of the page
        /// </summary>
        public LoadOptions    Load        { get; }
        /// <summary>
        /// Request options of the page: HTTP headers, POST fields, credentials, access to the local files and images
        /// </summary>
        public RequestOptions Requests    { get; }
        /// <summary>
        /// Rendering options of the page: JavaScript, media type, zoom and user style sheet
        /// </summary>
        /// <remarks>
        /// <see cref="WebOptions.Background"/> is not used: the background colors and images of the page are always captured.
        /// <see cref="WebOptions.Zoom"/> is the device scale factor (see <see cref="ImageOptions"/>).
        /// </remarks>
        public WebOptions     Web         { get; }
        /// <summary>
        /// Network options of the conversion: proxy, initial cookies and certificate errors
        /// </summary>
        public NetworkOptions Network     { get; }
        /// <summary>
        /// Maximum duration of the whole conversion (loading, waits and capture), greater than zero, or
        /// <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> for no limit; default 60 seconds
        /// </summary>
        public TimeSpan       Timeout     { get; set; }
        /// <summary>
        /// Format of the image; default <see cref="ImageFormat.Png"/>
        /// </summary>
        public ImageFormat    Format      { get; set; }
        /// <summary>
        /// Width of the window and of the image in pixels of the image, between 1 and <see cref="MAXIMUMSIZE"/>; with
        /// <see cref="SmartWidth"/> the window is widened to the content; default 1024
        /// </summary>
        public int            Width       { get; set; }
        /// <summary>
        /// Widens the window until the page has no horizontal scrolling, up to <see cref="MAXIMUMSIZE"/>; false for an image
        /// exactly <see cref="Width"/> wide, with the content beyond the window cut; default true
        /// </summary>
        public bool           SmartWidth  { get; set; }
        /// <summary>
        /// Height of the window and of the image in pixels of the image, between 1 and <see cref="MAXIMUMSIZE"/>: the image is
        /// the visible part of the window from the top of the page; null for the full page, with the layout of a window 768
        /// pixels high; default null
        /// </summary>
        public int?           Height      { get; set; }
        /// <summary>
        /// Rectangle of the page kept in the image; null for the whole page; default null
        /// </summary>
        public CropArea?      Crop        { get; set; }
        /// <summary>
        /// Quality of the lossy formats, between <see cref="MINIMUMQUALITY"/> and <see cref="MAXIMUMQUALITY"/>; ignored for the
        /// formats without <see cref="ImageFormat.SupportsQuality"/> (PNG); default 94
        /// </summary>
        public int            Quality     { get; set; }
        /// <summary>
        /// Makes transparent the default background of the page; the backgrounds declared by the page stay. Only for the formats
        /// with <see cref="ImageFormat.SupportsTransparency"/> (PNG and WebP); default false
        /// </summary>
        public bool           Transparent { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the options of the conversion of a page to an image, with the default values
        /// </summary>
        /// <param name="source">Origin of the HTML of the page</param>
        /// <exception cref="ArgumentNullException">The origin is null</exception>
        public ImageOptions(HtmlSource source)
        {
            Source      = source ?? throw new ArgumentNullException(nameof(source));
            Load        = new LoadOptions();
            Requests    = new RequestOptions();
            Web         = new WebOptions();
            Network     = new NetworkOptions();
            Timeout     = TimeSpan.FromSeconds(PdfDocumentOptions.DEFAULTTIMEOUTSECONDS);
            Format      = ImageFormat.Png;
            Width       = DEFAULTWIDTH;
            SmartWidth  = true;
            Height      = null;
            Crop        = null;
            Quality     = DEFAULTQUALITY;
            Transparent = false;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options; the conversion calls it before starting
        /// </summary>
        /// <exception cref="ArgumentException">A value is not valid; the message is localized</exception>
        public void Validate()
        {
            PdfDocumentOptions.CheckValueSet(Format, nameof(Format));
            PdfDocumentOptions.ValidateTimeout(Timeout);

            if (Width < 1 || Width > MAXIMUMSIZE || Height < 1 || Height > MAXIMUMSIZE)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionImageSizeOutOfRange, MAXIMUMSIZE));
            }

            if (Quality < MINIMUMQUALITY || Quality > MAXIMUMQUALITY)
            {
                throw new ArgumentException(string.Format(
                    CultureInfo.CurrentCulture, Messages.OptionQualityOutOfRange, MINIMUMQUALITY, MAXIMUMQUALITY));
            }

            Crop?.Validate();

            if (Transparent && !Format.SupportsTransparency)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionTransparentNotSupported, Format));
            }

            Load.Validate();
            Requests.Validate(Source, Source.ToString());
            Web.Validate();
            Network.Validate();
        }

        /// <summary>
        /// Gets the height of the window for the layout of the page: <see cref="Height"/>, or for the full page the height of
        /// a screen
        /// </summary>
        /// <returns>Height of the window in pixels of the image</returns>
        internal int GetWindowHeight()
            => Height ?? FULLPAGEWINDOWHEIGHT;

        #endregion
    }
}
