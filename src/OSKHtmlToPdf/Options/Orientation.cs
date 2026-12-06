namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Orientation of the pages of the document
    /// </summary>
    public enum Orientation
    {
        /// <summary>
        /// The page size is used as given: for the standard sizes the height is greater than the width
        /// </summary>
        Portrait,

        /// <summary>
        /// Width and height of the page size are swapped
        /// </summary>
        Landscape
    }
}
