namespace OSKHtmlToPdf.Rendering
{
    /// <summary>
    /// Position of a position marker in the PDF printed for its object: page and rectangle of its annotation
    /// (<see cref="ElementLocator"/>)
    /// </summary>
    /// <remarks>
    /// The coordinates are in points from the bottom left corner of the printed page, with the corners in order whatever the
    /// order written in the annotation.
    /// </remarks>
    internal sealed class MarkerPosition
    {
        #region Properties

        /// <summary>
        /// Index of the page in the PDF of the object, from 0
        /// </summary>
        public int    PageIndex { get; }
        /// <summary>
        /// Abscissa of the left edge
        /// </summary>
        public double Left      { get; }
        /// <summary>
        /// Ordinate of the bottom edge
        /// </summary>
        public double Bottom    { get; }
        /// <summary>
        /// Abscissa of the right edge
        /// </summary>
        public double Right     { get; }
        /// <summary>
        /// Ordinate of the top edge
        /// </summary>
        public double Top       { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the position of a marker
        /// </summary>
        /// <param name="pageIndex">Index of the page in the PDF of the object, from 0</param>
        /// <param name="left">Abscissa of the left edge</param>
        /// <param name="bottom">Ordinate of the bottom edge</param>
        /// <param name="right">Abscissa of the right edge</param>
        /// <param name="top">Ordinate of the top edge</param>
        public MarkerPosition(int pageIndex, double left, double bottom, double right, double top)
        {
            PageIndex = pageIndex;
            Left      = left;
            Bottom    = bottom;
            Right     = right;
            Top       = top;
        }

        #endregion
    }
}
