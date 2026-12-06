namespace OSKHtmlToPdf.Outline
{
    /// <summary>
    /// Values of the variables <c>[section]</c>, <c>[subsection]</c> and <c>[subsubsection]</c> of headers and footers for a
    /// page, calculated by <see cref="OutlineBuilder"/>
    /// </summary>
    internal sealed class PageSections
    {
        #region Properties

        /// <summary>
        /// Title of the entry of the first level of the outline of the object shown on the page; empty if there is none
        /// </summary>
        public string Section       { get; }
        /// <summary>
        /// Title of the entry of the second level shown on the page, a child of the section; empty if there is none
        /// </summary>
        public string Subsection    { get; }
        /// <summary>
        /// Title of the entry of the third level shown on the page, a child of the subsection; empty if there is none
        /// </summary>
        public string Subsubsection { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the values of the sections of a page
        /// </summary>
        /// <param name="section">Title of the section; empty if there is none</param>
        /// <param name="subsection">Title of the subsection; empty if there is none</param>
        /// <param name="subsubsection">Title of the subsubsection; empty if there is none</param>
        public PageSections(string section, string subsection, string subsubsection)
        {
            Section       = section;
            Subsection    = subsection;
            Subsubsection = subsubsection;
        }

        #endregion
    }
}
