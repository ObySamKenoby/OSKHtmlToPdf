using System;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Rectangle of the page kept in the image, in pixels of the image from the top left corner of the page
    /// </summary>
    /// <remarks>
    /// The rectangle is intersected with the captured page: the parts outside the page are left out, and a rectangle entirely
    /// outside the page makes the conversion fail, because the image would be empty. With a zoom different from 1 the pixels of
    /// the image are not CSS pixels (<see cref="WebOptions.Zoom"/>).
    /// </remarks>
    public class CropArea
    {
        #region Properties

        /// <summary>
        /// Left edge of the rectangle, not negative; default 0, from the left edge of the page
        /// </summary>
        public int  X      { get; set; }
        /// <summary>
        /// Top edge of the rectangle, not negative; default 0, from the top edge of the page
        /// </summary>
        public int  Y      { get; set; }
        /// <summary>
        /// Width of the rectangle, greater than zero; null to the right edge of the page; default null
        /// </summary>
        public int? Width  { get; set; }
        /// <summary>
        /// Height of the rectangle, greater than zero; null to the bottom edge of the page; default null
        /// </summary>
        public int? Height { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a crop area that keeps the whole page: from the top left corner to the right and bottom edges
        /// </summary>
        public CropArea()
            : this(0, 0, null, null)
        {
        }

        /// <summary>
        /// Creates a crop area
        /// </summary>
        /// <param name="x">Left edge, not negative</param>
        /// <param name="y">Top edge, not negative</param>
        /// <param name="width">Width, greater than zero; null to the right edge of the page</param>
        /// <param name="height">Height, greater than zero; null to the bottom edge of the page</param>
        public CropArea(int x, int y, int? width, int? height)
        {
            X      = x;
            Y      = y;
            Width  = width;
            Height = height;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the rectangle
        /// </summary>
        /// <exception cref="ArgumentException">A coordinate is negative, or a dimension is not greater than zero</exception>
        internal void Validate()
        {
            if (X < 0 || Y < 0 || Width <= 0 || Height <= 0)
            {
                throw new ArgumentException(Messages.OptionCropInvalid);
            }
        }

        #endregion
    }
}
