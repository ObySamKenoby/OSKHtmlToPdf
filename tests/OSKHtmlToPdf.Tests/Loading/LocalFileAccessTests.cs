using System;
using System.IO;
using System.Runtime.InteropServices;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Loading
{
    /// <summary>
    /// Tests on the access of a local document to the local files: folder of the document and subfolders, allowed paths,
    /// access to every file, normalization of the paths and comparison on whole names
    /// </summary>
    [TestClass]
    public class LocalFileAccessTests
    {
        #region Constants

        /// <summary>
        /// Name of the folder of the test paths in the temporary folder; the paths are only compared, never created
        /// </summary>
        private const string ROOTFOLDER = "LocalFileAccessTests";

        #endregion

        #region Methods

        /// <summary>
        /// The document reads the files of its folder and of its subfolders, also with the URL encoded and with . and ..
        /// that stay inside
        /// </summary>
        [TestMethod]
        public void IsAllowed_InsideDocumentFolder_ReturnsTrue()
        {
            // Arrange
            var folder = GetPath("Docs");
            var access = new LocalFileAccess(new RequestOptions(), folder);

            // Act and assert
            Assert.IsTrue(access.IsAllowed(ToUrl(Path.Combine(folder, "image.png"))));
            Assert.IsTrue(access.IsAllowed(ToUrl(Path.Combine(folder, "Images", "Sub", "image one.png"))));
            Assert.IsTrue(access.IsAllowed(new Uri(new Uri(folder + Path.DirectorySeparatorChar), "Images/../style%20sheet.css")));
            Assert.IsTrue(access.IsAllowed(ToUrl(folder)));
        }

        /// <summary>
        /// The document does not read the files outside its folder: parent folder, folder with the same prefix, path that leaves
        /// the folder with ..
        /// </summary>
        [TestMethod]
        public void IsAllowed_OutsideDocumentFolder_ReturnsFalse()
        {
            // Arrange
            var folder = GetPath("Docs");
            var access = new LocalFileAccess(new RequestOptions(), folder);

            // Act and assert
            Assert.IsFalse(access.IsAllowed(ToUrl(GetPath("secret.txt"))));
            Assert.IsFalse(access.IsAllowed(ToUrl(GetPath("Docs2", "image.png"))));
            Assert.IsFalse(access.IsAllowed(ToUrl(GetPath("Docs") + Path.DirectorySeparatorChar + ".." + Path.DirectorySeparatorChar + "secret.txt")));
        }

        /// <summary>
        /// The allowed paths add files and folders with their subfolders; a relative path is resolved against the current
        /// directory, a final separator is ignored
        /// </summary>
        [TestMethod]
        public void IsAllowed_AllowedPaths_ReturnsTrueInsideThem()
        {
            // Arrange
            var requests = new RequestOptions();
            requests.AllowedPaths.Add(GetPath("Shared") + Path.DirectorySeparatorChar);
            requests.AllowedPaths.Add(GetPath("Other", "logo.png"));
            requests.AllowedPaths.Add("relative");
            var access = new LocalFileAccess(requests, GetPath("Docs"));

            // Act and assert
            Assert.IsTrue(access.IsAllowed(ToUrl(GetPath("Shared", "Fonts", "font.woff2"))));
            Assert.IsTrue(access.IsAllowed(ToUrl(GetPath("Other", "logo.png"))));
            Assert.IsFalse(access.IsAllowed(ToUrl(GetPath("Other", "logo.png.bak"))));
            Assert.IsFalse(access.IsAllowed(ToUrl(GetPath("Other", "other.png"))));
            Assert.IsTrue(access.IsAllowed(ToUrl(Path.Combine(Path.GetFullPath("relative"), "file.css"))));
        }

        /// <summary>
        /// Without a folder of the document and without allowed paths no local file is allowed
        /// </summary>
        [TestMethod]
        public void IsAllowed_NoFolder_ReturnsFalse()
        {
            // Arrange
            var access = new LocalFileAccess(new RequestOptions(), null);

            // Act and assert
            Assert.IsFalse(access.IsAllowed(ToUrl(GetPath("Docs", "image.png"))));
        }

        /// <summary>
        /// With the access to every file, every local file is allowed
        /// </summary>
        [TestMethod]
        public void IsAllowed_LocalFileAccess_ReturnsTrue()
        {
            // Arrange
            var access = new LocalFileAccess(new RequestOptions { LocalFileAccess = true }, null);

            // Act and assert
            Assert.IsTrue(access.IsAllowed(ToUrl(GetPath("secret.txt"))));
        }

        /// <summary>
        /// The URLs that are not local files are not limited
        /// </summary>
        [TestMethod]
        public void IsAllowed_WebUrl_ReturnsTrue()
        {
            // Arrange
            var access = new LocalFileAccess(new RequestOptions(), null);

            // Act and assert
            Assert.IsTrue(access.IsAllowed(new Uri("https://example.com/image.png")));
            Assert.IsTrue(access.IsAllowed(new Uri("data:image/png;base64,AAAA")));
        }

        /// <summary>
        /// The comparison ignores upper and lower case only when asked (Windows), and is on whole names
        /// </summary>
        [TestMethod]
        public void IsWithin_Comparison_FollowsCaseRuleAndWholeNames()
        {
            // Arrange
            var root  = GetPath("Docs");
            var upper = GetPath("DOCS", "image.png");

            // Act and assert
            Assert.IsTrue(LocalFileAccess.IsWithin(upper, root, StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(LocalFileAccess.IsWithin(upper, root, StringComparison.Ordinal));
            Assert.IsFalse(LocalFileAccess.IsWithin(GetPath("Docs2"), root, StringComparison.Ordinal));
            Assert.IsTrue(LocalFileAccess.IsWithin(root, root, StringComparison.Ordinal));
        }

        /// <summary>
        /// The comparison of the platform ignores upper and lower case only on Windows
        /// </summary>
        [TestMethod]
        public void PlatformComparison_CurrentPlatform_IgnoresCaseOnlyOnWindows()
        {
            // Arrange
            var expected = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

            // Act
            var comparison = LocalFileAccess.PlatformComparison;

            // Assert
            Assert.AreEqual(expected, comparison);
        }

        /// <summary>
        /// The root of a volume keeps its separator and contains every path of the volume
        /// </summary>
        [TestMethod]
        public void NormalizePath_VolumeRoot_KeepsSeparator()
        {
            // Arrange
            var root = Path.GetPathRoot(Path.GetTempPath())!;

            // Act
            var normalized = LocalFileAccess.NormalizePath(root);

            // Assert
            Assert.AreEqual(root, normalized);
            Assert.IsTrue(LocalFileAccess.IsWithin(GetPath("Docs"), normalized, StringComparison.Ordinal));
        }

        /// <summary>
        /// On Windows the UNC paths are compared like the local paths
        /// </summary>
        [TestMethod]
        public void IsAllowed_UncPath_ComparesShareFolders()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Assert.Inconclusive("UNC paths exist only on Windows");
            }

            // Arrange
            var access = new LocalFileAccess(new RequestOptions(), @"\\server\share\Docs");

            // Act and assert
            Assert.IsTrue(access.IsAllowed(new Uri("file://server/share/Docs/image.png")));
            Assert.IsTrue(access.IsAllowed(new Uri("file://SERVER/share/docs/Sub/image.png")));
            Assert.IsFalse(access.IsAllowed(new Uri("file://server/share/Docs2/image.png")));
            Assert.IsFalse(access.IsAllowed(new Uri("file://other/share/Docs/image.png")));
        }

        /// <summary>
        /// The folder of a local document is the folder of its file, or the local base folder of the HTML in memory
        /// </summary>
        [TestMethod]
        public void GetDocumentFolder_LocalDocument_ReturnsFolder()
        {
            // Arrange
            var folder = GetPath("Docs");
            var file   = Path.Combine(folder, "page one.html");

            // Act and assert
            Assert.AreEqual(folder, LocalFileAccess.GetDocumentFolder(HtmlSource.FromFile(file)));
            Assert.AreEqual(folder, LocalFileAccess.GetDocumentFolder(HtmlSource.FromUrl(new Uri(file).AbsoluteUri)));
            Assert.AreEqual(folder, LocalFileAccess.GetDocumentFolder(HtmlSource.FromHtml("<p></p>", folder)));
        }

        /// <summary>
        /// A web page and the HTML in memory without a local base folder have no folder
        /// </summary>
        [TestMethod]
        public void GetDocumentFolder_DocumentNotLocal_ReturnsNull()
        {
            // Act and assert
            Assert.IsNull(LocalFileAccess.GetDocumentFolder(HtmlSource.FromUrl("https://example.com/page.html")));
            Assert.IsNull(LocalFileAccess.GetDocumentFolder(HtmlSource.FromHtml("<p></p>")));
            Assert.IsNull(LocalFileAccess.GetDocumentFolder(HtmlSource.FromHtml("<p></p>", "https://example.com/")));
        }

        /// <summary>
        /// Returns a path inside the folder of the tests in the temporary folder
        /// </summary>
        /// <param name="names">Names of the folders and of the file</param>
        /// <returns>Full path</returns>
        private static string GetPath(params string[] names)
        {
            var result = Path.Combine(Path.GetTempPath(), ROOTFOLDER);

            foreach (var name in names)
            {
                result = Path.Combine(result, name);
            }

            return Path.GetFullPath(result);
        }

        /// <summary>
        /// Returns the file URL of a path, with the special characters encoded as the browser does
        /// </summary>
        /// <param name="path">Full path</param>
        /// <returns>File URL</returns>
        private static Uri ToUrl(string path)
            => new Uri(new Uri(path).AbsoluteUri);

        #endregion
    }
}
