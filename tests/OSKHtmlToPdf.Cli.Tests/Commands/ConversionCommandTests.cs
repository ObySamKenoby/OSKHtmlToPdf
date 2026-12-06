using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using OSKHelpers.Logging;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Commands;
using OSKHtmlToPdf.Cli.Tests.TestSupport;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.Tests.Commands
{
    /// <summary>
    /// Tests of the parts shared by the conversion commands without browser: progress, cookie file and version of the
    /// browser
    /// </summary>
    [TestClass]
    public class ConversionCommandTests
    {
        #region Constants

        private const string INPUTFILE  = "in.html";
        private const string OUTPUTFILE = "out.pdf";

        #endregion

        #region Methods

        #region Progress

        /// <summary>
        /// The progress of a phase with several objects is described for every completed object, in the current language
        /// </summary>
        [TestMethod]
        [DataRow("en", "Loading pages: 2 of 5")]
        [DataRow("it", "Caricamento delle pagine: 2 di 5")]
        public void GetProgressText_CompletedObjectOfSeveral_DescribesProgress(string culture, string expected)
        {
            // Arrange
            var    progress        = new ProgressChangedEventArgs(ConversionPhase.LoadingPages, 2, 5);
            var    previousCulture = CultureInfo.CurrentUICulture;
            string? result;

            // Act
            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(culture);
                result                       = ConversionCommand.GetProgressText(progress);
            }
            finally
            {
                CultureInfo.CurrentUICulture = previousCulture;
            }

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The progress of the resolution of the links is described with its own phase, in the current language
        /// </summary>
        [TestMethod]
        [DataRow("en", "Resolving links: 1 of 2")]
        [DataRow("it", "Risoluzione dei link: 1 di 2")]
        public void GetProgressText_ResolvingLinks_DescribesPhase(string culture, string expected)
        {
            // Arrange
            var    progress        = new ProgressChangedEventArgs(ConversionPhase.ResolvingLinks, 1, 2);
            var    previousCulture = CultureInfo.CurrentUICulture;
            string? result;

            // Act
            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(culture);
                result                       = ConversionCommand.GetProgressText(progress);
            }
            finally
            {
                CultureInfo.CurrentUICulture = previousCulture;
            }

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// Nothing is described at the start of a phase, already written as phase, and for a phase with a single object
        /// </summary>
        [TestMethod]
        [DataRow(0, 5)]
        [DataRow(0, 1)]
        [DataRow(1, 1)]
        public void GetProgressText_StartOrSingleObject_ReturnsNull(int completedObjects, int totalObjects)
        {
            // Arrange
            var progress = new ProgressChangedEventArgs(ConversionPhase.PrintingPages, completedObjects, totalObjects);

            // Act
            var result = ConversionCommand.GetProgressText(progress);

            // Assert
            Assert.IsNull(result);
        }

        #endregion

        #region Cookie file

        /// <summary>
        /// The cookies of the file come before those of --cookie, so a cookie of the command line replaces the one of the
        /// file
        /// </summary>
        [TestMethod]
        public void ReadCookieJar_ExistingFile_AddsCookiesBeforeCommandLine()
        {
            using (var folder = new TemporaryFolder())
            {
                // Arrange
                var path = folder.GetFilePath("cookies.txt");
                CookieFile.Write(path, new[] { new Cookie("first", "1", "/", "example.com"), new Cookie("second", "2", "/", ".example.com") });
                var settings = BuildPdfSettings("pdf", "--cookie-jar", path, "--cookie", "session", "abc", INPUTFILE, OUTPUTFILE);

                // Act
                ConversionCommand.ReadCookieJar(settings);

                // Assert
                CollectionAssert.AreEqual(new[] { "first", "second", "session" },
                    settings.Document.Network.Cookies.Select(cookie => cookie.Name).ToList());
                Assert.AreEqual(".example.com", settings.Document.Network.Cookies[1].Domain);
            }
        }

        /// <summary>
        /// A missing cookie file gives no cookies: it is created after the conversion
        /// </summary>
        [TestMethod]
        public void ReadCookieJar_MissingFile_AddsNoCookies()
        {
            using (var folder = new TemporaryFolder())
            {
                // Arrange
                var settings = BuildPdfSettings("pdf", "--cookie-jar", folder.GetFilePath("cookies.txt"), INPUTFILE, OUTPUTFILE);

                // Act
                ConversionCommand.ReadCookieJar(settings);

                // Assert
                Assert.IsEmpty(settings.Document.Network.Cookies);
            }
        }

        /// <summary>
        /// A file that is not a cookie file is an error with its path and the line, before the conversion
        /// </summary>
        [TestMethod]
        public void ReadCookieJar_InvalidFile_ThrowsArgumentException()
        {
            using (var folder = new TemporaryFolder())
            {
                // Arrange
                var path = folder.GetFilePath("cookies.txt");
                File.WriteAllText(path, "not a cookie line\n");
                var settings = BuildPdfSettings("pdf", "--cookie-jar", path, INPUTFILE, OUTPUTFILE);

                // Act
                var exception = Assert.ThrowsExactly<ArgumentException>(() => ConversionCommand.ReadCookieJar(settings));

                // Assert
                StringAssert.Contains(exception.Message, path);
                Assert.IsInstanceOfType<FormatException>(exception.InnerException);
            }
        }

        /// <summary>
        /// The cookies of the conversion replace the cookie file, which can be read again
        /// </summary>
        [TestMethod]
        public void WriteCookieJar_Cookies_ReplacesFile()
        {
            using (var folder = new TemporaryFolder())
            {
                // Arrange
                var path  = folder.GetFilePath("cookies.txt");
                var error = new StringWriter();
                File.WriteAllText(path, "old content");

                // Act
                var result = ConversionCommand.WriteCookieJar(path, new[] { new Cookie("session", "abc", "/", "localhost") },
                    new MessageWriter(error, LogLevel.Info, null));

                // Assert
                Assert.AreEqual(ExitCode.Success, result);
                Assert.AreEqual("session", CookieFile.Read(path).Single().Name);
                Assert.AreEqual(string.Empty, error.ToString());
            }
        }

        /// <summary>
        /// Without cookies collected (event not raised) the file is left unchanged
        /// </summary>
        [TestMethod]
        public void WriteCookieJar_NoCookies_LeavesFileUnchanged()
        {
            using (var folder = new TemporaryFolder())
            {
                // Arrange
                var path = folder.GetFilePath("cookies.txt");
                File.WriteAllText(path, "old content");

                // Act
                var result = ConversionCommand.WriteCookieJar(path, null, new MessageWriter(new StringWriter(), LogLevel.Info, null));

                // Assert
                Assert.AreEqual(ExitCode.Success, result);
                Assert.AreEqual("old content", File.ReadAllText(path));
            }
        }

        /// <summary>
        /// A cookie file that cannot be written, or a cookie that the format cannot hold, is an error with the path and a
        /// failed conversion
        /// </summary>
        [TestMethod]
        [DataRow(true,  "session")]
        [DataRow(false, "with\ttab")]
        public void WriteCookieJar_NotWritable_ReturnsConversionFailed(bool missingFolder, string value)
        {
            using (var folder = new TemporaryFolder())
            {
                // Arrange
                var path   = missingFolder ? Path.Combine(folder.GetFilePath("missing"), "cookies.txt") : folder.GetFilePath("cookies.txt");
                var error  = new StringWriter();
                var cookie = new Cookie { Name = "session", Value = value, Path = "/", Domain = "localhost" };

                // Act
                var result = ConversionCommand.WriteCookieJar(path, new[] { cookie }, new MessageWriter(error, LogLevel.Info, null));

                // Assert
                Assert.AreEqual(ExitCode.ConversionFailed, result);
                StringAssert.Contains(error.ToString(), path);
                Assert.IsFalse(File.Exists(path));
            }
        }

        #endregion

        #region Browser version

        /// <summary>
        /// The major version is read from the version reported by the browser and from the build number
        /// </summary>
        [TestMethod]
        [DataRow("HeadlessChrome/158.0.8127.36", 158)]
        [DataRow("Chrome/131.0.6778.86", 131)]
        [DataRow("158.0.8127.36", 158)]
        public void GetMajorVersion_Version_ReturnsMajor(string version, int expected)
        {
            // Act
            var result = ConversionCommand.GetMajorVersion(version);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// A text without version number has no major version
        /// </summary>
        [TestMethod]
        public void GetMajorVersion_NoNumber_ReturnsNull()
        {
            // Act
            var result = ConversionCommand.GetMajorVersion("HeadlessChrome");

            // Assert
            Assert.IsNull(result);
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Builds the settings of the global options of a pdf command line
        /// </summary>
        /// <param name="args">Command line arguments</param>
        /// <returns>Settings of the pdf command</returns>
        private static PdfCommandSettings BuildPdfSettings(params string[] args)
            => PdfCommand.CreateSettings(CommandLineParser.Parse(args));

        #endregion

        #endregion
    }
}
