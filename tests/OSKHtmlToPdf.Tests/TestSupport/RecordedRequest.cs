using System;
using System.Collections.Generic;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Request received by the test server: method, URL, headers and body, for the checks of the network options
    /// </summary>
    internal sealed class RecordedRequest
    {
        #region Properties

        /// <summary>
        /// HTTP method, for example GET or POST
        /// </summary>
        public string                              Method      { get; }
        /// <summary>
        /// Path and query of the URL as received, without the initial slash
        /// </summary>
        public string                              RelativeUrl { get; }
        /// <summary>
        /// Headers, name → values joined with commas; names compared without distinction between upper and lower case
        /// </summary>
        public IReadOnlyDictionary<string, string> Headers     { get; }
        /// <summary>
        /// Body of the request; empty without body
        /// </summary>
        public byte[]                              Body        { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the record of a request
        /// </summary>
        /// <param name="method">HTTP method</param>
        /// <param name="relativeUrl">Path and query without the initial slash</param>
        /// <param name="headers">Headers, with names compared without distinction between upper and lower case</param>
        /// <param name="body">Body of the request</param>
        public RecordedRequest(string method, string relativeUrl, IReadOnlyDictionary<string, string> headers, byte[] body)
        {
            Method      = method;
            RelativeUrl = relativeUrl;
            Headers     = headers;
            Body        = body;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Returns the value of a header
        /// </summary>
        /// <param name="name">Name of the header</param>
        /// <returns>Value of the header; null if the request does not have it</returns>
        public string? GetHeader(string name)
            => Headers.TryGetValue(name, out var value) ? value : null;

        /// <summary>
        /// Describes the request for the messages of the tests
        /// </summary>
        /// <returns>Method and URL</returns>
        public override string ToString()
            => Method + " /" + RelativeUrl;

        #endregion
    }
}
