using System;
using System.IO;
using System.Linq;
using System.Threading;
using OSKHtmlToPdf.Browser;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Browser of the tests of integration: the environment variable OSKHTMLTOPDF_BROWSER or the pinned build in the cache, never
    /// the installed browsers, so the results are reproducible. A single host is shared by the whole assembly and started on
    /// first use
    /// </summary>
    internal static class TestBrowser
    {
        #region Constants

        /// <summary>
        /// Message of the inconclusive tests when the test browser is missing
        /// </summary>
        private const string INSTALLHINT =
            "Test browser not available: install the pinned build with 'dotnet test tests/OSKHtmlToPdf.Tests -f net10.0 "
            + "--filter TestCategory=Download -p:RunSettingsFilePath=', or set the environment variable "
            + BrowserOptions.EXECUTABLEPATHVARIABLE + ". ";

        #endregion

        #region Fields

        private static readonly object       _lock = new object();
        private static          BrowserHost? _host;
        private static          Exception?   _launchError;

        #endregion

        #region Methods

        /// <summary>
        /// Returns the shared host, starting it on first use
        /// </summary>
        /// <returns>Shared host; the tests must not dispose it</returns>
        /// <exception cref="AssertInconclusiveException">The test browser is not available</exception>
        public static BrowserHost GetHost()
        {
            lock (_lock)
            {
                if (_host == null && _launchError == null)
                {
                    try
                    {
                        _host = LaunchNewHost();
                    }
                    catch (AssertInconclusiveException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _launchError = ex;
                    }
                }

                if (_launchError != null)
                {
                    Assert.Fail("The test browser did not start: " + _launchError);
                }

                return _host!;
            }
        }

        /// <summary>
        /// Starts a new host with the test browser, for the tests that close it
        /// </summary>
        /// <returns>New host, to dispose</returns>
        /// <exception cref="AssertInconclusiveException">The test browser is not available</exception>
        public static BrowserHost LaunchNewHost()
            => BrowserHost.LaunchAsync(new BrowserOptions(), GetCandidate(), CancellationToken.None).GetAwaiter().GetResult();

        /// <summary>
        /// Returns the test browser among the candidates of the search, excluding the installed browsers
        /// </summary>
        /// <returns>Executable of the test browser</returns>
        /// <exception cref="AssertInconclusiveException">The test browser is not available</exception>
        public static BrowserCandidate GetCandidate()
        {
            BrowserCandidate? result     = null;
            var               cachePath  = BrowserInstaller.GetExecutablePath(BrowserInstaller.DefaultCacheDirectory);
            var               platform   = BrowserLocator.GetCurrentPlatform();
            var               candidates = BrowserLocator.GetCandidates(null, platform, Environment.GetEnvironmentVariable, cachePath)
                .Where(candidate => candidate.Source != BrowserSource.Installed)
                .ToList();

            try
            {
                result = BrowserLocator.Select(candidates, File.Exists);
            }
            catch (ConversionException ex)
            {
                Assert.Inconclusive(INSTALLHINT + ex.Message);
            }

            return result!;
        }

        /// <summary>
        /// Closes the shared host at the end of the tests of the assembly
        /// </summary>
        public static void CloseHost()
        {
            lock (_lock)
            {
                _host?.Dispose();
                _host = null;
            }
        }

        #endregion
    }
}
