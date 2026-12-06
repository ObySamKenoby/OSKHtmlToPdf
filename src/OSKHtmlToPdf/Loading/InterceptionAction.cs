namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Answer of the <see cref="RequestInterceptor"/> to an intercepted request
    /// </summary>
    internal enum InterceptionAction
    {
        /// <summary>
        /// The request goes on unchanged
        /// </summary>
        Continue,

        /// <summary>
        /// The main request is answered with the HTML in memory, or with the file decoded with the given encoding
        /// </summary>
        RespondWithDocument,

        /// <summary>
        /// The main request goes on with the headers of the object added
        /// </summary>
        ContinueWithHeaders,

        /// <summary>
        /// The main request goes on with the POST method, the body of the object and the headers of the object added
        /// </summary>
        ContinueWithPost,

        /// <summary>
        /// The request of a local file outside the allowed paths is blocked, with a warning
        /// </summary>
        BlockFile,

        /// <summary>
        /// The request of an image is blocked, without warning, because the images are not loaded
        /// </summary>
        BlockImage
    }
}
