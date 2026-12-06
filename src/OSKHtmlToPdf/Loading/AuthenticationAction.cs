namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Answer of the <see cref="RequestInterceptor"/> to an authentication challenge of a server or of a proxy
    /// </summary>
    internal enum AuthenticationAction
    {
        /// <summary>
        /// The challenge is cancelled: the request ends with the status of the challenge (401 or 407)
        /// </summary>
        CancelAuth,

        /// <summary>
        /// The credentials of the object are given to the server, or the credentials of the proxy of the conversion to the proxy
        /// </summary>
        ProvideCredentials
    }
}
