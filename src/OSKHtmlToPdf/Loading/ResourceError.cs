namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Resource of a document that could not be loaded, recorded by the <see cref="ResourceErrorTracker"/>
    /// </summary>
    internal sealed class ResourceError
    {
        #region Properties

        /// <summary>
        /// URL of the resource
        /// </summary>
        public string Url   { get; }
        /// <summary>
        /// Cause of the error: network error code of Chromium (e.g. <c>net::ERR_NAME_NOT_RESOLVED</c>) or HTTP status
        /// </summary>
        public string Cause { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the error of a resource
        /// </summary>
        /// <param name="url">URL of the resource</param>
        /// <param name="cause">Cause of the error</param>
        public ResourceError(string url, string cause)
        {
            Url   = url;
            Cause = cause;
        }

        #endregion
    }
}
