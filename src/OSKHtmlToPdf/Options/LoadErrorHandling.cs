namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// What to do when a page or one of its resources cannot be loaded: network error or HTTP error status (400 or greater)
    /// </summary>
    public enum LoadErrorHandling
    {
        /// <summary>
        /// The conversion fails
        /// </summary>
        Abort,

        /// <summary>
        /// The object is left out of the document and a warning is raised
        /// </summary>
        Skip,

        /// <summary>
        /// A warning is raised and what has been loaded is printed
        /// </summary>
        Ignore
    }
}
