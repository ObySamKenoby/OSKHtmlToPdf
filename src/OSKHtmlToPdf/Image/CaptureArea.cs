using System;
using System.Globalization;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Image
{
    /// <summary>
    /// Rectangle of the page captured in the image: the page intersected with the crop area, in pixels of the image and in CSS
    /// pixels for the clip of the screenshot
    /// </summary>
    /// <remarks>
    /// The scale is the device scale factor of the zoom (<see cref="WebOptions.Zoom"/>): a CSS pixel is <see cref="Scale"/>
    /// pixels of the image. The calculation does not use the browser.
    /// </remarks>
    internal sealed record CaptureArea
    {
        #region Constants

        /// <summary>
        /// Tolerance of the conversion from CSS pixels to pixels of the image, for the errors of the floating point
        /// multiplication (e.g. 0.1 × 30 = 3.0000000000000004, which must not become 4 pixels)
        /// </summary>
        private const double PIXELTOLERANCE = 1e-6;

        #endregion

        #region Properties

        /// <summary>
        /// Left edge in pixels of the image, from the left edge of the page
        /// </summary>
        public int    X         { get; }
        /// <summary>
        /// Top edge in pixels of the image, from the top edge of the page
        /// </summary>
        public int    Y         { get; }
        /// <summary>
        /// Width in pixels of the image, the width of the image produced
        /// </summary>
        public int    Width     { get; }
        /// <summary>
        /// Height in pixels of the image, the height of the image produced
        /// </summary>
        public int    Height    { get; }
        /// <summary>
        /// Pixels of the image in a CSS pixel: the device scale factor
        /// </summary>
        public double Scale     { get; }
        /// <summary>
        /// Left edge in CSS pixels
        /// </summary>
        public double CssX      => X / Scale;
        /// <summary>
        /// Top edge in CSS pixels
        /// </summary>
        public double CssY      => Y / Scale;
        /// <summary>
        /// Width in CSS pixels
        /// </summary>
        public double CssWidth  => Width / Scale;
        /// <summary>
        /// Height in CSS pixels
        /// </summary>
        public double CssHeight => Height / Scale;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates an area
        /// </summary>
        /// <param name="x">Left edge in pixels of the image</param>
        /// <param name="y">Top edge in pixels of the image</param>
        /// <param name="width">Width in pixels of the image</param>
        /// <param name="height">Height in pixels of the image</param>
        /// <param name="scale">Pixels of the image in a CSS pixel</param>
        private CaptureArea(int x, int y, int width, int height, double scale)
        {
            X      = x;
            Y      = y;
            Width  = width;
            Height = height;
            Scale  = scale;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Calculates the captured area: the page from its top left corner, intersected with the crop area
        /// </summary>
        /// <param name="pageWidth">Width of the page in pixels of the image: the width of the window, greater than zero</param>
        /// <param name="pageHeight">Height of the page in pixels of the image: the height of the window, or of the document for
        /// the full page, greater than zero</param>
        /// <param name="crop">Crop area in pixels of the image, already validated; null for the whole page</param>
        /// <param name="scale">Pixels of the image in a CSS pixel, greater than zero</param>
        /// <returns>Captured area</returns>
        /// <exception cref="ConversionException">The crop area is outside the page, or the area is larger than
        /// <see cref="ImageOptions.MAXIMUMSIZE"/> (<see cref="ConversionError.CaptureFailed"/>)</exception>
        public static CaptureArea Calculate(int pageWidth, int pageHeight, CropArea? crop, double scale)
        {
            var left   = crop?.X ?? 0;
            var top    = crop?.Y ?? 0;
            var right  = GetEnd(left, crop?.Width, pageWidth);
            var bottom = GetEnd(top, crop?.Height, pageHeight);

            if (left >= right || top >= bottom)
            {
                throw new ConversionException(ConversionError.CaptureFailed,
                    string.Format(CultureInfo.CurrentCulture, Messages.CaptureAreaEmpty, pageWidth, pageHeight));
            }

            var width  = right - left;
            var height = bottom - top;

            if (width > ImageOptions.MAXIMUMSIZE || height > ImageOptions.MAXIMUMSIZE)
            {
                throw new ConversionException(ConversionError.CaptureFailed, string.Format(
                    CultureInfo.CurrentCulture, Messages.CaptureAreaTooLarge, width, height, ImageOptions.MAXIMUMSIZE));
            }

            return new CaptureArea(left, top, width, height, scale);
        }

        /// <summary>
        /// Converts a length of the page in CSS pixels, such as the height of the document, to pixels of the image, rounding up
        /// so that the last partial pixel of the page is captured
        /// </summary>
        /// <param name="cssPixels">Length in CSS pixels, not negative</param>
        /// <param name="scale">Pixels of the image in a CSS pixel</param>
        /// <returns>Length in pixels of the image</returns>
        public static int ToImagePixels(double cssPixels, double scale)
            => (int)Math.Min(int.MaxValue, Math.Ceiling(cssPixels * scale - PIXELTOLERANCE));

        /// <summary>
        /// Converts a length in pixels of the image, such as the width of the window, to whole CSS pixels for the window of the
        /// browser, rounding up so that the window covers the whole image
        /// </summary>
        /// <param name="imagePixels">Length in pixels of the image, greater than zero</param>
        /// <param name="scale">Pixels of the image in a CSS pixel, greater than zero</param>
        /// <returns>Length in CSS pixels, at least 1</returns>
        public static int ToCssPixels(int imagePixels, double scale)
            => (int)Math.Max(1, Math.Min(int.MaxValue, Math.Ceiling(imagePixels / scale - PIXELTOLERANCE)));

        /// <summary>
        /// Gets the maximum length in whole CSS pixels whose image is within <see cref="ImageOptions.MAXIMUMSIZE"/>: the limit of
        /// the window widened by the smart width
        /// </summary>
        /// <param name="scale">Pixels of the image in a CSS pixel, greater than zero</param>
        /// <returns>Maximum length in CSS pixels</returns>
        public static int GetMaximumCssPixels(double scale)
            => (int)Math.Min(int.MaxValue, Math.Floor(ImageOptions.MAXIMUMSIZE / scale + PIXELTOLERANCE));

        /// <summary>
        /// Gets the end of a side of the area: the end of the crop, limited to the end of the page
        /// </summary>
        /// <param name="start">Start of the crop</param>
        /// <param name="length">Length of the crop; null to the end of the page</param>
        /// <param name="pageLength">Length of the page</param>
        /// <returns>End of the side, not beyond the page</returns>
        private static int GetEnd(int start, int? length, int pageLength)
            => length.HasValue ? (int)Math.Min(pageLength, (long)start + length.Value) : pageLength;

        #endregion
    }
}
