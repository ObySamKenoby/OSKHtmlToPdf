namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Origin of the HTML of an object
    /// </summary>
    public enum HtmlSourceKind
    {
        /// <summary>
        /// Local file, read by the browser or with the given encoding
        /// </summary>
        File,

        /// <summary>
        /// URL with the http, https or file scheme
        /// </summary>
        Url,

        /// <summary>
        /// HTML given as text
        /// </summary>
        Html
    }
}
