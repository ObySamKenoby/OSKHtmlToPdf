using System.Collections.Generic;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Object that receives the strips of a document of a header or footer, possibly shared with other objects: its header or
    /// footer, the values of the variables of its pages and its description for the messages
    /// </summary>
    internal sealed class StripObject
    {
        #region Properties

        /// <summary>
        /// Header or footer of the object: spacing and line of its strips
        /// </summary>
        public HeaderFooterOptions Options { get; }

        /// <summary>
        /// Values of the variables and of the replacements of each page of the object, in order: one strip for each page
        /// </summary>
        public IReadOnlyList<IReadOnlyDictionary<string, string>> Values { get; }

        /// <summary>
        /// Description of the origin of the object, for the messages
        /// </summary>
        public string Source { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates an object that receives strips
        /// </summary>
        /// <param name="options">Header or footer of the object</param>
        /// <param name="values">Values of the variables of each page of the object</param>
        /// <param name="source">Description of the origin of the object</param>
        public StripObject(HeaderFooterOptions options, IReadOnlyList<IReadOnlyDictionary<string, string>> values, string source)
        {
            Options = options;
            Values  = values;
            Source  = source;
        }

        #endregion
    }
}
