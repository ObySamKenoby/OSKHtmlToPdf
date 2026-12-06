using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Size of the browser window in CSS pixels, used for the screen layout of the page before printing (scripts, media
    /// queries); in print the width of the layout is the width of the printable area
    /// </summary>
    public sealed record ViewportSize
    {
        #region Constants

        /// <summary>
        /// Text of a viewport size: width and height in pixels separated by "x", e.g. "1280x1024"
        /// </summary>
        private const string VIEWPORTSIZEPATTERN = @"^\s*(\d+)\s*[xX]\s*(\d+)\s*$";

        #endregion

        #region Properties

        /// <summary>
        /// Width in CSS pixels
        /// </summary>
        public int Width  { get; }
        /// <summary>
        /// Height in CSS pixels
        /// </summary>
        public int Height { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a viewport size
        /// </summary>
        /// <param name="width">Width in CSS pixels, greater than zero</param>
        /// <param name="height">Height in CSS pixels, greater than zero</param>
        /// <exception cref="ArgumentOutOfRangeException">Width or height is not greater than zero</exception>
        public ViewportSize(int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentOutOfRangeException(width <= 0 ? nameof(width) : nameof(height), Messages.ViewportSizeNotPositive);
            }

            Width  = width;
            Height = height;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Reads a viewport size from a text such as "1280x1024"
        /// </summary>
        /// <param name="text">Text to read</param>
        /// <returns>Viewport size read from the text</returns>
        /// <exception cref="FormatException">The text is not a valid viewport size</exception>
        public static ViewportSize Parse(string text)
            => TryParse(text, out var result)
                ? result
                : throw new FormatException(string.Format(CultureInfo.CurrentCulture, Messages.ViewportSizeInvalid, text));

        /// <summary>
        /// Reads a viewport size from a text such as "1280x1024", if it is valid
        /// </summary>
        /// <param name="text">Text to read</param>
        /// <param name="result">Viewport size read from the text; null if the text is not valid</param>
        /// <returns>True if the text is a valid viewport size, with width and height greater than zero</returns>
        public static bool TryParse(string? text, [NotNullWhen(true)] out ViewportSize? result)
        {
            result = null;

            if (text != null)
            {
                var match = Regex.Match(text, VIEWPORTSIZEPATTERN);

                if (match.Success
                    && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var width)
                    && int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var height)
                    && width > 0
                    && height > 0)
                {
                    result = new ViewportSize(width, height);
                }
            }

            return result != null;
        }

        /// <summary>
        /// Returns the size in the format read by <see cref="Parse(string)"/>, e.g. "1280x1024"
        /// </summary>
        /// <returns>Width and height separated by "x"</returns>
        public override string ToString()
            => string.Format(CultureInfo.InvariantCulture, "{0}x{1}", Width, Height);

        #endregion
    }
}
