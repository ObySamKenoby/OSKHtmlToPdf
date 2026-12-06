namespace OSKHtmlToPdf.Rendering
{
    /// <summary>
    /// Result of the search of the element indicated by the fragment of a URL in a loaded page
    /// </summary>
    /// <remarks>
    /// The values are the codes returned by the script of <see cref="ElementLocator"/>.
    /// </remarks>
    internal enum FragmentResolution
    {
        /// <summary>
        /// No element is indicated by the fragment: no marker
        /// </summary>
        Missing = 0,

        /// <summary>
        /// The element exists and has a marker; the marker has no annotation in the printed PDF if the element is not printed
        /// (hidden)
        /// </summary>
        Marked = 1,

        /// <summary>
        /// The fragment indicates the top of the document (empty fragment, or "top" without an element with that id or name):
        /// no marker
        /// </summary>
        DocumentTop = 2
    }
}
