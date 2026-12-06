using System.Collections.Generic;
using System.Linq;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Consecutive pages of an object that shares the document of a header or footer, printed in the same block: the whole
    /// object, or a part of an object with more pages than a block
    /// </summary>
    internal sealed class StripSlice
    {
        #region Properties

        /// <summary>
        /// Index of the object among the objects that share the document, from 0
        /// </summary>
        public int         ObjectIndex { get; }
        /// <summary>
        /// Object of the pages
        /// </summary>
        public StripObject Object      { get; }
        /// <summary>
        /// Index of the first page in the object, from 0
        /// </summary>
        public int         FirstPage   { get; }
        /// <summary>
        /// Number of pages
        /// </summary>
        public int         PageCount   { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a slice of the pages of an object
        /// </summary>
        /// <param name="objectIndex">Index of the object among the objects that share the document</param>
        /// <param name="stripObject">Object of the pages</param>
        /// <param name="firstPage">Index of the first page in the object</param>
        /// <param name="pageCount">Number of pages</param>
        public StripSlice(int objectIndex, StripObject stripObject, int firstPage, int pageCount)
        {
            ObjectIndex = objectIndex;
            Object      = stripObject;
            FirstPage   = firstPage;
            PageCount   = pageCount;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Gets the values of the variables of the pages of the slice
        /// </summary>
        /// <returns>Values of each page, in order</returns>
        public IEnumerable<IReadOnlyDictionary<string, string>> GetValues()
            => Object.Values.Skip(FirstPage).Take(PageCount);

        #endregion
    }
}
