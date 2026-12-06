using System.Globalization;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Events;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// The install-browser command: downloads the pinned build of chrome-headless-shell into the cache of the user, unless it
    /// is already there, and writes the path of its executable on the standard output
    /// </summary>
    internal static class InstallBrowserCommand
    {
        #region Methods

        /// <summary>
        /// Runs the installation
        /// </summary>
        /// <param name="streams">Standard streams: the path is written on the standard output as text</param>
        /// <param name="messages">Writer of the messages</param>
        /// <returns>Exit code of a successful installation; the errors are thrown</returns>
        /// <remarks>The download cannot be cancelled: Ctrl+C pressed a second time terminates the program.</remarks>
        /// <exception cref="ConversionException">The download failed (<see cref="ConversionError.BrowserDownloadFailed"/>)</exception>
        public static async Task<ExitCode> RunAsync(StandardStreams streams, MessageWriter messages)
        {
            var path = BrowserInstaller.GetInstalledPath();

            if (path != null)
            {
                messages.Write(MessageLevel.Information, string.Format(CultureInfo.CurrentCulture, CliMessages.InstallAlreadyInstalled,
                    BrowserInstaller.BUILDID, path));
            }
            else
            {
                messages.Write(MessageLevel.Information, string.Format(CultureInfo.CurrentCulture, CliMessages.InstallDownloading,
                    BrowserInstaller.BUILDID, BrowserInstaller.DefaultCacheDirectory));

                path = await BrowserInstaller.InstallAsync().ConfigureAwait(false);

                messages.Write(MessageLevel.Information, string.Format(CultureInfo.CurrentCulture, CliMessages.InstallCompleted,
                    BrowserInstaller.BUILDID));
            }

            streams.OutputWriter.WriteLine(path);
            streams.OutputWriter.Flush();

            return ExitCode.Success;
        }

        #endregion
    }
}
