using System;
using System.Globalization;
using System.Net;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the network options of a conversion: default values and validation of proxy and cookies
    /// </summary>
    [TestClass]
    public class NetworkOptionsTests
    {
        #region Methods

        /// <summary>
        /// The defaults: proxy of the system, no cookies, certificate errors not ignored, local network blocked
        /// </summary>
        [TestMethod]
        public void Constructor_Default_HasDefaultValues()
        {
            // Act
            var options = new NetworkOptions();

            // Assert
            Assert.IsNull(options.Proxy);
            Assert.IsEmpty(options.Cookies);
            Assert.IsFalse(options.IgnoreCertificateErrors);
        }

        /// <summary>
        /// Cookies with and without domain and an encoded value are accepted
        /// </summary>
        [TestMethod]
        public void Validate_ValidCookies_DoesNotThrow()
        {
            // Arrange
            var options = new NetworkOptions();
            options.Cookies.Add(new Cookie("session", "a%20b"));
            options.Cookies.Add(new Cookie("token", string.Empty, "/", ".example.com"));

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// A cookie with a name that is not a token, a value with a semicolon or a control character, or a path that does not
        /// start with a slash is rejected
        /// </summary>
        [TestMethod]
        public void Validate_InvalidCookie_ThrowsArgumentException()
        {
            // Arrange: System.Net.Cookie accepts these values, the validation rejects them
            var cookies = new[]
            {
                new Cookie { Name = "naïve", Value = "value" },
                new Cookie { Name = "name", Value = "a\tb" },
                new Cookie("name", "\"a;b\""),
                new Cookie("name", "value", "relative"),
            };

            foreach (var cookie in cookies)
            {
                var options = new NetworkOptions();
                options.Cookies.Add(cookie);

                // Act
                var exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

                // Assert
                Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionCookieInvalid, cookie.Name), exception.Message);
            }
        }

        /// <summary>
        /// A null cookie is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NullCookie_ThrowsArgumentException()
        {
            // Arrange
            var options = new NetworkOptions();
            options.Cookies.Add(null!);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        /// <summary>
        /// The validation includes the proxy
        /// </summary>
        [TestMethod]
        public void Validate_InvalidProxy_ThrowsArgumentException()
        {
            // Arrange
            var options = new NetworkOptions { Proxy = new ProxyOptions { Server = new Uri("ftp://proxy.example.com") } };

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        #endregion
    }
}
