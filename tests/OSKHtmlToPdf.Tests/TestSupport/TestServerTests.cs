using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Tests on the routes and on the record of the requests of the test server, used by the tests of the network options
    /// </summary>
    [TestClass]
    public class TestServerTests
    {
        #region Constants

        /// <summary>
        /// Test page served by the routes
        /// </summary>
        private const string PAGE = "Links/second.html";

        #endregion

        #region Methods

        /// <summary>
        /// The server records method, URL with the query, headers and body of a request
        /// </summary>
        [TestMethod]
        public async Task GetRequests_Post_RecordsMethodHeadersAndBody()
        {
            // Arrange
            var server      = TestServer.GetInstance();
            var relativeUrl = PAGE + "?id=" + Guid.NewGuid().ToString("N");
            var body        = new byte[] { 0, 1, 2, 0xFF };

            using var client  = CreateClient();
            using var content = new ByteArrayContent(body);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            client.DefaultRequestHeaders.Add("X-Token", "abc");

            // Act
            using var response = await client.PostAsync(server.GetUrl(relativeUrl), content);
            var requests = server.GetRequests(relativeUrl);

            // Assert
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            Assert.HasCount(1, requests);
            Assert.AreEqual("POST", requests[0].Method);
            Assert.AreEqual("abc", requests[0].GetHeader("x-token"));
            Assert.IsNull(requests[0].GetHeader("X-Missing"));
            CollectionAssert.AreEqual(body, requests[0].Body);
        }

        /// <summary>
        /// The authentication route answers 401 with a basic challenge without credentials or with wrong credentials, and
        /// serves the page with the right ones
        /// </summary>
        [TestMethod]
        public async Task Respond_AuthRoute_RequiresCredentials()
        {
            // Arrange
            var server = TestServer.GetInstance();
            var url    = server.GetUrl(TestServer.AUTHROUTE + "user/secret/" + PAGE);

            using var client = CreateClient();

            // Act
            using var anonymous = await client.GetAsync(url);
            using var wrong     = await SendWithCredentialsAsync(client, url, "user:wrong");
            using var right     = await SendWithCredentialsAsync(client, url, "user:secret");

            // Assert
            Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            Assert.AreEqual("Basic", anonymous.Headers.WwwAuthenticate.Single().Scheme);
            Assert.AreEqual("realm=\"" + TestServer.AUTHREALM + "\"", anonymous.Headers.WwwAuthenticate.Single().Parameter);
            Assert.AreEqual(HttpStatusCode.Unauthorized, wrong.StatusCode);
            Assert.AreEqual(HttpStatusCode.OK, right.StatusCode);
        }

        /// <summary>
        /// The cookie route sets a session HttpOnly cookie and serves the page; the redirect route with 303 points to the path
        /// </summary>
        [TestMethod]
        public async Task Respond_SetCookieAndSeeOtherRoutes_SetCookieAndRedirect()
        {
            // Arrange
            var server = TestServer.GetInstance();

            using var client = CreateClient();

            // Act
            using var cookie   = await client.GetAsync(server.GetUrl(TestServer.SETCOOKIEROUTE + "name/value/" + PAGE));
            using var seeOther = await client.GetAsync(server.GetUrl(TestServer.SEEOTHERROUTE + PAGE));

            // Assert
            Assert.AreEqual(HttpStatusCode.OK, cookie.StatusCode);
            Assert.AreEqual("name=value; Path=/; HttpOnly", cookie.Headers.GetValues("Set-Cookie").Single());
            Assert.AreEqual(HttpStatusCode.SeeOther, seeOther.StatusCode);
            Assert.AreEqual("/" + PAGE, seeOther.Headers.Location!.OriginalString);
        }

        /// <summary>
        /// Creates a client that does not follow the redirects and does not keep the cookies
        /// </summary>
        /// <returns>HTTP client</returns>
        private static HttpClient CreateClient()
            => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

        /// <summary>
        /// Sends a GET request with basic credentials
        /// </summary>
        /// <param name="client">HTTP client</param>
        /// <param name="url">URL of the request</param>
        /// <param name="credentials">User and password separated by a colon</param>
        /// <returns>Response</returns>
        private static Task<HttpResponseMessage> SendWithCredentialsAsync(HttpClient client, string url, string credentials)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);

            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));

            return client.SendAsync(request);
        }

        #endregion
    }
}
