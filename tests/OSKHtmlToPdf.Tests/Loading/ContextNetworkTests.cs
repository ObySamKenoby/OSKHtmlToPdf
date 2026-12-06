using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;
using Cookie = System.Net.Cookie;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Loading
{
    /// <summary>
    /// Tests on the network settings of the browser context: hosts of the documents, conversion of the initial cookies and of
    /// the cookies read from the context
    /// </summary>
    [TestClass]
    public class ContextNetworkTests
    {
        #region Methods

        #region Proxy

        /// <summary>
        /// Without proxy options the context keeps the settings of the browser; a direct connection is the proxy direct://
        /// </summary>
        [TestMethod]
        public void CreateContextOptions_NoProxyAndDirect_ReturnsSettings()
        {
            // Act
            var system = ContextNetwork.CreateContextOptions(null);
            var direct = ContextNetwork.CreateContextOptions(ProxyOptions.Direct);

            // Assert
            Assert.IsNull(system);
            Assert.AreEqual("direct://", direct!.ProxyServer);
            Assert.IsEmpty(direct.ProxyBypassList);
        }

        /// <summary>
        /// The server is given as scheme://host[:port], without the default port of the scheme, with the rules of the bypass list
        /// </summary>
        /// <param name="server">URI of the proxy</param>
        /// <param name="expected">Proxy server of Chromium</param>
        [TestMethod]
        [DataRow("http://proxy.example.com:8080", "http://proxy.example.com:8080")]
        [DataRow("http://proxy.example.com:80/", "http://proxy.example.com")]
        [DataRow("https://Proxy.Example.com", "https://proxy.example.com")]
        [DataRow("socks5://proxy.example.com", "socks5://proxy.example.com")]
        [DataRow("socks4://127.0.0.1:1080", "socks4://127.0.0.1:1080")]
        [DataRow("http://[::1]:3128", "http://[::1]:3128")]
        public void CreateContextOptions_Server_ReturnsServerAndBypassList(string server, string expected)
        {
            // Arrange
            var proxy = new ProxyOptions { Server = new Uri(server) };
            proxy.BypassList.Add("*.example.com");
            proxy.BypassList.Add("<-loopback>");

            // Act
            var options = ContextNetwork.CreateContextOptions(proxy);

            // Assert
            Assert.AreEqual(expected, options!.ProxyServer);
            CollectionAssert.AreEqual(new[] { "*.example.com", "<-loopback>" }, options.ProxyBypassList.ToList());
        }

        #endregion

        #region Hosts of the documents

        /// <summary>
        /// The hosts come from the URLs of the objects and of the documents of their headers and footers and from the http base
        /// locations of the HTML given as text, without repetitions and in lower case; files, file base locations and tables of
        /// contents have no host
        /// </summary>
        [TestMethod]
        public void GetDocumentHosts_Document_ReturnsWebHosts()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var page     = PdfObjectOptions.Page(HtmlSource.FromUrl("http://Pages.Example.com/page.html"));
            page.Header.Html = HtmlSource.FromUrl("https://headers.example.com:8443/header.html");
            page.Footer.Html = HtmlSource.FromHtml("<p>footer</p>", "http://pages.example.com/other/");
            document.Objects.Add(page);
            document.Objects.Add(PdfObjectOptions.TableOfContents());
            document.Objects.Add(PdfObjectOptions.Cover(HtmlSource.FromHtml("<p>cover</p>", "https://base.example.com/")));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromFile("page.html")));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>text</p>")));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>text</p>", AppContext.BaseDirectory)));

            // Act
            var hosts = ContextNetwork.GetDocumentHosts(document);

            // Assert
            CollectionAssert.AreEqual(new[] { "pages.example.com", "headers.example.com", "base.example.com" }, hosts.ToList());
        }

        /// <summary>
        /// An IDN host is given in ASCII, an IPv6 address with the square brackets
        /// </summary>
        [TestMethod]
        public void GetDocumentHosts_IdnAndIPv6_ReturnsCookieDomains()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl("http://città.example/page.html")));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl("http://[::1]:8080/page.html")));

            // Act
            var hosts = ContextNetwork.GetDocumentHosts(document);

            // Assert
            CollectionAssert.AreEqual(new[] { new IdnMapping().GetAscii("città.example"), "[::1]" }, hosts.ToList());
            StringAssert.StartsWith(hosts[0], "xn--");
        }

        #endregion

        #region Initial cookies

        /// <summary>
        /// A cookie with a domain is set once with its domain, a cookie without domain once for each host
        /// </summary>
        [TestMethod]
        public void CreateCookieData_WithAndWithoutDomain_SetsDomains()
        {
            // Arrange
            var cookies = new[]
            {
                new Cookie("domain", "1", "/", ".example.com"),
                new Cookie("host", "2"),
            };

            // Act
            var data = ContextNetwork.CreateCookieData(cookies, new[] { "a.example.com", "localhost" });

            // Assert
            CollectionAssert.AreEqual(new[] { "domain|.example.com", "host|a.example.com", "host|localhost" },
                data.Select(cookie => cookie.Name + "|" + cookie.Domain).ToList());
        }

        /// <summary>
        /// Without hosts a cookie without domain is not set
        /// </summary>
        [TestMethod]
        public void CreateCookieData_NoHosts_LeavesOutCookieWithoutDomain()
        {
            // Act
            var data = ContextNetwork.CreateCookieData(new[] { new Cookie("host", "1") }, Array.Empty<string>());

            // Assert
            Assert.IsEmpty(data);
        }

        /// <summary>
        /// Value, path, flags and expiry are kept; an empty path is the root path and a cookie without expiry is a session
        /// cookie
        /// </summary>
        [TestMethod]
        public void CreateCookieData_Fields_ConvertsValues()
        {
            // Arrange
            var expires    = new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            var persistent = new Cookie("persistent", "a%20b", "/docs", "example.com") { Secure = true, HttpOnly = true, Expires = expires };
            var session    = new Cookie("session", "c") { Domain = "example.com" };

            // Act
            var data = ContextNetwork.CreateCookieData(new[] { persistent, session }, Array.Empty<string>());

            // Assert
            Assert.AreEqual("a%20b", data[0].Value);
            Assert.AreEqual("/docs", data[0].Path);
            Assert.IsTrue(data[0].Secure);
            Assert.IsTrue(data[0].HttpOnly);
            Assert.AreEqual(new DateTimeOffset(expires).ToUnixTimeSeconds(), data[0].Expires);
            Assert.AreEqual("/", data[1].Path);
            Assert.IsFalse(data[1].Secure);
            Assert.IsFalse(data[1].HttpOnly);
            Assert.IsNull(data[1].Expires);
        }

        #endregion

        #region Collected cookies

        /// <summary>
        /// The cookies of the context keep domain, path, flags and expiry; a session cookie has no expiry
        /// </summary>
        [TestMethod]
        public void ToCookies_ContextCookies_ConvertsValues()
        {
            // Arrange
            var expires  = new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            var warnings = new List<string>();
            var cookies  = new[]
            {
                new CookieParam
                {
                    Name     = "persistent",
                    Value    = "a,b",
                    Domain   = ".example.com",
                    Path     = "/docs",
                    Secure   = true,
                    HttpOnly = true,
                    Session  = false,
                    Expires  = new DateTimeOffset(expires).ToUnixTimeSeconds(),
                },
                new CookieParam { Name = "session", Value = "c", Domain = "localhost", Path = "/", Session = true, Expires = -1 },
            };

            // Act
            var result = ContextNetwork.ToCookies(cookies, (level, message) => warnings.Add(message));

            // Assert
            Assert.HasCount(2, result);
            Assert.AreEqual("a,b", result[0].Value);
            Assert.AreEqual(".example.com", result[0].Domain);
            Assert.AreEqual("/docs", result[0].Path);
            Assert.IsTrue(result[0].Secure);
            Assert.IsTrue(result[0].HttpOnly);
            Assert.AreEqual(expires, result[0].Expires.ToUniversalTime());
            Assert.AreEqual("localhost", result[1].Domain);
            Assert.IsFalse(result[1].HttpOnly);
            Assert.AreEqual(DateTime.MinValue, result[1].Expires);
            Assert.IsEmpty(warnings);
        }

        /// <summary>
        /// A cookie whose name System.Net.Cookie rejects is left out with a warning, and the other cookies are converted
        /// </summary>
        [TestMethod]
        public void ToCookies_NameNotAccepted_LeavesOutWithWarning()
        {
            // Arrange
            var warnings = new List<(MessageLevel Level, string Message)>();
            var cookies  = new[]
            {
                new CookieParam { Name = "a,b", Value = "1", Domain = "localhost", Path = "/", Session = true },
                new CookieParam { Name = "valid", Value = "2", Domain = "localhost", Path = "/", Session = true },
            };

            // Act
            var result = ContextNetwork.ToCookies(cookies, (level, message) => warnings.Add((level, message)));

            // Assert
            Assert.AreEqual("valid", result.Single().Name);
            Assert.AreEqual(MessageLevel.Warning, warnings.Single().Level);
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.CookieNotCollected, "a,b", "localhost"),
                warnings.Single().Message);
        }

        #endregion

        #endregion
    }
}
