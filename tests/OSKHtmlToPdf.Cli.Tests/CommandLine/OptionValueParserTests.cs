using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using OSKHtmlToPdf.Cli.CommandLine;

namespace OSKHtmlToPdf.Cli.Tests.CommandLine
{
    /// <summary>
    /// Tests of the reading of the values of the options
    /// </summary>
    [TestClass]
    public class OptionValueParserTests
    {
        #region Methods

        /// <summary>
        /// Numbers use the dot as decimal separator, also when the language of the system uses the comma
        /// </summary>
        [TestMethod]
        public void ParseDouble_DotWithItalianCulture_ReadsNumber()
        {
            // Arrange
            var previousCulture = CultureInfo.CurrentCulture;
            double result;

            // Act
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("it-IT");
                result                     = OptionValueParser.ParseDouble("1.5");
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }

            // Assert
            Assert.AreEqual(1.5, result);
        }

        /// <summary>
        /// Texts that are not finite numbers are rejected, also the overflowing ones accepted as infinity by .NET
        /// </summary>
        [TestMethod]
        [DataRow("1,5")]
        [DataRow("abc")]
        [DataRow("")]
        [DataRow("1e999")]
        [DataRow("NaN")]
        public void ParseDouble_InvalidText_ThrowsFormatException(string value)
        {
            // Act and assert
            Assert.ThrowsExactly<FormatException>(() => OptionValueParser.ParseDouble(value));
        }

        /// <summary>
        /// Integers outside the range or with decimals are rejected
        /// </summary>
        [TestMethod]
        [DataRow("1.5")]
        [DataRow("99999999999")]
        public void ParseInteger_InvalidText_ThrowsFormatException(string value)
        {
            // Act and assert
            Assert.ThrowsExactly<FormatException>(() => OptionValueParser.ParseInteger(value));
        }

        /// <summary>
        /// The choices ignore case
        /// </summary>
        [TestMethod]
        public void ParseChoice_DifferentCase_ReturnsValue()
        {
            // Arrange
            var choices = new List<KeyValuePair<string, int>>
            {
                new KeyValuePair<string, int>("Portrait",  1),
                new KeyValuePair<string, int>("Landscape", 2),
            };

            // Act
            var result = OptionValueParser.ParseChoice("landscape", choices);

            // Assert
            Assert.AreEqual(2, result);
        }

        /// <summary>
        /// A text outside the choices is rejected with a message that lists them
        /// </summary>
        [TestMethod]
        public void ParseChoice_UnknownText_ThrowsFormatExceptionWithChoices()
        {
            // Arrange
            var choices = new List<KeyValuePair<string, int>>
            {
                new KeyValuePair<string, int>("abort", 1),
                new KeyValuePair<string, int>("skip",  2),
            };

            // Act
            var exception = Assert.ThrowsExactly<FormatException>(() => OptionValueParser.ParseChoice("stop", choices));

            // Assert
            StringAssert.Contains(exception.Message, "abort, skip");
        }

        /// <summary>
        /// An unknown encoding is a format error, not the argument error of .NET
        /// </summary>
        [TestMethod]
        public void ParseEncoding_UnknownName_ThrowsFormatException()
        {
            // Act and assert
            Assert.ThrowsExactly<FormatException>(() => OptionValueParser.ParseEncoding("not-an-encoding"));
        }

        /// <summary>
        /// The location of a header or footer document is returned as written, also when it starts with "-"
        /// </summary>
        [TestMethod]
        [DataRow("footer.html")]
        [DataRow("https://example.com/header.html")]
        [DataRow("-header.html")]
        public void ParseDocumentLocation_PathOrUrl_ReturnsValue(string value)
        {
            // Act
            var result = OptionValueParser.ParseDocumentLocation(value);

            // Assert
            Assert.AreEqual(value, result);
        }

        /// <summary>
        /// The standard input cannot be the document of a header or footer
        /// </summary>
        [TestMethod]
        public void ParseDocumentLocation_StandardInput_ThrowsFormatException()
        {
            // Act and assert
            Assert.ThrowsExactly<FormatException>(() => OptionValueParser.ParseDocumentLocation("-"));
        }

        /// <summary>
        /// Zero seconds means no limit; other values are seconds, also decimal
        /// </summary>
        [TestMethod]
        public void ParseTimeout_Values_ReturnDurations()
        {
            // Act
            var infinite = OptionValueParser.ParseTimeout("0");
            var seconds  = OptionValueParser.ParseTimeout("2.5");

            // Assert
            Assert.AreEqual(Timeout.InfiniteTimeSpan, infinite);
            Assert.AreEqual(TimeSpan.FromSeconds(2.5), seconds);
        }

        /// <summary>
        /// A proxy is read with or without scheme, port and credentials; without scheme it is an http proxy, and the server
        /// has no credentials
        /// </summary>
        [TestMethod]
        [DataRow("proxy.example.com:3128",                    "http://proxy.example.com:3128/",  null,   null)]
        [DataRow("http://proxy.example.com",                  "http://proxy.example.com/",       null,   null)]
        [DataRow("socks5://127.0.0.1:1080",                   "socks5://127.0.0.1:1080/",        null,   null)]
        [DataRow("SOCKS4://proxy.example.com",                "socks4://proxy.example.com/",     null,   null)]
        [DataRow("user@proxy.example.com:8080",               "http://proxy.example.com:8080/",  "user", null)]
        [DataRow("https://user:secret@proxy.example.com",     "https://proxy.example.com/",      "user", "secret")]
        [DataRow("http://us%40er:p%3Aa@ss@[::1]:3128",        "http://[::1]:3128/",              "us@er", "p:a@ss")]
        [DataRow("http://user:@proxy.example.com",            "http://proxy.example.com/",       "user", "")]
        public void ParseProxy_Server_ReturnsServerAndCredentials(string value, string server, string? userName, string? password)
        {
            // Act
            var result = OptionValueParser.ParseProxy(value);

            // Assert
            Assert.IsNotNull(result.Server);
            Assert.AreEqual(server, result.Server.ToString());
            Assert.AreEqual(userName, result.UserName);
            Assert.AreEqual(password, result.Password);
            Assert.IsEmpty(result.BypassList);
        }

        /// <summary>
        /// The value none, ignoring case, is the direct connection, without server
        /// </summary>
        [TestMethod]
        [DataRow("none")]
        [DataRow("NONE")]
        public void ParseProxy_None_ReturnsDirectConnection(string value)
        {
            // Act
            var result = OptionValueParser.ParseProxy(value);

            // Assert
            Assert.IsNull(result.Server);
            Assert.IsNull(result.UserName);
        }

        /// <summary>
        /// A text without host or with an empty user name is not a proxy
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("http://")]
        [DataRow("@proxy.example.com")]
        [DataRow(":secret@proxy.example.com")]
        [DataRow("http://proxy example.com")]
        public void ParseProxy_InvalidText_ThrowsFormatException(string value)
        {
            // Act
            var exception = Assert.ThrowsExactly<FormatException>(() => OptionValueParser.ParseProxy(value));

            // Assert
            StringAssert.Contains(exception.Message, OptionValueParser.NOPROXY);
        }

        #endregion
    }
}
