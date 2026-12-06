using System;
using System.Globalization;
using System.IO;
using System.Net;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the cookie file in the Netscape format: reading, writing, HttpOnly and session cookies, lines not valid, file
    /// missing
    /// </summary>
    [TestClass]
    public class CookieFileTests
    {
        #region Constants

        /// <summary>
        /// Name of the file in the messages
        /// </summary>
        private const string FILENAME = "cookies.txt";

        /// <summary>
        /// Expiry of the test cookies, in seconds since 1/1/1970 UTC: 1/1/2030 00:00:00 UTC
        /// </summary>
        private const long EXPIRES = 1893456000;

        #endregion

        #region Methods

        /// <summary>
        /// A file written by curl, with comments, a domain cookie, an HttpOnly host cookie and a session cookie, and with the
        /// line separators of Windows, is read in order with all the fields
        /// </summary>
        [TestMethod]
        public void Parse_CurlFile_ReadsAllCookies()
        {
            // Arrange
            var text = "# Netscape HTTP Cookie File\r\n"
                       + "# A comment\r\n"
                       + "\r\n"
                       + ".example.com\tTRUE\t/\tFALSE\t1893456000\tdomain\tvalue1\r\n"
                       + "#HttpOnly_www.example.com\tFALSE\t/app\tTRUE\t1893456000\thost\tvalue2\r\n"
                       + "localhost\tFALSE\t/\tFALSE\t0\tsession\t\r\n";

            // Act
            var cookies = CookieFile.Parse(text, FILENAME);

            // Assert
            Assert.HasCount(3, cookies);

            Assert.AreEqual(".example.com", cookies[0].Domain);
            Assert.AreEqual("/", cookies[0].Path);
            Assert.AreEqual("domain", cookies[0].Name);
            Assert.AreEqual("value1", cookies[0].Value);
            Assert.IsFalse(cookies[0].Secure);
            Assert.IsFalse(cookies[0].HttpOnly);
            Assert.AreEqual(new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc), cookies[0].Expires.ToUniversalTime());

            Assert.AreEqual("www.example.com", cookies[1].Domain);
            Assert.AreEqual("/app", cookies[1].Path);
            Assert.IsTrue(cookies[1].Secure);
            Assert.IsTrue(cookies[1].HttpOnly);

            Assert.AreEqual("localhost", cookies[2].Domain);
            Assert.AreEqual(string.Empty, cookies[2].Value);
            Assert.AreEqual(DateTime.MinValue, cookies[2].Expires);
        }

        /// <summary>
        /// The flag of the subdomains decides the initial dot of the domain; a line without the separator of an empty value
        /// is accepted
        /// </summary>
        [TestMethod]
        public void Parse_SubdomainFlag_SetsInitialDot()
        {
            // Arrange
            var text = "example.com\ttrue\t/\tfalse\t0\ta\t1\n"
                       + ".example.org\tFALSE\t\tFALSE\t0\tb";

            // Act
            var cookies = CookieFile.Parse(text, FILENAME);

            // Assert
            Assert.AreEqual(".example.com", cookies[0].Domain);
            Assert.AreEqual("example.org", cookies[1].Domain);
            Assert.AreEqual("/", cookies[1].Path);
            Assert.AreEqual(string.Empty, cookies[1].Value);
        }

        /// <summary>
        /// A line not valid is rejected with its number and the name of the file
        /// </summary>
        [TestMethod]
        [DataRow("example.com\tFALSE\t/\tFALSE\t0")]
        [DataRow("example.com\tMAYBE\t/\tFALSE\t0\tname\tvalue")]
        [DataRow("example.com\tFALSE\t/\tNO\t0\tname\tvalue")]
        [DataRow("example.com\tFALSE\t/\tFALSE\tnever\tname\tvalue")]
        [DataRow("\tFALSE\t/\tFALSE\t0\tname\tvalue")]
        [DataRow("example.com\tFALSE\t/\tFALSE\t0\t\tvalue")]
        [DataRow("example.com\tFALSE\t/\tFALSE\t0\tname\tvalue\textra")]
        [DataRow("example.com\tFALSE\t/\tFALSE\t99999999999999\tname\tvalue")]
        public void Parse_InvalidLine_ThrowsFormatException(string line)
        {
            // Arrange
            var text = "# Netscape HTTP Cookie File\n" + line + "\n";

            // Act
            var exception = Assert.ThrowsExactly<FormatException>(() => CookieFile.Parse(text, FILENAME));

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.CookieFileLineInvalid, 2, FILENAME), exception.Message);
        }

        /// <summary>
        /// The cookies are written with the header line, the HttpOnly prefix, the flags and the expiry, and read back equal
        /// </summary>
        [TestMethod]
        public void Format_Cookies_WritesNetscapeLinesThatParseBack()
        {
            // Arrange
            var domain = new Cookie("domain", "value1", "/", ".example.com")
            {
                Expires = DateTimeOffset.FromUnixTimeSeconds(EXPIRES).UtcDateTime,
            };
            var host   = new Cookie("host", "value2", "/app", "www.example.com") { Secure = true, HttpOnly = true };

            // Act
            var text    = CookieFile.Format(new[] { domain, host });
            var cookies = CookieFile.Parse(text, FILENAME);

            // Assert
            Assert.AreEqual("# Netscape HTTP Cookie File\n\n"
                            + ".example.com\tTRUE\t/\tFALSE\t1893456000\tdomain\tvalue1\n"
                            + "#HttpOnly_www.example.com\tFALSE\t/app\tTRUE\t0\thost\tvalue2\n",
                            text);
            Assert.HasCount(2, cookies);
            Assert.AreEqual(domain.Expires.ToUniversalTime(), cookies[0].Expires.ToUniversalTime());
            Assert.IsTrue(cookies[1].HttpOnly);
            Assert.IsTrue(cookies[1].Secure);
        }

        /// <summary>
        /// A cookie without domain, with a tab or a line break, or null, cannot be written
        /// </summary>
        [TestMethod]
        public void Format_InvalidCookie_ThrowsArgumentException()
        {
            // Arrange
            var cookies = new[]
            {
                new Cookie("name", "value"),
                new Cookie("name", "value", "/a\tb", "example.com"),
                null!,
            };

            foreach (var cookie in cookies)
            {
                // Act and assert
                Assert.ThrowsExactly<ArgumentException>(() => CookieFile.Format(new[] { cookie }));
            }
        }

        /// <summary>
        /// A missing file is read as an empty list
        /// </summary>
        [TestMethod]
        public void Read_MissingFile_ReturnsEmptyList()
        {
            // Arrange
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".txt");

            // Act
            var cookies = CookieFile.Read(path);

            // Assert
            Assert.IsEmpty(cookies);
        }

        /// <summary>
        /// A file written is read back with the same cookies, and replaced at the next writing
        /// </summary>
        [TestMethod]
        public void WriteAndRead_File_RoundTrip()
        {
            // Arrange
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".txt");

            try
            {
                CookieFile.Write(path, new[] { new Cookie("old", "1", "/", "example.com") });

                // Act
                CookieFile.Write(path, new[] { new Cookie("session", "a%20b", "/", "localhost") });
                var cookies = CookieFile.Read(path);

                // Assert
                Assert.HasCount(1, cookies);
                Assert.AreEqual("session", cookies[0].Name);
                Assert.AreEqual("a%20b", cookies[0].Value);
                Assert.AreEqual("localhost", cookies[0].Domain);
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// Null arguments are rejected
        /// </summary>
        [TestMethod]
        public void ReadAndWrite_NullArguments_ThrowArgumentNullException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentNullException>(() => CookieFile.Read(null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => CookieFile.Write(null!, new Cookie[0]));
            Assert.ThrowsExactly<ArgumentNullException>(() => CookieFile.Write(FILENAME, null!));
        }

        #endregion
    }
}
