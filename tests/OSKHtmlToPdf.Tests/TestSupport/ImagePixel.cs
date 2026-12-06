using System;
using System.Globalization;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Color of a pixel of an image read by <see cref="ImageProbe"/>, with the components from 0 to 255
    /// </summary>
    internal sealed record ImagePixel
    {
        #region Constants

        /// <summary>
        /// Maximum value of a component: opaque alpha, full color
        /// </summary>
        public const int MAXIMUMCOMPONENT = 255;

        #endregion

        #region Properties

        /// <summary>
        /// Red component
        /// </summary>
        public int Red   { get; }
        /// <summary>
        /// Green component
        /// </summary>
        public int Green { get; }
        /// <summary>
        /// Blue component
        /// </summary>
        public int Blue  { get; }
        /// <summary>
        /// Alpha component: 0 transparent, 255 opaque
        /// </summary>
        public int Alpha { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a pixel
        /// </summary>
        /// <param name="red">Red component</param>
        /// <param name="green">Green component</param>
        /// <param name="blue">Blue component</param>
        /// <param name="alpha">Alpha component</param>
        public ImagePixel(int red, int green, int blue, int alpha = MAXIMUMCOMPONENT)
        {
            Red   = red;
            Green = green;
            Blue  = blue;
            Alpha = alpha;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks whether the pixel is close to another, component by component: the lossy formats change the colors a little
        /// </summary>
        /// <param name="other">Pixel to compare</param>
        /// <param name="tolerance">Maximum difference of each component; 0 for the lossless formats</param>
        /// <returns>True if no component differs more than the tolerance</returns>
        public bool IsCloseTo(ImagePixel other, int tolerance)
            => Math.Abs(Red - other.Red) <= tolerance
               && Math.Abs(Green - other.Green) <= tolerance
               && Math.Abs(Blue - other.Blue) <= tolerance
               && Math.Abs(Alpha - other.Alpha) <= tolerance;

        /// <summary>
        /// Returns the components, for the messages of the assertions
        /// </summary>
        /// <returns>Components as rgba(r, g, b, a)</returns>
        public override string ToString()
            => string.Format(CultureInfo.InvariantCulture, "rgba({0}, {1}, {2}, {3})", Red, Green, Blue, Alpha);

        #endregion
    }
}
