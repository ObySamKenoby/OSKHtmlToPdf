using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Browser
{
    /// <summary>
    /// Downloads the build of chrome-headless-shell pinned by the library into a cache of the user, where
    /// <see cref="BrowserHost"/> looks for it
    /// </summary>
    /// <remarks>
    /// The library never downloads the browser on its own: the download happens only when <see cref="InstallAsync"/> is called
    /// (by the install-browser command of the command line program).
    /// </remarks>
    public static class BrowserInstaller
    {
        #region Constants

        /// <summary>
        /// Build of chrome-headless-shell (Chrome for Testing) pinned by the library, updated with each release after the tests
        /// </summary>
        public const string BUILDID = "158.0.8127.107";

        private const string CACHEFOLDER    = "OSKHtmlToPdf";
        private const string BROWSERSFOLDER = "Browsers";

        #endregion

        #region Properties

        /// <summary>
        /// Default cache: OSKHtmlToPdf/Browsers in the local application data of the user (on Windows
        /// <c>%LOCALAPPDATA%\OSKHtmlToPdf\Browsers</c>, on Linux <c>~/.local/share/OSKHtmlToPdf/Browsers</c>)
        /// </summary>
        /// <remarks>
        /// The folder of the local application data is read without checking that it exists: on Linux and macOS it may be
        /// missing for a new user (e.g. ~/.local/share), and the check would return an empty path, so the cache would be
        /// relative to the current folder. The installation creates the missing folders.
        /// </remarks>
        public static string DefaultCacheDirectory
            => Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
                CACHEFOLDER, BROWSERSFOLDER);

        #endregion

        #region Methods

        /// <summary>
        /// Downloads the pinned build of chrome-headless-shell into the cache, unless it is already there
        /// </summary>
        /// <param name="cacheDirectory">Cache folder; null for <see cref="DefaultCacheDirectory"/></param>
        /// <returns>Full path of the executable</returns>
        /// <remarks>The download takes some seconds and cannot be cancelled.</remarks>
        /// <exception cref="ConversionException">
        /// The download failed (<see cref="ConversionError.BrowserDownloadFailed"/>)
        /// </exception>
        public static async Task<string> InstallAsync(string? cacheDirectory = null)
        {
            string result;
            var    directory = cacheDirectory ?? DefaultCacheDirectory;

            try
            {
                Directory.CreateDirectory(directory);

                var installed = await CreateFetcher(directory).DownloadAsync(BUILDID).ConfigureAwait(false);
                result        = installed.GetExecutablePath();
            }
            catch (Exception ex)
            {
                throw new ConversionException(ConversionError.BrowserDownloadFailed,
                    string.Format(CultureInfo.CurrentCulture, Messages.BrowserDownloadFailed, BUILDID, directory, ex.Message), ex);
            }

            return result;
        }

        /// <inheritdoc cref="InstallAsync(string?)"/>
        public static string Install(string? cacheDirectory = null)
            => InstallAsync(cacheDirectory).ConfigureAwait(false).GetAwaiter().GetResult();

        /// <summary>
        /// Returns the path of the pinned build of chrome-headless-shell, if it is installed in the cache
        /// </summary>
        /// <param name="cacheDirectory">Cache folder; null for <see cref="DefaultCacheDirectory"/></param>
        /// <returns>Full path of the executable; null if not installed</returns>
        public static string? GetInstalledPath(string? cacheDirectory = null)
        {
            var path = GetExecutablePath(cacheDirectory ?? DefaultCacheDirectory);

            return File.Exists(path) ? path : null;
        }

        /// <summary>
        /// Returns the path that the executable of the pinned build has in the cache, whether installed or not
        /// </summary>
        /// <param name="cacheDirectory">Cache folder</param>
        /// <returns>Full path of the executable</returns>
        internal static string GetExecutablePath(string cacheDirectory)
            => CreateFetcher(cacheDirectory).GetExecutablePath(BUILDID);

        /// <summary>
        /// Creates the downloader of chrome-headless-shell for the current operating system
        /// </summary>
        /// <param name="cacheDirectory">Cache folder</param>
        /// <returns>Downloader</returns>
        private static BrowserFetcher CreateFetcher(string cacheDirectory)
        {
            var options = new BrowserFetcherOptions
            {
                Browser = SupportedBrowser.ChromeHeadlessShell,
                Path    = cacheDirectory,
            };

            return new BrowserFetcher(options);
        }

        #endregion
    }
}
