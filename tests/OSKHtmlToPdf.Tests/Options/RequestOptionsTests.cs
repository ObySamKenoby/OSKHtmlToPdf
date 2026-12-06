using System;
using System.Globalization;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the request options of an object: default values and validation of headers, POST fields, credentials and
    /// allowed paths
    /// </summary>
    [TestClass]
    public class RequestOptionsTests
    {
        #region Constants

        /// <summary>
        /// Description of the object passed to the validation
        /// </summary>
        private const string DESCRIPTION = "object";

        /// <summary>
        /// URL of a web page
        /// </summary>
        private const string WEBURL = "https://example.com/form";

        #endregion

        #region Methods

        /// <summary>
        /// The defaults: no headers, no propagation, no POST, no credentials, access limited to the folder, images loaded
        /// </summary>
        [TestMethod]
        public void Constructor_Default_HasDefaultValues()
        {
            // Act
            var options = new RequestOptions();

            // Assert
            Assert.IsEmpty(options.Headers);
            Assert.IsFalse(options.PropagateHeaders);
            Assert.IsEmpty(options.PostFields);
            Assert.IsNull(options.UserName);
            Assert.IsNull(options.Password);
            Assert.IsFalse(options.LocalFileAccess);
            Assert.IsEmpty(options.AllowedPaths);
            Assert.IsTrue(options.LoadImages);
        }

        /// <summary>
        /// The names of the headers are compared without distinction between upper and lower case
        /// </summary>
        [TestMethod]
        public void Headers_DifferentCase_SameHeader()
        {
            // Arrange
            var options = new RequestOptions();

            // Act
            options.Headers["X-Token"] = "first";
            options.Headers["x-token"] = "second";

            // Assert
            Assert.HasCount(1, options.Headers);
            Assert.AreEqual("second", options.Headers["X-TOKEN"]);
        }

        /// <summary>
        /// Valid headers, credentials and allowed paths are accepted for every origin
        /// </summary>
        [TestMethod]
        public void Validate_ValidOptions_DoesNotThrow()
        {
            // Arrange
            var options = new RequestOptions { UserName = "user", Password = "secret" };
            options.Headers["X-Token"] = "abc def";
            options.Headers["Accept-Language"] = string.Empty;
            options.AllowedPaths.Add("images");

            // Act and assert: no exception
            options.Validate(HtmlSource.FromHtml("<p>Text</p>"), DESCRIPTION);
            options.Validate(null, DESCRIPTION);
        }

        /// <summary>
        /// A header name that is not a token is rejected with its name in the message
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("X Token")]
        [DataRow("X-Token:")]
        [DataRow("X-Tökén")]
        public void Validate_InvalidHeaderName_ThrowsArgumentException(string name)
        {
            // Arrange
            var options = new RequestOptions();
            options.Headers[name] = "value";

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(() => options.Validate(null, DESCRIPTION));

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionHeaderNameInvalid, name), exception.Message);
        }

        /// <summary>
        /// A header value with a line break or null is rejected
        /// </summary>
        [TestMethod]
        [DataRow("a\r\nX-Other: b")]
        [DataRow("a\nb")]
        [DataRow(null)]
        public void Validate_InvalidHeaderValue_ThrowsArgumentException(string? value)
        {
            // Arrange
            var options = new RequestOptions();
            options.Headers["X-Token"] = value!;

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(() => options.Validate(null, DESCRIPTION));

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionHeaderValueInvalid, "X-Token"), exception.Message);
        }

        /// <summary>
        /// POST fields are accepted for an http or https URL
        /// </summary>
        [TestMethod]
        [DataRow("http://example.com/form")]
        [DataRow(WEBURL)]
        public void Validate_PostFieldsWithWebUrl_DoesNotThrow(string url)
        {
            // Arrange
            var options = new RequestOptions();
            options.PostFields.Add(PostField.Text("name", "value"));

            // Act and assert: no exception
            options.Validate(HtmlSource.FromUrl(url), DESCRIPTION);
        }

        /// <summary>
        /// POST fields are rejected for a local file, a file URL, HTML in memory and a table of contents
        /// </summary>
        [TestMethod]
        public void Validate_PostFieldsWithoutWebUrl_ThrowsArgumentException()
        {
            // Arrange
            var options = new RequestOptions();
            options.PostFields.Add(PostField.Text("name", "value"));
            var sources = new[]
            {
                HtmlSource.FromFile("page.html"),
                HtmlSource.FromUrl(new Uri(System.IO.Path.GetFullPath("page.html")).AbsoluteUri),
                HtmlSource.FromHtml("<p>Text</p>", WEBURL),
                null,
            };

            foreach (var source in sources)
            {
                // Act
                var exception = Assert.ThrowsExactly<ArgumentException>(() => options.Validate(source, DESCRIPTION));

                // Assert
                Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionPostNotAllowed, DESCRIPTION), exception.Message);
            }
        }

        /// <summary>
        /// A null POST field is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NullPostField_ThrowsArgumentException()
        {
            // Arrange
            var options = new RequestOptions();
            options.PostFields.Add(null!);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => options.Validate(HtmlSource.FromUrl(WEBURL), DESCRIPTION));
        }

        /// <summary>
        /// A password without a user name is rejected; a user name without a password is accepted
        /// </summary>
        [TestMethod]
        public void Validate_PasswordWithoutUserName_ThrowsArgumentException()
        {
            // Arrange
            var withoutUser     = new RequestOptions { Password = "secret" };
            var withoutPassword = new RequestOptions { UserName = "user" };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(() => withoutUser.Validate(null, DESCRIPTION));
            withoutPassword.Validate(null, DESCRIPTION);

            // Assert
            Assert.AreEqual(
                string.Format(CultureInfo.CurrentCulture, Messages.OptionPasswordWithoutUserName, "Requests.Password"), exception.Message);
        }

        /// <summary>
        /// An empty or null allowed path is rejected
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("   ")]
        [DataRow(null)]
        public void Validate_EmptyAllowedPath_ThrowsArgumentException(string? path)
        {
            // Arrange
            var options = new RequestOptions();
            options.AllowedPaths.Add(path!);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => options.Validate(null, DESCRIPTION));
        }

        #endregion
    }
}
