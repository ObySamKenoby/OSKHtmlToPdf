namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Part of the strips of an object printed in a single PDF: the strips of consecutive pages of the object, from
    /// <see cref="ObjectPage"/> to the first page of the next part or to the last page of the object
    /// </summary>
    internal sealed class StripPart
    {
        #region Properties

        /// <summary>
        /// PDF of the strips, possibly shared with other objects or with other parts of the same object
        /// </summary>
        public byte[] Pdf        { get; }
        /// <summary>
        /// Index in <see cref="Pdf"/> of the strip of the page <see cref="ObjectPage"/> of the object, from 0
        /// </summary>
        public int    FirstPage  { get; }
        /// <summary>
        /// Index of the first page of the object covered by the part, from 0
        /// </summary>
        public int    ObjectPage { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a part of the strips of an object
        /// </summary>
        /// <param name="pdf">PDF of the strips</param>
        /// <param name="firstPage">Index in the PDF of the strip of the first page covered by the part, from 0</param>
        /// <param name="objectPage">Index of the first page of the object covered by the part, from 0</param>
        public StripPart(byte[] pdf, int firstPage, int objectPage)
        {
            Pdf        = pdf;
            FirstPage  = firstPage;
            ObjectPage = objectPage;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Gets the index in <see cref="Pdf"/> of the strip of a page of the object covered by the part
        /// </summary>
        /// <param name="pageIndex">Index of the page in the object, from 0</param>
        /// <returns>Index of the page in the PDF, from 0</returns>
        public int GetPdfPage(int pageIndex)
            => FirstPage + pageIndex - ObjectPage;

        #endregion
    }
}
