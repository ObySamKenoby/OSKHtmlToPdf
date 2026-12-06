using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using OSKHtmlToPdf.Tests.TestSupport;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of the network options of the conversion: request options and handling of the errors of the resources of the
    /// documents of the headers and of the tables of contents, cookies, proxy, certificates and access to the local network
    /// </summary>
    public partial class PdfConverterTests
    {
        #region Constants

        /// <summary>
        /// Folder of the test pages of the network options, with a header and a style sheet of the table of contents that use
        /// an image of their folder and one of the sibling folder of the loading
        /// </summary>
        private const string NETWORKFOLDER     = "Network";
        private const string NETWORKHEADERFILE = "header.html";
        private const string NETWORKTOCFILE    = "toc.xsl";
        private const string NETWORKIMAGEFILE  = "image.svg";
        private const string LOADINGFOLDER     = "Loading";

        /// <summary>
        /// Text of the header document with a resource not loaded
        /// </summary>
        private const string RESOURCEHEADERTEXT = "RESOURCE-HEADER";

        private const string NETWORKHEADERNAME  = "X-OSK-Test";
        private const string NETWORKHEADERVALUE = "header value";

        /// <summary>
        /// Rule of the bypass list that uses the proxy also for the loopback addresses of the test servers
        /// </summary>
        private const string LOOPBACKRULE = "<-loopback>";

        private const string PROXYUSERNAME = "proxy-user";
        private const string PROXYPASSWORD = "proxy-pàss";

        /// <summary>
        /// Network error of Chromium for the self-signed certificate of the test HTTPS server
        /// </summary>
        private const string CERTIFICATEERROR = "net::ERR_CERT_AUTHORITY_INVALID";

        /// <summary>
        /// JavaScript delay that keeps a conversion open while another runs
        /// </summary>
        private const int CONCURRENTDELAYMILLISECONDS = 1000;

        #endregion

        #region Methods

        #region Network

        /// <summary>
        /// A local header document reads the files of its folder: the image outside it is blocked with a warning that names the
        /// header document, unless the object allows its folder
        /// </summary>
        /// <param name="allowLoadingFolder">The object allows the folder of the image outside</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task ConvertAsync_LocalHeaderDocument_FollowsLocalFileRule(bool allowLoadingFolder)
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var warnings  = CollectWarnings(converter);
            var header    = HtmlSource.FromFile(TestPdf.GetPagePath(NETWORKFOLDER, NETWORKHEADERFILE));
            var document  = TestPdf.CreateDocument(CreateHtmlSource("NETWORKPAGE"));
            document.Objects[0].Header.Html = header;

            if (allowLoadingFolder)
            {
                document.Objects[0].Requests.AllowedPaths.Add(TestPdf.GetPagePath(LOADINGFOLDER, string.Empty));
            }

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            var blocked = string.Format(CultureInfo.CurrentCulture, Messages.FileAccessBlocked, header,
                TestPdf.GetPagePath(LOADINGFOLDER, NETWORKIMAGEFILE));
            StringAssert.Contains(TestPdf.GetText(pdf), "NETWORK-HEADER");
            CollectionAssert.AreEqual(TestPaths.ForComparison(allowLoadingFolder ? new string[0] : new[] { blocked }),
                TestPaths.ForComparison(warnings), string.Join(Environment.NewLine, warnings));
        }

        /// <summary>
        /// A header document from a URL inherits the headers of the object, sent also with its main request
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_HeaderDocumentFromUrl_InheritsHeaders()
        {
            // Arrange
            var server    = TestServer.GetInstance();
            var pageUrl   = LOADINGFOLDER + "/page.html?network-page-" + Guid.NewGuid().ToString("N");
            var headerUrl = NETWORKFOLDER + "/" + NETWORKHEADERFILE + "?network-header-" + Guid.NewGuid().ToString("N");
            var document  = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
            document.Objects[0].Header.Html = HtmlSource.FromUrl(server.GetUrl(headerUrl));
            document.Objects[0].Requests.Headers[NETWORKHEADERNAME] = NETWORKHEADERVALUE;

            // Act
            await TestPdf.ConvertAsync(document);

            // Assert
            var requests = server.GetRequests(pageUrl).Concat(server.GetRequests(headerUrl)).ToList();
            Assert.HasCount(2, requests);
            Assert.IsTrue(requests.All(request => request.GetHeader(NETWORKHEADERNAME) == NETWORKHEADERVALUE));
        }

        /// <summary>
        /// The POST fields are sent only with the main request of the object: its header document from a URL is loaded with the
        /// GET method
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_PostWithHeaderDocument_PostsOnlyObject()
        {
            // Arrange
            var server    = TestServer.GetInstance();
            var pageUrl   = LOADINGFOLDER + "/page.html?network-post-" + Guid.NewGuid().ToString("N");
            var headerUrl = NETWORKFOLDER + "/" + NETWORKHEADERFILE + "?network-post-header-" + Guid.NewGuid().ToString("N");
            var document  = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
            document.Objects[0].Header.Html = HtmlSource.FromUrl(server.GetUrl(headerUrl));
            document.Objects[0].Requests.PostFields.Add(PostField.Text("name", "value"));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            StringAssert.Contains(TestPdf.GetText(pdf), "NETWORK-HEADER");
            Assert.AreEqual("POST", server.GetRequests(pageUrl).Single().Method);
            Assert.AreEqual("GET", server.GetRequests(headerUrl).Single().Method);
        }

        /// <summary>
        /// A missing file of the POST fields stops the conversion before the object is requested
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_PostFileMissing_ThrowsLoadFailedBeforeLoading()
        {
            // Arrange
            var server   = TestServer.GetInstance();
            var pageUrl  = LOADINGFOLDER + "/page.html?network-post-missing-" + Guid.NewGuid().ToString("N");
            var path     = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".missing");
            var document = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
            document.Objects[0].Requests.PostFields.Add(PostField.File("upload", path));

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => TestPdf.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.Contains(path, exception.Message);
            Assert.IsEmpty(server.GetRequests(pageUrl));
        }

        /// <summary>
        /// A header document inherits the handling of the errors of the resources of its object: with
        /// <see cref="LoadErrorHandling.Ignore"/> it is printed with the warning of the resource, with
        /// <see cref="LoadErrorHandling.Skip"/> the object is printed without it, with a warning
        /// </summary>
        /// <param name="handling">Handling of the errors of the resources of the object</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(LoadErrorHandling.Ignore)]
        [DataRow(LoadErrorHandling.Skip)]
        public async Task ConvertAsync_HeaderDocumentResourceError_FollowsHandlingOfObject(LoadErrorHandling handling)
        {
            // Arrange
            var server     = TestServer.GetInstance();
            var imageRoute = TestServer.STATUSROUTE + "404?header-" + Guid.NewGuid().ToString("N");
            var converter  = new PdfConverter(TestBrowser.GetHost());
            var warnings   = CollectWarnings(converter);
            var header     = HtmlSource.FromHtml("<p>" + RESOURCEHEADERTEXT + "</p><img src='" + imageRoute + "'>", server.GetUrl(string.Empty));
            var document   = TestPdf.CreateDocument(CreateHtmlSource("NETWORKPAGE"));
            document.Objects[0].Header.Html                = header;
            document.Objects[0].Load.ResourceErrorHandling = handling;

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            var cause    = string.Format(CultureInfo.CurrentCulture, Messages.LoadHttpStatus, 404);
            var expected = handling == LoadErrorHandling.Ignore
                ? string.Format(CultureInfo.CurrentCulture, Messages.ResourceLoadFailed, header, server.GetUrl(imageRoute), cause)
                : string.Format(CultureInfo.CurrentCulture, Messages.LoadErrorSkipped, header,
                    string.Format(CultureInfo.CurrentCulture, Messages.ResourceError, server.GetUrl(imageRoute), cause));
            var text     = TestPdf.GetText(pdf);
            StringAssert.Contains(text, "NETWORKPAGE");
            Assert.AreEqual(handling == LoadErrorHandling.Ignore, text.Contains(RESOURCEHEADERTEXT));
            CollectionAssert.AreEqual(new[] { expected }, warnings.ToArray(), string.Join(Environment.NewLine, warnings));
        }

        /// <summary>
        /// The HTML of a custom style sheet of the table of contents reads the files of the folder of the style sheet: the image
        /// outside it is blocked with a warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_CustomTocStyleSheet_FollowsLocalFileRule()
        {
            // Arrange
            var converter = new PdfConverter(TestBrowser.GetHost());
            var warnings  = CollectWarnings(converter);
            var document  = new PdfDocumentOptions();
            var options   = new TableOfContentsOptions { StyleSheet = TestPdf.GetPagePath(NETWORKFOLDER, NETWORKTOCFILE) };
            document.Objects.Add(PdfObjectOptions.TableOfContents(options));
            document.Objects.Add(PdfObjectOptions.Page(CreateHtmlSource("NETWORKPAGE")));

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert: the table of contents is loaded once for each pass
            var blocked = TestPaths.ForComparison(new[] { string.Format(CultureInfo.CurrentCulture, Messages.FileAccessBlocked,
                Messages.HtmlSourceInMemory, TestPdf.GetPagePath(LOADINGFOLDER, NETWORKIMAGEFILE)) });
            StringAssert.Contains(TestPdf.GetText(pdf), "NETWORK-TOC");
            Assert.IsNotEmpty(warnings);
            Assert.IsTrue(TestPaths.ForComparison(warnings).All(warning => warning == blocked[0]), string.Join(Environment.NewLine, warnings));
        }

        #endregion

        #region Cookies

        /// <summary>
        /// A cookie without domain is sent to the host of the documents, with the requests of the page, of its resources and of
        /// the header document; a cookie of another domain is not sent
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_InitialCookies_SentToDocumentHosts()
        {
            // Arrange
            var server    = TestServer.GetInstance();
            var pageUrl   = LOADINGFOLDER + "/page.html?cookie-page-" + Guid.NewGuid().ToString("N");
            var headerUrl = NETWORKFOLDER + "/" + NETWORKHEADERFILE + "?cookie-header-" + Guid.NewGuid().ToString("N");
            var document  = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
            document.Objects[0].Header.Html = HtmlSource.FromUrl(server.GetUrl(headerUrl));
            document.Network.Cookies.Add(new Cookie("token", "a%20b"));
            document.Network.Cookies.Add(new Cookie("other", "1", "/", ".example.com"));

            // Act
            await TestPdf.ConvertAsync(document);

            // Assert: style sheet, script and image of the page
            var requests = server.GetRequests(pageUrl).Concat(server.GetRequests(headerUrl))
                .Concat(server.GetRequestsFrom(server.GetUrl(pageUrl))).ToList();
            Assert.HasCount(5, requests);
            Assert.IsTrue(requests.All(request => request.GetHeader("Cookie") == "token=a%20b"),
                string.Join(Environment.NewLine, requests.Select(request => request.ToString() + " " + request.GetHeader("Cookie"))));
        }

        /// <summary>
        /// The event gives the initial cookies and the ones set by the server, once for each conversion
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ServerSetsCookie_RaisesCookiesCollected()
        {
            // Arrange
            var server    = TestServer.GetInstance();
            var pageUrl   = TestServer.SETCOOKIEROUTE + "server/s1/" + LOADINGFOLDER + "/page.html?cookie-set-" + Guid.NewGuid().ToString("N");
            var converter = new PdfConverter(TestBrowser.GetHost());
            var collected = new List<IReadOnlyList<Cookie>>();
            var document  = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
            var expires   = DateTime.UtcNow.AddDays(1);
            document.Network.Cookies.Add(new Cookie("initial", "i1") { Expires = expires });
            converter.CookiesCollected += (sender, e) => collected.Add(e.Cookies);

            // Act
            await converter.ConvertAsync(document);

            // Assert
            var cookies = collected.Single().OrderBy(cookie => cookie.Name, StringComparer.Ordinal).ToList();
            var host    = new Uri(server.BaseUrl).Host;
            CollectionAssert.AreEqual(new[] { "initial=i1", "server=s1" }, cookies.Select(cookie => cookie.ToString()).ToList());
            Assert.IsTrue(cookies.All(cookie => cookie.Domain == host && cookie.Path == "/"));
            Assert.IsFalse(cookies[0].HttpOnly);
            Assert.AreEqual(new DateTimeOffset(expires).ToUnixTimeSeconds(),
                new DateTimeOffset(cookies[0].Expires.ToUniversalTime()).ToUnixTimeSeconds());
            Assert.IsTrue(cookies[1].HttpOnly);
            Assert.AreEqual(DateTime.MinValue, cookies[1].Expires);
        }

        /// <summary>
        /// The cookies collected in a conversion, written to a cookie file and read again, are sent by the next conversion
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_CookieFile_RoundTrip()
        {
            // Arrange
            var server     = TestServer.GetInstance();
            var tag        = Guid.NewGuid().ToString("N");
            var firstUrl   = TestServer.SETCOOKIEROUTE + "jar/" + tag + "/" + LOADINGFOLDER + "/page.html?cookie-first-" + tag;
            var secondUrl  = LOADINGFOLDER + "/page.html?cookie-second-" + tag;
            var path       = Path.Combine(Path.GetTempPath(), tag + ".txt");
            var converter  = new PdfConverter(TestBrowser.GetHost());
            var first      = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(firstUrl)));
            var second     = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(secondUrl)));
            converter.CookiesCollected += (sender, e) => CookieFile.Write(path, e.Cookies);

            try
            {
                // Act
                await converter.ConvertAsync(first);

                foreach (var cookie in CookieFile.Read(path))
                {
                    second.Network.Cookies.Add(cookie);
                }

                await TestPdf.ConvertAsync(second);

                // Assert
                Assert.AreEqual("jar=" + tag, server.GetRequests(secondUrl).Single().GetHeader("Cookie"));
            }
            finally
            {
                File.Delete(path);
            }
        }

        #endregion

        #region Proxy

        /// <summary>
        /// The requests of the page and of its resources go through the HTTP or SOCKS5 proxy of the conversion, when the bypass
        /// list contains &lt;-loopback&gt;; SOCKS4 is tested with the HTTPS server
        /// </summary>
        /// <param name="scheme">Scheme of the proxy</param>
        /// <param name="kind">Kind of the requests received by the proxy</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("http", TestProxy.HTTPKIND)]
        [DataRow(ProxyOptions.SOCKS5SCHEME, TestProxy.SOCKS5KIND)]
        public async Task ConvertAsync_Proxy_SendsRequestsThroughProxy(string scheme, string kind)
        {
            using (var proxy = new TestProxy())
            {
                // Arrange
                var server   = TestServer.GetInstance();
                var pageUrl  = LOADINGFOLDER + "/page.html?proxy-" + Guid.NewGuid().ToString("N");
                var document = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
                document.Network.Proxy = new ProxyOptions { Server = proxy.GetServer(scheme) };
                document.Network.Proxy.BypassList.Add(LOOPBACKRULE);

                // Act
                var pdf = await TestPdf.ConvertAsync(document);

                // Assert: the HTTP proxy receives each request, the SOCKS proxies only the connections to the server
                var requests = proxy.Requests;
                StringAssert.Contains(TestPdf.GetText(pdf), "LOADING-PAGE");
                Assert.HasCount(1, server.GetRequests(pageUrl));
                Assert.IsNotEmpty(requests);
                Assert.IsTrue(requests.All(request => request.Kind == kind), string.Join(Environment.NewLine, requests));

                if (kind == TestProxy.HTTPKIND)
                {
                    Assert.IsTrue(requests.Any(request => request.Target == server.GetUrl(pageUrl)), string.Join(Environment.NewLine, requests));
                }
                else
                {
                    var port = ":" + new Uri(server.BaseUrl).Port;
                    Assert.IsTrue(requests.All(request => request.Target.EndsWith(port, StringComparison.Ordinal)),
                        string.Join(Environment.NewLine, requests));
                }
            }
        }

        /// <summary>
        /// An https page goes through an HTTP proxy with a CONNECT tunnel, and through the SOCKS proxies
        /// </summary>
        /// <remarks>
        /// With SOCKS4 Chromium resolves the host and sends an IPv4 address: the HTTPS server listens on 127.0.0.1, while on
        /// Linux the HTTP server registered for localhost listens only on ::1.
        /// </remarks>
        /// <param name="scheme">Scheme of the proxy</param>
        /// <param name="kind">Kind of the requests received by the proxy</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("http", TestProxy.CONNECTKIND)]
        [DataRow(ProxyOptions.SOCKS5SCHEME, TestProxy.SOCKS5KIND)]
        [DataRow(ProxyOptions.SOCKS4SCHEME, TestProxy.SOCKS4KIND)]
        public async Task ConvertAsync_HttpsThroughProxy_UsesTunnel(string scheme, string kind)
        {
            using (var proxy = new TestProxy())
            {
                // Arrange
                var server   = TestHttpsServer.GetInstance();
                var pageUrl  = LOADINGFOLDER + "/page.html?proxy-https-" + Guid.NewGuid().ToString("N");
                var document = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
                document.Network.IgnoreCertificateErrors = true;
                document.Network.Proxy = new ProxyOptions { Server = proxy.GetServer(scheme) };
                document.Network.Proxy.BypassList.Add(LOOPBACKRULE);

                // Act
                var pdf = await TestPdf.ConvertAsync(document);

                // Assert: SOCKS4 receives the address instead of the host name
                var requests = proxy.Requests;
                var port     = ":" + new Uri(server.BaseUrl).Port;
                StringAssert.Contains(TestPdf.GetText(pdf), "LOADING-PAGE");
                Assert.AreEqual(1, server.CountRequests(pageUrl));
                Assert.IsNotEmpty(requests);
                Assert.IsTrue(requests.All(request => request.Kind == kind && request.Target.EndsWith(port, StringComparison.Ordinal)),
                    string.Join(Environment.NewLine, requests));
            }
        }

        /// <summary>
        /// The proxy is not used for localhost without the rule &lt;-loopback&gt;, nor for a host of the bypass list
        /// </summary>
        /// <param name="rules">Rules of the bypass list, separated by spaces; empty for none</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("")]
        [DataRow(LOOPBACKRULE + " localhost")]
        public async Task ConvertAsync_ProxyBypassed_ReachesServerDirectly(string rules)
        {
            using (var proxy = new TestProxy())
            {
                // Arrange
                var server   = TestServer.GetInstance();
                var pageUrl  = LOADINGFOLDER + "/page.html?proxy-bypass-" + Guid.NewGuid().ToString("N");
                var document = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
                document.Network.Proxy = new ProxyOptions { Server = proxy.GetServer("http") };

                foreach (var rule in rules.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    document.Network.Proxy.BypassList.Add(rule);
                }

                // Act
                var pdf = await TestPdf.ConvertAsync(document);

                // Assert
                StringAssert.Contains(TestPdf.GetText(pdf), "LOADING-PAGE");
                Assert.HasCount(1, server.GetRequests(pageUrl));
                Assert.IsEmpty(proxy.Requests, string.Join(Environment.NewLine, proxy.Requests));
            }
        }

        /// <summary>
        /// A direct connection reaches the server without proxy
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_DirectProxy_ReachesServer()
        {
            // Arrange
            var server   = TestServer.GetInstance();
            var pageUrl  = LOADINGFOLDER + "/page.html?proxy-direct-" + Guid.NewGuid().ToString("N");
            var document = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
            document.Network.Proxy = ProxyOptions.Direct;

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert
            StringAssert.Contains(TestPdf.GetText(pdf), "LOADING-PAGE");
            Assert.HasCount(1, server.GetRequests(pageUrl));
        }

        /// <summary>
        /// The proxy receives its own credentials, for the requests and the tunnels, and the server receives the credentials of
        /// the site: neither receives the credentials of the other
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_ProxyAndSiteCredentials_GivesEachItsOwn()
        {
            using (var proxy = new TestProxy(PROXYUSERNAME, PROXYPASSWORD))
            {
                // Arrange
                var server   = TestServer.GetInstance();
                var https    = TestHttpsServer.GetInstance();
                var tag      = Guid.NewGuid().ToString("N");
                var pageUrl  = TestServer.AUTHROUTE + "site/secret/" + LOADINGFOLDER + "/page.html?proxy-credentials-" + tag;
                var httpsUrl = LOADINGFOLDER + "/page.html?proxy-credentials-" + tag;
                var document = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
                document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl(https.GetUrl(httpsUrl))));
                document.Objects[0].Requests.UserName = "site";
                document.Objects[0].Requests.Password = "secret";
                document.Network.IgnoreCertificateErrors = true;
                document.Network.Proxy = new ProxyOptions
                {
                    Server   = proxy.GetServer("http"),
                    UserName = PROXYUSERNAME,
                    Password = PROXYPASSWORD,
                };
                document.Network.Proxy.BypassList.Add(LOOPBACKRULE);

                // Act
                var pdf = await TestPdf.ConvertAsync(document);

                // Assert: the first request of each connection receives the challenge
                var requests       = proxy.Requests;
                var authorizations = requests.Select(request => request.Authorization).Where(value => value != null).Distinct().ToList();
                var pageRequests   = server.GetRequests(pageUrl);
                StringAssert.Contains(TestPdf.GetText(pdf), "LOADING-PAGE");
                Assert.AreEqual(1, https.CountRequests(httpsUrl));
                CollectionAssert.AreEqual(new[] { GetBasicAuthorization(PROXYUSERNAME, PROXYPASSWORD) }, authorizations);
                Assert.IsTrue(requests.Any(request => request.Kind == TestProxy.CONNECTKIND && request.Authorization != null));
                Assert.AreEqual(GetBasicAuthorization("site", "secret"), pageRequests.Last().GetHeader("Authorization"));
                Assert.IsTrue(pageRequests.All(request => request.GetHeader("Authorization") != authorizations[0]));
            }
        }

        /// <summary>
        /// With wrong credentials, or without credentials, the proxy answers with the status 407: a load error of the page
        /// </summary>
        /// <param name="password">Password given to the proxy; null for no credentials</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("wrong")]
        [DataRow(null)]
        public async Task ConvertAsync_WrongProxyCredentials_ThrowsLoadFailed(string? password)
        {
            using (var proxy = new TestProxy(PROXYUSERNAME, PROXYPASSWORD))
            {
                // Arrange
                var source   = HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(LOADINGFOLDER + "/page.html?proxy-wrong-" + Guid.NewGuid().ToString("N")));
                var document = TestPdf.CreateDocument(source);
                document.Network.Proxy = new ProxyOptions
                {
                    Server   = proxy.GetServer("http"),
                    UserName = password != null ? PROXYUSERNAME : null,
                    Password = password,
                };
                document.Network.Proxy.BypassList.Add(LOOPBACKRULE);

                // Act
                var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => TestPdf.ConvertAsync(document));

                // Assert: with credentials the proxy receives them once, without loops
                var expected = string.Format(CultureInfo.CurrentCulture, Messages.LoadFailed, source,
                    string.Format(CultureInfo.CurrentCulture, Messages.LoadHttpStatus, 407));
                Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
                Assert.AreEqual(expected, exception.Message);
                Assert.HasCount(password != null ? 2 : 1, proxy.Requests, string.Join(Environment.NewLine, proxy.Requests));
            }
        }

        #endregion

        #region Certificates

        /// <summary>
        /// A page with a self-signed certificate is a load error by default
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_SelfSignedCertificate_ThrowsLoadFailed()
        {
            // Arrange
            var server   = TestHttpsServer.GetInstance();
            var pageUrl  = LOADINGFOLDER + "/page.html?certificate-" + Guid.NewGuid().ToString("N");
            var document = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => TestPdf.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            StringAssert.Contains(exception.Message, CERTIFICATEERROR);
            Assert.AreEqual(0, server.CountRequests(pageUrl));
        }

        /// <summary>
        /// The image and the frame with a self-signed certificate are errors of the resources by default, and are loaded when
        /// the certificate errors are ignored
        /// </summary>
        /// <param name="ignore">The certificate errors are ignored</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task ConvertAsync_ResourcesWithSelfSignedCertificate_FollowIgnoreCertificateErrors(bool ignore)
        {
            // Arrange
            var server    = TestServer.GetInstance();
            var https     = TestHttpsServer.GetInstance();
            var tag       = "certificate-resources-" + Guid.NewGuid().ToString("N");
            var pageUrl   = NETWORKFOLDER + "/certificate.html?base=" + Uri.EscapeDataString(https.BaseUrl) + "&tag=" + tag;
            var converter = new PdfConverter(TestBrowser.GetHost());
            var warnings  = CollectWarnings(converter);
            var document  = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(pageUrl)));
            document.Network.IgnoreCertificateErrors = ignore;

            // Act
            var pdf = await converter.ConvertAsync(document);

            // Assert
            var loaded = ignore ? 1 : 0;
            StringAssert.Contains(TestPdf.GetText(pdf), "CERTIFICATE-PAGE");
            Assert.AreEqual(loaded, https.CountRequests(LOADINGFOLDER + "/image.svg?" + tag));
            Assert.AreEqual(loaded, https.CountRequests(LOADINGFOLDER + "/page.html?" + tag));
            Assert.HasCount(ignore ? 0 : 2, warnings, string.Join(Environment.NewLine, warnings));
            Assert.IsTrue(warnings.All(warning => warning.Contains(CERTIFICATEERROR)), string.Join(Environment.NewLine, warnings));
        }

        /// <summary>
        /// The option applies only to the tabs of its conversion: a conversion at the same time on the same browser, without
        /// the option, still rejects the certificate
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task ConvertAsync_IgnoreCertificateErrors_DoesNotAffectOtherConversion()
        {
            // Arrange
            var server          = TestHttpsServer.GetInstance();
            var tag             = Guid.NewGuid().ToString("N");
            var ignoredDocument = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(LOADINGFOLDER + "/page.html?certificate-ignored-" + tag)));
            var checkedDocument = TestPdf.CreateDocument(HtmlSource.FromUrl(server.GetUrl(LOADINGFOLDER + "/page.html?certificate-checked-" + tag)));
            ignoredDocument.Network.IgnoreCertificateErrors = true;

            // The delay keeps the two conversions open at the same time
            ignoredDocument.Objects[0].Load.JavaScriptDelay = TimeSpan.FromMilliseconds(CONCURRENTDELAYMILLISECONDS);

            // Act
            var ignoredTask = TestPdf.ConvertAsync(ignoredDocument);
            var checkedTask = Assert.ThrowsExactlyAsync<ConversionException>(() => TestPdf.ConvertAsync(checkedDocument));
            await Task.WhenAll(ignoredTask, checkedTask);

            // Assert
            StringAssert.Contains(TestPdf.GetText(ignoredTask.Result), "LOADING-PAGE");
            StringAssert.Contains(checkedTask.Result.Message, CERTIFICATEERROR);
        }

        #endregion

        #region Local network

        /// <summary>
        /// The HTML in memory without base location has a public origin: its image on the loopback address is blocked by
        /// Chromium, with a warning, unless the browser allows the access to the local network
        /// </summary>
        /// <param name="allow">The browser allows the access to the local network</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task ConvertAsync_LoopbackResourceOfPublicOrigin_FollowsAllowLocalNetworkAccess(bool allow)
        {
            // Arrange
            var server   = TestServer.GetInstance();
            var imageUrl = LOADINGFOLDER + "/image.svg?local-network-" + Guid.NewGuid().ToString("N");
            var source   = HtmlSource.FromHtml("<p>LOCAL-NETWORK</p><img src='" + server.GetUrl(imageUrl) + "'>");
            var document = TestPdf.CreateDocument(source);
            var host     = allow
                ? await BrowserHost.LaunchAsync(new BrowserOptions { AllowLocalNetworkAccess = true }, TestBrowser.GetCandidate(),
                    CancellationToken.None)
                : TestBrowser.GetHost();

            try
            {
                var converter = new PdfConverter(host);
                var warnings  = CollectWarnings(converter);

                // Act
                var pdf = await converter.ConvertAsync(document);

                // Assert
                StringAssert.Contains(TestPdf.GetText(pdf), "LOCAL-NETWORK");
                Assert.HasCount(allow ? 1 : 0, server.GetRequests(imageUrl));
                Assert.HasCount(allow ? 0 : 1, warnings, string.Join(Environment.NewLine, warnings));
                Assert.IsTrue(warnings.All(warning => warning.Contains(server.GetUrl(imageUrl))), string.Join(Environment.NewLine, warnings));
            }
            finally
            {
                if (allow)
                {
                    await host.DisposeAsync();
                }
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Returns the value of an Authorization header with basic authentication
        /// </summary>
        /// <param name="userName">User name</param>
        /// <param name="password">Password</param>
        /// <returns>Basic followed by the credentials in Base64</returns>
        private static string GetBasicAuthorization(string userName, string password)
            => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(userName + ":" + password));

        #endregion

        #endregion
    }
}
