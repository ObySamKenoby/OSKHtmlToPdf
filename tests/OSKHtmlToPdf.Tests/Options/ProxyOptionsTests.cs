using System;
using System.Globalization;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the proxy options: direct connection and validation of server, exceptions and credentials
    /// </summary>
    [TestClass]
    public class ProxyOptionsTests
    {
        #region Methods

        /// <summary>
        /// The direct connection has no server, no exceptions and no credentials, and is a new instance at every access
        /// </summary>
        [TestMethod]
        public void Direct_Access_IsNewDirectConnection()
        {
            // Act
            var first  = ProxyOptions.Direct;
            var second = ProxyOptions.Direct;

            // Assert
            Assert.IsNull(first.Server);
            Assert.IsEmpty(first.BypassList);
            Assert.IsNull(first.UserName);
            Assert.IsNull(first.Password);
            Assert.AreNotSame(first, second);
        }

        /// <summary>
        /// Servers with the allowed schemes, with and without port, are accepted
        /// </summary>
        [TestMethod]
        [DataRow("http://proxy.example.com")]
        [DataRow("http://proxy.example.com:8080/")]
        [DataRow("https://proxy.example.com:8443")]
        [DataRow("socks4://127.0.0.1:1080")]
        [DataRow("socks5://proxy.example.com")]
        [DataRow("socks5://[::1]:1080")]
        public void Validate_ValidServer_DoesNotThrow(string server)
        {
            // Arrange
            var options = new ProxyOptions { Server = new Uri(server) };

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// Servers with another scheme, credentials, path, query, fragment or port 0, and relative URIs, are rejected
        /// </summary>
        [TestMethod]
        [DataRow("ftp://proxy.example.com")]
        [DataRow("socks://proxy.example.com")]
        [DataRow("http://user:secret@proxy.example.com")]
        [DataRow("http://proxy.example.com/path")]
        [DataRow("http://proxy.example.com/?query")]
        [DataRow("http://proxy.example.com/#fragment")]
        [DataRow("http://proxy.example.com:0")]
        [DataRow("proxy.example.com")]
        public void Validate_InvalidServer_ThrowsArgumentException(string server)
        {
            // Arrange
            var uri     = new Uri(server, UriKind.RelativeOrAbsolute);
            var options = new ProxyOptions { Server = uri };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionProxyServerInvalid, uri), exception.Message);
        }

        /// <summary>
        /// The rules of the exceptions in the syntax of Chromium are accepted
        /// </summary>
        [TestMethod]
        public void Validate_ValidBypassRules_DoesNotThrow()
        {
            // Arrange
            var options = new ProxyOptions { Server = new Uri("http://proxy.example.com:8080") };
            options.BypassList.Add("*.example.com");
            options.BypassList.Add("intranet:8080");
            options.BypassList.Add("<local>");
            options.BypassList.Add("<-loopback>");

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// Empty rules and rules with spaces or separators are rejected
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow(null)]
        [DataRow("a.com b.com")]
        [DataRow("a.com,b.com")]
        [DataRow("a.com;b.com")]
        public void Validate_InvalidBypassRule_ThrowsArgumentException(string? rule)
        {
            // Arrange
            var options = new ProxyOptions();
            options.BypassList.Add(rule!);

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionProxyBypassInvalid, rule), exception.Message);
        }

        /// <summary>
        /// A password without a user name is rejected, with the full name of the option
        /// </summary>
        [TestMethod]
        public void Validate_PasswordWithoutUserName_ThrowsArgumentException()
        {
            // Arrange
            var options = new ProxyOptions { Server = new Uri("http://proxy.example.com"), Password = "secret" };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionPasswordWithoutUserName, "Network.Proxy.Password"),
                            exception.Message);
        }

        /// <summary>
        /// The credentials are rejected with a SOCKS proxy, which Chromium cannot authenticate
        /// </summary>
        /// <param name="server">URI of the proxy</param>
        [TestMethod]
        [DataRow("socks4://proxy.example.com:1080")]
        [DataRow("socks5://proxy.example.com")]
        public void Validate_SocksWithCredentials_ThrowsArgumentException(string server)
        {
            // Arrange
            var uri     = new Uri(server);
            var options = new ProxyOptions { Server = uri, UserName = "user", Password = "secret" };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionProxyCredentialsNotSupported, uri), exception.Message);
        }

        /// <summary>
        /// The credentials are accepted with an http or https proxy, also without password
        /// </summary>
        /// <param name="server">URI of the proxy</param>
        /// <param name="password">Password; null for none</param>
        [TestMethod]
        [DataRow("http://proxy.example.com:3128", "secret")]
        [DataRow("https://proxy.example.com", null)]
        public void Validate_HttpWithCredentials_DoesNotThrow(string server, string? password)
        {
            // Arrange
            var options = new ProxyOptions { Server = new Uri(server), UserName = "user", Password = password };

            // Act and assert
            options.Validate();
        }

        #endregion
    }
}
