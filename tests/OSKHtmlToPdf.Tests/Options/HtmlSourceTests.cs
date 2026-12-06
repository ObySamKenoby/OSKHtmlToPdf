using System;
using System.IO;
using System.Text;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the origins of the HTML: files, URLs and HTML in memory with its base location
    /// </summary>
    [TestClass]
    public class HtmlSourceTests
    {
        #region Constants

        /// <summary>
        /// Name of a file used to build the paths; the file does not need to exist
        /// </summary>
        private const string FILENAME = "page.html";

        #endregion

        #region Methods

        /// <summary>
        /// A relative path is resolved against the current directory, and the encoding is kept
        /// </summary>
        [TestMethod]
        public void FromFile_RelativePath_ResolvedAgainstCurrentDirectory()
        {
            // Arrange
            var expected = Path.Combine(Directory.GetCurrentDirectory(), FILENAME);

            // Act
            var source = HtmlSource.FromFile(FILENAME, Encoding.UTF8);

            // Assert
            Assert.AreEqual(HtmlSourceKind.File, source.Kind);
            Assert.AreEqual(expected, source.FilePath);
            Assert.AreSame(Encoding.UTF8, source.Encoding);
            Assert.AreEqual(expected, source.ToString());
        }

        /// <summary>
        /// An empty path is rejected
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("  ")]
        public void FromFile_EmptyPath_ThrowsArgumentException(string path)
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => HtmlSource.FromFile(path));
        }

        /// <summary>
        /// Absolute URLs with the http, https and file schemes are accepted
        /// </summary>
        [TestMethod]
        [DataRow("http://localhost:8080/page.html")]
        [DataRow("https://example.com/")]
        [DataRow("file:///tmp/page.html")]
        public void FromUrl_SupportedScheme_ReturnsUrl(string url)
        {
            // Act
            var source = HtmlSource.FromUrl(url);

            // Assert
            Assert.AreEqual(HtmlSourceKind.Url, source.Kind);
            Assert.AreEqual(new Uri(url), source.Url);
        }

        /// <summary>
        /// Relative URLs, URLs without a scheme and other schemes are rejected
        /// </summary>
        [TestMethod]
        [DataRow("example.com")]
        [DataRow("page.html")]
        [DataRow("ftp://example.com/page.html")]
        [DataRow("")]
        public void FromUrl_UnsupportedUrl_ThrowsArgumentException(string url)
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => HtmlSource.FromUrl(url));
        }

        /// <summary>
        /// Without a base location the HTML has no base URI, and its description is localized
        /// </summary>
        [TestMethod]
        public void FromHtml_NoBaseLocation_HasNoBaseUri()
        {
            // Act
            var source = HtmlSource.FromHtml("<p>Text</p>");

            // Assert
            Assert.AreEqual(HtmlSourceKind.Html, source.Kind);
            Assert.AreEqual("<p>Text</p>", source.Html);
            Assert.IsNull(source.BaseUri);
            Assert.AreEqual(OSKHtmlToPdf.Resources.Messages.HtmlSourceInMemory, source.ToString());
        }

        /// <summary>
        /// A folder path becomes a file URI ending with "/", so that relative resources resolve inside the folder
        /// </summary>
        [TestMethod]
        public void FromHtml_FolderPath_BaseUriIsFolder()
        {
            // Arrange
            var folder   = Path.Combine(Path.GetTempPath(), "OSKHtmlToPdfTests");
            var expected = new Uri(Path.Combine(folder, "images", "logo.png"));

            // Act
            var source = HtmlSource.FromHtml("<p>Text</p>", folder);

            // Assert
            Assert.IsNotNull(source.BaseUri);
            Assert.IsTrue(source.BaseUri.IsFile);
            Assert.AreEqual(expected, new Uri(source.BaseUri, "images/logo.png"));
        }

        /// <summary>
        /// A relative folder path is resolved against the current directory
        /// </summary>
        [TestMethod]
        public void FromHtml_RelativeFolderPath_ResolvedAgainstCurrentDirectory()
        {
            // Arrange
            var expected = new Uri(Path.Combine(Directory.GetCurrentDirectory(), "assets", FILENAME));

            // Act
            var source = HtmlSource.FromHtml("<p>Text</p>", "assets");

            // Assert
            Assert.IsNotNull(source.BaseUri);
            Assert.AreEqual(expected, new Uri(source.BaseUri, FILENAME));
        }

        /// <summary>
        /// A file URI is treated as a folder path
        /// </summary>
        [TestMethod]
        public void FromHtml_FileUri_BaseUriIsFolder()
        {
            // Arrange
            var folderUri = new Uri(Path.Combine(Path.GetTempPath(), "OSKHtmlToPdfTests"));

            // Act
            var source = HtmlSource.FromHtml("<p>Text</p>", folderUri.AbsoluteUri);

            // Assert
            Assert.IsNotNull(source.BaseUri);
            Assert.EndsWith("/", source.BaseUri.AbsoluteUri);
        }

        /// <summary>
        /// An http or https URL is kept as given
        /// </summary>
        [TestMethod]
        public void FromHtml_WebUrl_BaseUriAsGiven()
        {
            // Act
            var source = HtmlSource.FromHtml("<p>Text</p>", "https://example.com/reports/");

            // Assert
            Assert.AreEqual(new Uri("https://example.com/reports/"), source.BaseUri);
        }

        /// <summary>
        /// Empty base locations and URLs with other schemes are rejected
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("ftp://example.com/reports/")]
        public void FromHtml_InvalidBaseLocation_ThrowsArgumentException(string baseLocation)
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => HtmlSource.FromHtml("<p>Text</p>", baseLocation));
        }

        #endregion
    }
}
