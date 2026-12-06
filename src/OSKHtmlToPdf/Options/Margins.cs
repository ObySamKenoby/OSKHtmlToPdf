namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Margins of the pages, between the edge of the page and the printable area
    /// </summary>
    public class Margins
    {
        #region Constants

        /// <summary>
        /// Default margin on every side, in millimeters
        /// </summary>
        private const double DEFAULTMARGINMILLIMETERS = 10;

        #endregion

        #region Properties

        /// <summary>
        /// Top margin
        /// </summary>
        public Length Top    { get; set; }
        /// <summary>
        /// Right margin
        /// </summary>
        public Length Right  { get; set; }
        /// <summary>
        /// Bottom margin
        /// </summary>
        public Length Bottom { get; set; }
        /// <summary>
        /// Left margin
        /// </summary>
        public Length Left   { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the default margins: 10 mm on every side
        /// </summary>
        public Margins()
            : this(new Length(DEFAULTMARGINMILLIMETERS, LengthUnit.Millimeter))
        {
        }

        /// <summary>
        /// Creates the same margin on every side
        /// </summary>
        /// <param name="all">Margin of every side</param>
        public Margins(Length all)
            : this(all, all, all, all)
        {
        }

        /// <summary>
        /// Creates margins with a value for each side, in the order of CSS
        /// </summary>
        /// <param name="top">Top margin</param>
        /// <param name="right">Right margin</param>
        /// <param name="bottom">Bottom margin</param>
        /// <param name="left">Left margin</param>
        public Margins(Length top, Length right, Length bottom, Length left)
        {
            Top    = top;
            Right  = right;
            Bottom = bottom;
            Left   = left;
        }

        #endregion
    }
}
