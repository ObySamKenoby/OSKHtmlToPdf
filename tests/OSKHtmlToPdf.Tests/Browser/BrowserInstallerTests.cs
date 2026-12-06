using System;
using System.IO;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Tests.TestSupport;

namespace OSKHtmlToPdf.Tests.Browser
{
    /// <summary>
    /// Tests on the installation of the pinned build of chrome-headless-shell; the download runs only with the category Download
    /// </summary>
    [TestClass]
    public class BrowserInstallerTests
    {
        #region Methods

        /// <summary>
        /// The default cache is the folder OSKHtmlToPdf/Browsers in the local application data, as an absolute path also when
        /// the folder of the local application data does not exist yet (new user on Linux)
        /// </summary>
        [TestMethod]
        public void DefaultCacheDirectory_Default_IsAbsoluteInLocalApplicationData()
        {
            // Arrange
            var localData = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);

            // Act
            var directory = BrowserInstaller.DefaultCacheDirectory;

            // Assert
            Assert.AreEqual(Path.Combine(localData, "OSKHtmlToPdf", "Browsers"), directory);
            Assert.IsTrue(Path.IsPathRooted(directory));
        }

        /// <summary>
        /// The path of the executable is computed inside the cache, with the pinned build, without touching the file system
        /// </summary>
        [TestMethod]
        public void GetExecutablePath_MissingCache_ReturnsPathInCacheWithoutCreatingIt()
        {
            // Arrange
            var cache = CreateMissingDirectoryPath();

            // Act
            var path = BrowserInstaller.GetExecutablePath(cache);

            // Assert
            Assert.StartsWith(cache, path);
            Assert.Contains(BrowserInstaller.BUILDID, path);
            Assert.IsFalse(Directory.Exists(cache));
        }

        /// <summary>
        /// A cache without the pinned build has no installed path
        /// </summary>
        [TestMethod]
        public void GetInstalledPath_EmptyCache_ReturnsNull()
        {
            // Act
            var path = BrowserInstaller.GetInstalledPath(CreateMissingDirectoryPath());

            // Assert
            Assert.IsNull(path);
        }

        /// <summary>
        /// Downloads the pinned build into the default cache, where the tests of integration look for it: excluded from the
        /// normal runs because it uses the network (dotnet test --filter TestCategory=Download -p:RunSettingsFilePath=, which
        /// also disables the filter of the run settings)
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.DOWNLOAD)]
        public void Install_DefaultCache_InstallsPinnedBuild()
        {
            // Act
            var path = BrowserInstaller.Install();

            // Assert
            Assert.IsTrue(File.Exists(path));
            Assert.AreEqual(path, BrowserInstaller.GetInstalledPath());
        }

        #region Helper methods

        /// <summary>
        /// Returns the path of a folder that does not exist, in the temporary folder
        /// </summary>
        /// <returns>Full path of the folder</returns>
        private static string CreateMissingDirectoryPath()
            => Path.Combine(Path.GetTempPath(), "OSKHtmlToPdf.Tests", Guid.NewGuid().ToString("N"));

        #endregion

        #endregion
    }
}
