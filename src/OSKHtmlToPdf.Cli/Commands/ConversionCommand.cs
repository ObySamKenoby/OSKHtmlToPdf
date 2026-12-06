using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// Parts shared by the conversion commands (pdf and image): origins of the inputs, proxy exceptions and cookie file, start
    /// and closing of the browser, messages, phases and progress of the conversion, output on a file or on the standard
    /// output
    /// </summary>
    internal static class ConversionCommand
    {
        #region Constants

        /// <summary>
        /// Positional argument that stands for the standard input (as input) or the standard output (as output)
        /// </summary>
        public const string STANDARDSTREAM = "-";

        /// <summary>
        /// Size of the buffer used to read the standard input
        /// </summary>
        private const int INPUTBUFFERSIZE = 81920;

        /// <summary>
        /// Major version at the start of a browser version, e.g. 158 in "HeadlessChrome/158.0.8127.36" or "158.0.8127.36"
        /// </summary>
        private const string MAJORVERSIONPATTERN = @"(\d+)\.\d+";

        #endregion

        #region Methods

        #region Settings

        /// <summary>
        /// Adds the hosts of --bypass-proxy-for to the proxy, after every option, so that they can be written before or after
        /// --proxy
        /// </summary>
        /// <param name="settings">Settings of the command</param>
        /// <exception cref="CommandLineException">--bypass-proxy-for is given without --proxy</exception>
        internal static void ApplyProxyBypassList(ConversionCommandSettings settings)
        {
            if (settings.ProxyBypassList.Count > 0)
            {
                var proxy = settings.Network.Proxy;

                if (proxy == null)
                {
                    // Without --proxy the browser uses the proxy of the system, with the exceptions of the system
                    throw new CommandLineException(CliMessages.ProxyBypassWithoutProxy);
                }

                foreach (var rule in settings.ProxyBypassList)
                {
                    proxy.BypassList.Add(rule);
                }
            }
        }

        /// <summary>
        /// Adds to the network options the cookies of the file of --cookie-jar, before those of --cookie, so that a cookie of
        /// the command line replaces the one of the file with the same name, domain and path
        /// </summary>
        /// <param name="settings">Settings of the command</param>
        /// <exception cref="ArgumentException">The file cannot be read or is not a valid cookie file; the message is
        /// localized</exception>
        internal static void ReadCookieJar(ConversionCommandSettings settings)
        {
            if (settings.CookieJar != null)
            {
                IList<Cookie> cookies;

                try
                {
                    // A missing file gives no cookies: it is created after the conversion
                    cookies = CookieFile.Read(settings.CookieJar);
                }
                catch (Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException
                                           || ex is NotSupportedException || ex is System.Security.SecurityException)
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, CliMessages.CookieJarReadFailed,
                        settings.CookieJar, ex.Message), ex);
                }

                for (var index = 0; index < cookies.Count; index++)
                {
                    settings.Network.Cookies.Insert(index, cookies[index]);
                }
            }
        }

        #endregion

        #region Origins

        /// <summary>
        /// Creates the origin of an input of the command line: "-" for the standard input, a URL with the http, https or file
        /// scheme, otherwise the path of a local file; no URL is deduced from a text without scheme
        /// </summary>
        /// <param name="location">Input as written</param>
        /// <param name="encoding">Encoding of the local file or of the standard input; null to detect it</param>
        /// <param name="input">Standard input</param>
        /// <returns>Origin of the input</returns>
        /// <exception cref="CommandLineException">An encoding is given for a URL</exception>
        /// <exception cref="ArgumentException">The input is not a valid path or URL</exception>
        internal static HtmlSource CreateSource(string location, Encoding? encoding, Stream input)
        {
            HtmlSource result;

            if (location == STANDARDSTREAM)
            {
                // The relative resources of the standard input are resolved against the current folder
                result = HtmlSource.FromHtml(ReadInput(input, encoding), Directory.GetCurrentDirectory());
            }
            else
            {
                if (encoding != null && IsUrl(location))
                {
                    throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.EncodingNotForUrl, location));
                }

                result = CreateDocumentSource(location, encoding);
            }

            return result;
        }

        /// <summary>
        /// Creates the origin of a file or of a URL: a URL with the http, https or file scheme, otherwise the path of a local
        /// file; used for the inputs and for the header and footer documents, which cannot be the standard input
        /// </summary>
        /// <param name="location">Path or URL as written</param>
        /// <param name="encoding">Encoding of a local file; null to detect it. It is not used for a URL, so that the
        /// --encoding of an object that is a file does not prevent a header document that is a URL</param>
        /// <returns>Origin of the file or of the URL</returns>
        /// <exception cref="ArgumentException">The text is not a valid path or URL</exception>
        internal static HtmlSource CreateDocumentSource(string location, Encoding? encoding)
            => IsUrl(location) ? HtmlSource.FromUrl(location) : HtmlSource.FromFile(location, encoding);

        /// <summary>
        /// Reads the whole standard input as text
        /// </summary>
        /// <param name="input">Standard input; it is not closed</param>
        /// <param name="encoding">Encoding of the text; null for UTF-8, or for the encoding given by a byte order mark</param>
        /// <returns>Text read</returns>
        private static string ReadInput(Stream input, Encoding? encoding)
        {
            string result;

            using (var reader = new StreamReader(input, encoding ?? new UTF8Encoding(false), encoding == null, INPUTBUFFERSIZE, true))
            {
                result = reader.ReadToEnd();
            }

            return result;
        }

        /// <summary>
        /// Tells whether an input is a URL: it starts with http://, https:// or file://, ignoring case
        /// </summary>
        /// <param name="location">Input as written</param>
        /// <returns>True for a URL</returns>
        private static bool IsUrl(string location)
            => location.StartsWith(Uri.UriSchemeHttp + Uri.SchemeDelimiter, StringComparison.OrdinalIgnoreCase)
               || location.StartsWith(Uri.UriSchemeHttps + Uri.SchemeDelimiter, StringComparison.OrdinalIgnoreCase)
               || location.StartsWith(Uri.UriSchemeFile + Uri.SchemeDelimiter, StringComparison.OrdinalIgnoreCase);

        #endregion

        #region Conversion

        /// <summary>
        /// Starts the browser, writes the browser in use, runs the conversion and closes every process of the browser, also
        /// after an error, a timeout or Ctrl+C; writes the end of the conversion when it is successful
        /// </summary>
        /// <param name="conversion">Prepared conversion, with the options of the browser</param>
        /// <param name="messages">Writer of the messages</param>
        /// <param name="cancellationToken">Cancels the start of the browser</param>
        /// <returns>Exit code of the conversion</returns>
        /// <exception cref="ConversionException">The browser is not available, or the conversion failed</exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        internal static async Task<ExitCode> RunWithBrowserAsync(PreparedConversion conversion, MessageWriter messages,
            CancellationToken cancellationToken)
        {
            ExitCode result;
            var      host = await LaunchBrowserAsync(conversion.Browser, messages, cancellationToken).ConfigureAwait(false);

            try
            {
                result = await RunConversionAsync(conversion, host, messages).ConfigureAwait(false);
            }
            finally
            {
                await host.DisposeAsync().ConfigureAwait(false);
            }

            return result;
        }

        /// <summary>
        /// Starts the browser and writes the browser in use
        /// </summary>
        /// <param name="browserOptions">Options of the browser, already validated</param>
        /// <param name="messages">Writer of the messages</param>
        /// <param name="cancellationToken">Cancels the start of the browser</param>
        /// <returns>Started browser, to dispose</returns>
        /// <exception cref="ConversionException">The browser is not available</exception>
        /// <exception cref="OperationCanceledException">The start was cancelled</exception>
        internal static async Task<BrowserHost> LaunchBrowserAsync(BrowserOptions browserOptions, MessageWriter messages,
            CancellationToken cancellationToken)
        {
            var result = await BrowserHost.LaunchAsync(browserOptions, cancellationToken).ConfigureAwait(false);

            ReportBrowser(result, messages);

            return result;
        }

        /// <summary>
        /// Runs a prepared conversion with a started browser, and writes the end of the conversion when it is successful
        /// </summary>
        /// <param name="conversion">Prepared conversion</param>
        /// <param name="host">Started browser, left open</param>
        /// <param name="messages">Writer of the messages of the conversion</param>
        /// <returns>Exit code of the conversion</returns>
        /// <exception cref="ConversionException">The conversion failed</exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        internal static async Task<ExitCode> RunConversionAsync(PreparedConversion conversion, BrowserHost host, MessageWriter messages)
        {
            var result = await conversion.Convert(host).ConfigureAwait(false);

            if (result == ExitCode.Success)
            {
                messages.Write(MessageLevel.Information, CliMessages.ConversionDone);
            }

            return result;
        }

        /// <summary>
        /// Writes the messages, the phases and the progress of a conversion
        /// </summary>
        /// <param name="converter">Converter of the command</param>
        /// <param name="messages">Writer of the messages</param>
        internal static void AttachMessages(HtmlConverter converter, MessageWriter messages)
        {
            converter.Message         += (sender, e) => messages.Write(e.Level, e.Message);
            converter.PhaseChanged    += (sender, e) => messages.Write(MessageLevel.Information, GetPhaseText(e.Phase));
            converter.ProgressChanged += (sender, e) => WriteProgress(e, messages);
        }

        /// <summary>
        /// Runs the conversion towards the output: the standard output for "-", in binary and flushed at the end, otherwise
        /// the file
        /// </summary>
        /// <param name="output">Output as written: path of the file, or "-"</param>
        /// <param name="streams">Standard streams</param>
        /// <param name="convertToStream">Conversion towards a stream</param>
        /// <param name="convertToFile">Conversion towards a file</param>
        /// <returns>Task of the conversion</returns>
        internal static async Task ConvertToOutputAsync(string output, StandardStreams streams, Func<Stream, Task> convertToStream,
            Func<string, Task> convertToFile)
        {
            if (output == STANDARDSTREAM)
            {
                await convertToStream(streams.Output).ConfigureAwait(false);
                streams.Output.Flush();
            }
            else
            {
                await convertToFile(output).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Writes the cookies of the conversion to the file of --cookie-jar, in the Netscape format, replacing it
        /// </summary>
        /// <param name="path">Full path of the file; null if no cookie file is requested</param>
        /// <param name="cookies">Cookies of the conversion; null if they were not collected (the file is left unchanged)</param>
        /// <param name="messages">Writer of the messages, for the error</param>
        /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.ConversionFailed"/> if the file could not be
        /// written</returns>
        internal static ExitCode WriteCookieJar(string? path, IReadOnlyList<Cookie>? cookies, MessageWriter messages)
        {
            var result = ExitCode.Success;

            if (path != null && cookies != null)
            {
                result = WriteFile(path, () => CookieFile.Write(path, cookies), CliMessages.CookieJarWriteFailed, messages);
            }

            return result;
        }

        /// <summary>
        /// Writes a file besides the result after the conversion, reporting the error instead of throwing it, because the
        /// result is already written
        /// </summary>
        /// <param name="path">Full path of the file, for the message</param>
        /// <param name="write">Action that writes the file</param>
        /// <param name="errorFormat">Localized message of the error, with {0} = path and {1} = reason</param>
        /// <param name="messages">Writer of the messages, for the error</param>
        /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.ConversionFailed"/> if the file could not be
        /// written</returns>
        internal static ExitCode WriteFile(string path, Action write, string errorFormat, MessageWriter messages)
        {
            var result = ExitCode.Success;

            try
            {
                write();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException
                                       || ex is System.Security.SecurityException || ex is ArgumentException)
            {
                // ArgumentException: a cookie that cannot be written in the format (e.g. with a tab in the value)
                messages.Write(MessageLevel.Error, string.Format(CultureInfo.CurrentCulture, errorFormat, path, ex.Message));
                result = ExitCode.ConversionFailed;
            }

            return result;
        }

        #endregion

        #region Browser, phases and progress

        /// <summary>
        /// Gets the major version of a browser version
        /// </summary>
        /// <param name="version">Version as reported by the browser (e.g. "HeadlessChrome/158.0.8127.36") or build number</param>
        /// <returns>Major version; null if the text has no version number</returns>
        internal static int? GetMajorVersion(string version)
        {
            int? result = null;
            var  match  = Regex.Match(version, MAJORVERSIONPATTERN);

            if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major))
            {
                result = major;
            }

            return result;
        }

        /// <summary>
        /// Describes the progress of a phase with several objects, e.g. "Loading pages: 2 of 5"
        /// </summary>
        /// <param name="e">Progress of the conversion</param>
        /// <returns>Localized description; null at the start of a phase and for the phases with a single object, whose start
        /// is already written</returns>
        internal static string? GetProgressText(ProgressChangedEventArgs e)
        {
            string? result = null;

            if (e.TotalObjects > 1 && e.CompletedObjects > 0)
            {
                result = string.Format(CultureInfo.CurrentCulture, CliMessages.PhaseProgress, GetPhaseText(e.Phase),
                    e.CompletedObjects, e.TotalObjects);
            }

            return result;
        }

        /// <summary>
        /// Writes the browser in use and warns if its major version differs from the tested build
        /// </summary>
        /// <param name="host">Started browser</param>
        /// <param name="messages">Writer of the messages</param>
        private static void ReportBrowser(BrowserHost host, MessageWriter messages)
        {
            messages.Write(MessageLevel.Information, string.Format(CultureInfo.CurrentCulture, CliMessages.BrowserUsed,
                host.Version, host.ExecutablePath, GetSourceText(host.Source)));

            var majorVersion = GetMajorVersion(host.Version);

            if (majorVersion != null && majorVersion != GetMajorVersion(BrowserInstaller.BUILDID))
            {
                messages.Write(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, CliMessages.BrowserVersionMismatch,
                    host.Version, BrowserInstaller.BUILDID));
            }
        }

        /// <summary>
        /// Describes where the browser was found
        /// </summary>
        /// <param name="source">Where the browser was found</param>
        /// <returns>Localized description</returns>
        private static string GetSourceText(BrowserSource source)
        {
            string result;

            switch (source)
            {
                case BrowserSource.ExplicitPath:
                    result = CliMessages.BrowserSourceExplicitPath;
                    break;
                case BrowserSource.EnvironmentVariable:
                    result = string.Format(CultureInfo.CurrentCulture, CliMessages.BrowserSourceEnvironmentVariable,
                        BrowserOptions.EXECUTABLEPATHVARIABLE);
                    break;
                case BrowserSource.Cache:
                    result = CliMessages.BrowserSourceCache;
                    break;
                default:
                    result = CliMessages.BrowserSourceInstalled;
                    break;
            }

            return result;
        }

        /// <summary>
        /// Writes the progress of a phase with several objects at the information level
        /// </summary>
        /// <param name="e">Progress of the conversion</param>
        /// <param name="messages">Writer of the messages</param>
        private static void WriteProgress(ProgressChangedEventArgs e, MessageWriter messages)
        {
            var text = GetProgressText(e);

            if (text != null)
            {
                messages.Write(MessageLevel.Information, text);
            }
        }

        /// <summary>
        /// Describes a phase of the conversion
        /// </summary>
        /// <param name="phase">Phase of the conversion</param>
        /// <returns>Localized description</returns>
        private static string GetPhaseText(ConversionPhase phase)
        {
            string result;

            switch (phase)
            {
                case ConversionPhase.LoadingPages:
                    result = CliMessages.PhaseLoadingPages;
                    break;
                case ConversionPhase.LoadingHeadersAndFooters:
                    result = CliMessages.PhaseLoadingHeadersAndFooters;
                    break;
                case ConversionPhase.ResolvingLinks:
                    result = CliMessages.PhaseResolvingLinks;
                    break;
                case ConversionPhase.PrintingPages:
                    result = CliMessages.PhasePrintingPages;
                    break;
                case ConversionPhase.PrintingTableOfContents:
                    result = CliMessages.PhasePrintingTableOfContents;
                    break;
                case ConversionPhase.PrintingHeadersAndFooters:
                    result = CliMessages.PhasePrintingHeadersAndFooters;
                    break;
                case ConversionPhase.CapturingImage:
                    result = CliMessages.PhaseCapturingImage;
                    break;
                default:
                    result = CliMessages.PhaseComposingDocument;
                    break;
            }

            return result;
        }

        #endregion

        #endregion
    }
}
