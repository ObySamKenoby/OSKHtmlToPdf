using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using OSKHtmlToPdf.Browser;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Tests.Browser
{
    /// <summary>
    /// Tests on the search of the browser: candidates for each operating system, selection of the existing one, headless mode
    /// </summary>
    [TestClass]
    public class BrowserLocatorTests
    {
        #region Constants

        private const string CACHEPATH    = "cache/chrome-headless-shell";
        private const string EXPLICITPATH = "explicit/browser";
        private const string VARIABLEPATH = "variable/browser";

        #endregion

        #region Methods

        /// <summary>
        /// A path given in the options is the only candidate, also when the environment variable is set
        /// </summary>
        [TestMethod]
        public void GetCandidates_ExplicitPath_ReturnsOnlyExplicitPath()
        {
            // Arrange
            var environment = CreateEnvironment(BrowserOptions.EXECUTABLEPATHVARIABLE, VARIABLEPATH);

            // Act
            var candidates = BrowserLocator.GetCandidates(EXPLICITPATH, OSPlatform.Windows, environment, CACHEPATH);

            // Assert
            Assert.HasCount(1, candidates);
            Assert.AreEqual(EXPLICITPATH, candidates[0].Path);
            Assert.AreEqual(BrowserSource.ExplicitPath, candidates[0].Source);
        }

        /// <summary>
        /// Without a path in the options, the environment variable is the only candidate
        /// </summary>
        [TestMethod]
        public void GetCandidates_EnvironmentVariable_ReturnsOnlyVariablePath()
        {
            // Arrange
            var environment = CreateEnvironment(BrowserOptions.EXECUTABLEPATHVARIABLE, VARIABLEPATH);

            // Act
            var candidates = BrowserLocator.GetCandidates(" ", OSPlatform.Linux, environment, CACHEPATH);

            // Assert
            Assert.HasCount(1, candidates);
            Assert.AreEqual(VARIABLEPATH, candidates[0].Path);
            Assert.AreEqual(BrowserSource.EnvironmentVariable, candidates[0].Source);
        }

        /// <summary>
        /// On Windows the cache comes first, then Chrome, Edge and Chromium in the folders of the programs, without duplicates
        /// </summary>
        [TestMethod]
        public void GetCandidates_Windows_ReturnsCacheThenInstalledBrowsers()
        {
            // Arrange: on a 64-bit system ProgramW6432 and ProgramFiles are the same folder
            var environment = CreateEnvironment(
                "ProgramW6432",      @"C:\Program Files",
                "ProgramFiles",      @"C:\Program Files\",
                "ProgramFiles(x86)", @"C:\Program Files (x86)",
                "LOCALAPPDATA",      @"C:\Users\User\AppData\Local");
            var expected    = new[]
            {
                CACHEPATH,
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                @"C:\Users\User\AppData\Local\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Users\User\AppData\Local\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Chromium\Application\chrome.exe",
                @"C:\Program Files (x86)\Chromium\Application\chrome.exe",
                @"C:\Users\User\AppData\Local\Chromium\Application\chrome.exe",
            };

            // Act
            var candidates = BrowserLocator.GetCandidates(null, OSPlatform.Windows, environment, CACHEPATH);

            // Assert
            CollectionAssert.AreEqual(expected, candidates.Select(candidate => candidate.Path).ToArray());
            Assert.AreEqual(BrowserSource.Cache, candidates[0].Source);
            Assert.IsTrue(candidates.Skip(1).All(candidate => candidate.Source == BrowserSource.Installed));
        }

        /// <summary>
        /// On Linux the cache comes first, then the executables of Chrome, Edge and Chromium in the folders of the PATH
        /// </summary>
        [TestMethod]
        public void GetCandidates_Linux_SearchesExecutablesInPath()
        {
            // Arrange
            var environment = CreateEnvironment("PATH", "/usr/local/bin:/usr/bin/::");
            var expected    = new[]
            {
                CACHEPATH,
                "/usr/local/bin/google-chrome",
                "/usr/bin/google-chrome",
                "/usr/local/bin/google-chrome-stable",
                "/usr/bin/google-chrome-stable",
                "/usr/local/bin/microsoft-edge",
                "/usr/bin/microsoft-edge",
                "/usr/local/bin/chromium",
                "/usr/bin/chromium",
                "/usr/local/bin/chromium-browser",
                "/usr/bin/chromium-browser",
            };

            // Act
            var candidates = BrowserLocator.GetCandidates(null, OSPlatform.Linux, environment, CACHEPATH);

            // Assert
            CollectionAssert.AreEqual(expected, candidates.Select(candidate => candidate.Path).ToArray());
        }

        /// <summary>
        /// On macOS the cache comes first, then the application bundles of Chrome, Edge and Chromium
        /// </summary>
        [TestMethod]
        public void GetCandidates_MacOS_ReturnsApplicationBundles()
        {
            // Arrange
            var expected = new[]
            {
                CACHEPATH,
                "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
                "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
                "/Applications/Chromium.app/Contents/MacOS/Chromium",
            };

            // Act
            var candidates = BrowserLocator.GetCandidates(null, OSPlatform.OSX, CreateEnvironment(), CACHEPATH);

            // Assert
            CollectionAssert.AreEqual(expected, candidates.Select(candidate => candidate.Path).ToArray());
        }

        /// <summary>
        /// Without the variables of the folders the only candidate is the cache
        /// </summary>
        [TestMethod]
        public void GetCandidates_NoVariables_ReturnsOnlyCache()
        {
            // Act
            var candidates = BrowserLocator.GetCandidates(null, OSPlatform.Windows, CreateEnvironment(), CACHEPATH);

            // Assert
            Assert.HasCount(1, candidates);
            Assert.AreEqual(BrowserSource.Cache, candidates[0].Source);
        }

        /// <summary>
        /// The first candidate whose file exists is selected
        /// </summary>
        [TestMethod]
        public void Select_SomeExisting_ReturnsFirstExisting()
        {
            // Arrange
            var candidates = new[]
            {
                new BrowserCandidate(CACHEPATH, BrowserSource.Cache),
                new BrowserCandidate("missing", BrowserSource.Installed),
                new BrowserCandidate("first", BrowserSource.Installed),
                new BrowserCandidate("second", BrowserSource.Installed),
            };
            var existing   = new HashSet<string> { "first", "second" };

            // Act
            var result = BrowserLocator.Select(candidates, existing.Contains);

            // Assert
            Assert.AreSame(candidates[2], result);
        }

        /// <summary>
        /// A missing path given in the options is an error that names the path
        /// </summary>
        [TestMethod]
        public void Select_MissingExplicitPath_ThrowsBrowserNotFound()
        {
            // Arrange
            var candidates = new[] { new BrowserCandidate(EXPLICITPATH, BrowserSource.ExplicitPath) };

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => BrowserLocator.Select(candidates, path => false));

            // Assert
            Assert.AreEqual(ConversionError.BrowserNotFound, exception.Error);
            Assert.Contains(EXPLICITPATH, exception.Message);
        }

        /// <summary>
        /// A missing path given in the environment variable is an error that names the path and the variable
        /// </summary>
        [TestMethod]
        public void Select_MissingVariablePath_ThrowsBrowserNotFound()
        {
            // Arrange
            var candidates = new[] { new BrowserCandidate(VARIABLEPATH, BrowserSource.EnvironmentVariable) };

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => BrowserLocator.Select(candidates, path => false));

            // Assert
            Assert.AreEqual(ConversionError.BrowserNotFound, exception.Error);
            Assert.Contains(VARIABLEPATH, exception.Message);
            Assert.Contains(BrowserOptions.EXECUTABLEPATHVARIABLE, exception.Message);
        }

        /// <summary>
        /// When no candidate exists the error suggests to install the pinned build
        /// </summary>
        [TestMethod]
        public void Select_NoneExisting_ThrowsBrowserNotFound()
        {
            // Arrange
            var candidates = new[]
            {
                new BrowserCandidate(CACHEPATH, BrowserSource.Cache),
                new BrowserCandidate("missing", BrowserSource.Installed),
            };

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => BrowserLocator.Select(candidates, path => false));

            // Assert
            Assert.AreEqual(ConversionError.BrowserNotFound, exception.Error);
            Assert.Contains(BrowserInstaller.BUILDID, exception.Message);
        }

        /// <summary>
        /// A missing path given in the options is checked on the file system
        /// </summary>
        [TestMethod]
        public void Locate_MissingExplicitPath_ThrowsBrowserNotFound()
        {
            // Arrange
            var options = new BrowserOptions();
            options.ExecutablePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "browser.exe");

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => BrowserLocator.Locate(options));

            // Assert
            Assert.AreEqual(ConversionError.BrowserNotFound, exception.Error);
        }

        /// <summary>
        /// chrome-headless-shell uses its own headless mode, the full browsers the headless mode of the browser, on any system
        /// </summary>
        [TestMethod]
        [DataRow(@"C:\Cache\chrome-headless-shell-win64\chrome-headless-shell.exe", HeadlessMode.Shell)]
        [DataRow("/home/user/cache/chrome-headless-shell-linux64/chrome-headless-shell", HeadlessMode.Shell)]
        [DataRow(@"C:\Program Files\Microsoft\Edge\Application\msedge.exe", HeadlessMode.True)]
        [DataRow("/usr/bin/google-chrome", HeadlessMode.True)]
        public void GetHeadlessMode_Executable_ReturnsMode(string path, HeadlessMode expected)
        {
            // Act
            var mode = BrowserLocator.GetHeadlessMode(path);

            // Assert
            Assert.AreEqual(expected, mode);
        }

        #region Helper methods

        /// <summary>
        /// Creates a reader of environment variables from pairs of name and value
        /// </summary>
        /// <param name="namesAndValues">Names and values, alternated</param>
        /// <returns>Reader of the variables; null for the variables not set</returns>
        private static Func<string, string?> CreateEnvironment(params string[] namesAndValues)
        {
            var variables = new Dictionary<string, string>();

            for (var index = 0; index < namesAndValues.Length; index += 2)
            {
                variables[namesAndValues[index]] = namesAndValues[index + 1];
            }

            return name => variables.TryGetValue(name, out var value) ? value : null;
        }

        #endregion

        #endregion
    }
}
