using System;
using System.Collections.Generic;
using System.Text.Json;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Request paused by the interception of the tab: the parameters of the event <c>Fetch.requestPaused</c> of the DevTools
    /// protocol used by the <see cref="RequestInterceptor"/>
    /// </summary>
    internal sealed class PausedRequest
    {
        #region Properties

        /// <summary>
        /// Identifier of the paused request, with which it is resolved
        /// </summary>
        public string                              RequestId    { get; }
        /// <summary>
        /// Identifier of the request in the network events, the same of <see cref="IRequest.Id"/>; null if Chromium does not give it
        /// </summary>
        public string?                             NetworkId    { get; }
        /// <summary>
        /// URL of the request
        /// </summary>
        public string                              Url          { get; }
        /// <summary>
        /// Type of the resource requested; <see cref="ResourceType.Unknown"/> for a type that PuppeteerSharp does not know
        /// </summary>
        public ResourceType                        ResourceType { get; }
        /// <summary>
        /// Headers of the request sent by the browser
        /// </summary>
        public IReadOnlyDictionary<string, string> Headers      { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a paused request
        /// </summary>
        /// <param name="requestId">Identifier of the paused request</param>
        /// <param name="networkId">Identifier of the request in the network events</param>
        /// <param name="url">URL of the request</param>
        /// <param name="resourceType">Type of the resource</param>
        /// <param name="headers">Headers of the request</param>
        public PausedRequest(string requestId, string? networkId, string url, ResourceType resourceType,
            IReadOnlyDictionary<string, string> headers)
        {
            RequestId    = requestId;
            NetworkId    = networkId;
            Url          = url;
            ResourceType = resourceType;
            Headers      = headers;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Reads the parameters of the event <c>Fetch.requestPaused</c>
        /// </summary>
        /// <param name="parameters">Parameters of the event</param>
        /// <returns>Paused request</returns>
        /// <exception cref="InvalidOperationException">A required parameter is missing or has another type</exception>
        /// <exception cref="KeyNotFoundException">A required parameter is missing</exception>
        public static PausedRequest FromJson(JsonElement parameters)
        {
            var request = parameters.GetProperty("request");
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (request.TryGetProperty("headers", out var headersElement) && headersElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var header in headersElement.EnumerateObject())
                {
                    headers[header.Name] = header.Value.GetString() ?? string.Empty;
                }
            }

            // The names of the protocol differ from those of PuppeteerSharp only in the case (Stylesheet, StyleSheet)
            var resourceType = Enum.TryParse<ResourceType>(parameters.GetProperty("resourceType").GetString(), true, out var type)
                                   ? type
                                   : ResourceType.Unknown;
            var networkId    = parameters.TryGetProperty("networkId", out var networkElement) ? networkElement.GetString() : null;

            return new PausedRequest(parameters.GetProperty("requestId").GetString()!, networkId,
                request.GetProperty("url").GetString()!, resourceType, headers);
        }

        #endregion
    }
}
