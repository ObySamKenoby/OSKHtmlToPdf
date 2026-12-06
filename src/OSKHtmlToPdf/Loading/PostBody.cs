namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Body of the POST request of an object, prepared at the start of the conversion and sent by the interception on the main
    /// request (<see cref="RequestInterceptor"/>)
    /// </summary>
    internal sealed class PostBody
    {
        #region Properties

        /// <summary>
        /// Value of the Content-Type header: <c>application/x-www-form-urlencoded</c>, or <c>multipart/form-data</c> with its
        /// boundary
        /// </summary>
        public string ContentType { get; }
        /// <summary>
        /// Bytes of the body, sent unchanged
        /// </summary>
        public byte[] Content     { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the body of a POST request
        /// </summary>
        /// <param name="contentType">Value of the Content-Type header</param>
        /// <param name="content">Bytes of the body</param>
        public PostBody(string contentType, byte[] content)
        {
            ContentType = contentType;
            Content     = content;
        }

        #endregion
    }
}
