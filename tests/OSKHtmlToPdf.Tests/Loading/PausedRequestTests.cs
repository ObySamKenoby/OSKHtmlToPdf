using System.Text.Json;
using OSKHtmlToPdf.Loading;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Tests.Loading
{
    /// <summary>
    /// Tests on the reading of the event <c>Fetch.requestPaused</c> of the DevTools protocol
    /// </summary>
    [TestClass]
    public class PausedRequestTests
    {
        #region Methods

        /// <summary>
        /// The parameters are read with the type of the resource of PuppeteerSharp, whose names differ only in the case
        /// </summary>
        [TestMethod]
        public void FromJson_Parameters_ReadsRequest()
        {
            // Arrange
            using var json = JsonDocument.Parse(
                "{\"requestId\":\"interception-1\",\"networkId\":\"42.1\",\"resourceType\":\"Stylesheet\",\"frameId\":\"F\","
                + "\"request\":{\"url\":\"https://example.com/style.css\",\"method\":\"GET\",\"headers\":{\"Accept\":\"text/css\"}}}");

            // Act
            var request = PausedRequest.FromJson(json.RootElement);

            // Assert
            Assert.AreEqual("interception-1", request.RequestId);
            Assert.AreEqual("42.1", request.NetworkId);
            Assert.AreEqual("https://example.com/style.css", request.Url);
            Assert.AreEqual(ResourceType.StyleSheet, request.ResourceType);
            Assert.AreEqual("text/css", request.Headers["accept"]);
        }

        /// <summary>
        /// A type of resource unknown to PuppeteerSharp is <see cref="ResourceType.Unknown"/>; the identifier of the network
        /// and the headers can be missing
        /// </summary>
        [TestMethod]
        public void FromJson_UnknownTypeWithoutOptionalParameters_ReadsDefaults()
        {
            // Arrange
            using var json = JsonDocument.Parse(
                "{\"requestId\":\"interception-2\",\"resourceType\":\"FutureType\",\"request\":{\"url\":\"https://example.com/\"}}");

            // Act
            var request = PausedRequest.FromJson(json.RootElement);

            // Assert
            Assert.IsNull(request.NetworkId);
            Assert.AreEqual(ResourceType.Unknown, request.ResourceType);
            Assert.IsEmpty(request.Headers);
        }

        #endregion
    }
}
