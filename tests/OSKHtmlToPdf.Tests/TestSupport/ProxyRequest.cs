namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Request received by the test proxy
    /// </summary>
    internal sealed class ProxyRequest
    {
        #region Properties

        /// <summary>
        /// Kind of request: <see cref="TestProxy.HTTPKIND"/>, <see cref="TestProxy.CONNECTKIND"/>,
        /// <see cref="TestProxy.SOCKS5KIND"/> or <see cref="TestProxy.SOCKS4KIND"/>
        /// </summary>
        public string  Kind          { get; }
        /// <summary>
        /// Target: absolute URL of an HTTP request, host:port of a tunnel
        /// </summary>
        public string  Target        { get; }
        /// <summary>
        /// Value of the Proxy-Authorization header; null without it, and for the SOCKS tunnels
        /// </summary>
        public string? Authorization { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the record of a request
        /// </summary>
        /// <param name="kind">Kind of request</param>
        /// <param name="target">Absolute URL or host:port</param>
        /// <param name="authorization">Value of the Proxy-Authorization header</param>
        public ProxyRequest(string kind, string target, string? authorization)
        {
            Kind          = kind;
            Target        = target;
            Authorization = authorization;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Describes the request for the messages of the tests
        /// </summary>
        /// <returns>Kind and target</returns>
        public override string ToString()
            => Kind + " " + Target;

        #endregion
    }
}
