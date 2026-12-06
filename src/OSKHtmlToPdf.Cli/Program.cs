using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OSKHelpers.Logging;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Commands;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Events;

namespace OSKHtmlToPdf.Cli
{
    /// <summary>
    /// Entry point of the oskhtmltopdf command line program
    /// </summary>
    internal static class Program
    {
        #region Constants

        /// <summary>
        /// Separator of the build metadata in the informational version (e.g. "0.1.0+0d23181...")
        /// </summary>
        private const char VERSIONMETADATASEPARATOR = '+';

        #endregion

        #region Methods

        /// <summary>
        /// Runs the program with the given command line arguments on the console streams
        /// </summary>
        /// <param name="args">Command line arguments</param>
        /// <returns>Exit code of the program (<see cref="ExitCode"/>)</returns>
        /// <remarks>
        /// The first Ctrl+C cancels the command and lets it close the browser; a second Ctrl+C terminates the program at once.
        /// </remarks>
        private static int Main(string[] args)
        {
            ExitCode result;

            using (var cancellation = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler cancelHandler = (sender, e) =>
                {
                    e.Cancel = !cancellation.IsCancellationRequested;
                    cancellation.Cancel();
                };

                Console.CancelKeyPress += cancelHandler;

                try
                {
                    var streams = new StandardStreams(Console.OpenStandardInput(), Console.OpenStandardOutput(), Console.Out, Console.Error);

                    result = RunAsync(args, streams, cancellation.Token).ConfigureAwait(false).GetAwaiter().GetResult();
                }
                finally
                {
                    Console.CancelKeyPress -= cancelHandler;
                }
            }

            return (int)result;
        }

        /// <summary>
        /// Runs the program: reads the command line, runs the command and turns every error into a message on the standard
        /// error and an exit code
        /// </summary>
        /// <param name="args">Command line arguments</param>
        /// <param name="streams">Standard streams</param>
        /// <param name="cancellationToken">Cancels the command</param>
        /// <returns>Exit code of the program</returns>
        /// <remarks>
        /// The language given with --language is applied to the current thread and as default of the new threads, and restored
        /// at the end, so that the tests can run the program several times in the same process.
        /// </remarks>
        internal static async Task<ExitCode> RunAsync(IReadOnlyList<string> args, StandardStreams streams,
            CancellationToken cancellationToken)
        {
            ExitCode result;
            var      previousCulture        = CultureInfo.CurrentUICulture;
            var      previousDefaultCulture = CultureInfo.DefaultThreadCurrentUICulture;

            // Until the common options are read, the errors are written with the default log level and no log file
            var messages = new MessageWriter(streams.Error, LogLevel.Info, null);

            try
            {
                RegisterEncodings();
                ApplyLanguage(args);

                var commandLine = CommandLineParser.Parse(args);
                var settings    = ReadProgramSettings(commandLine);

                messages = new MessageWriter(streams.Error, settings.LogLevel, settings.LogPath);
                result   = await RunCommandAsync(args, commandLine, settings, streams, messages, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                result = ReportError(ex, messages);
            }
            finally
            {
                CultureInfo.CurrentUICulture              = previousCulture;
                CultureInfo.DefaultThreadCurrentUICulture = previousDefaultCulture;
            }

            return result;
        }

        /// <summary>
        /// Writes the message of an error of a command and gets its exit code; used also for each line of the batch mode
        /// </summary>
        /// <param name="exception">Error of the command</param>
        /// <param name="messages">Writer of the messages</param>
        /// <returns>Exit code of the error: <see cref="ExitCode.InvalidCommandLine"/> for the command line and the options,
        /// the code of the cause for a conversion, <see cref="ExitCode.Cancelled"/> for Ctrl+C, otherwise
        /// <see cref="ExitCode.ConversionFailed"/></returns>
        internal static ExitCode ReportError(Exception exception, MessageWriter messages)
        {
            ExitCode result;

            if (exception is CommandLineException)
            {
                messages.Write(MessageLevel.Error, string.Format(CultureInfo.CurrentCulture, CliMessages.CommandLineErrorWithHint,
                    exception.Message));
                result = ExitCode.InvalidCommandLine;
            }
            else if (exception is ArgumentException)
            {
                // Options rejected by the validation of the library, with a localized message
                messages.Write(MessageLevel.Error, exception.Message);
                result = ExitCode.InvalidCommandLine;
            }
            else if (exception is ConversionException conversionException)
            {
                messages.Write(MessageLevel.Error, conversionException.Message);
                result = GetExitCode(conversionException.Error);
            }
            else if (exception is OperationCanceledException)
            {
                messages.Write(MessageLevel.Error, CliMessages.Cancelled);
                result = ExitCode.Cancelled;
            }
            else
            {
                messages.WriteUnexpectedError(exception);
                result = ExitCode.ConversionFailed;
            }

            return result;
        }

        /// <summary>
        /// Gets the exit code of a failed conversion
        /// </summary>
        /// <param name="error">Cause of the failure</param>
        /// <returns><see cref="ExitCode.BrowserUnavailable"/> when no browser could be used, otherwise
        /// <see cref="ExitCode.ConversionFailed"/></returns>
        internal static ExitCode GetExitCode(ConversionError error)
        {
            ExitCode result;

            switch (error)
            {
                case ConversionError.BrowserNotFound:
                case ConversionError.BrowserLaunchFailed:
                case ConversionError.BrowserDownloadFailed:
                    result = ExitCode.BrowserUnavailable;
                    break;
                default:
                    result = ExitCode.ConversionFailed;
                    break;
            }

            return result;
        }

        /// <summary>
        /// Runs the command, or shows the help (of the command, if given), the version or the license when requested; with
        /// --read-args-from-stdin the pdf and image commands run the batch mode, unless --dump-default-toc-xsl replaces the
        /// conversion
        /// </summary>
        /// <param name="args">Command line arguments, to which the batch mode adds the arguments of each line</param>
        /// <param name="commandLine">Command line</param>
        /// <param name="settings">Settings of the program</param>
        /// <param name="streams">Standard streams</param>
        /// <param name="messages">Writer of the messages</param>
        /// <param name="cancellationToken">Cancels the command</param>
        /// <returns>Exit code of a successful command; the errors are thrown</returns>
        /// <exception cref="CommandLineException">No command given</exception>
        private static async Task<ExitCode> RunCommandAsync(IReadOnlyList<string> args, ParsedCommandLine commandLine,
            ProgramSettings settings, StandardStreams streams, MessageWriter messages, CancellationToken cancellationToken)
        {
            ExitCode result;

            if (settings.ShowHelp)
            {
                HelpWriter.Write(streams.OutputWriter, commandLine.Command);
                streams.OutputWriter.Flush();
                result = ExitCode.Success;
            }
            else if (settings.ShowVersion)
            {
                streams.OutputWriter.WriteLine(string.Format(CultureInfo.CurrentCulture, CliMessages.VersionText,
                    GetProgramVersion(), BrowserInstaller.BUILDID));
                streams.OutputWriter.Flush();
                result = ExitCode.Success;
            }
            else if (settings.ShowLicense)
            {
                LicenseWriter.Write(streams.OutputWriter);
                streams.OutputWriter.Flush();
                result = ExitCode.Success;
            }
            else if (commandLine.HasOption(OptionTable.ReadArgumentsFromStandardInput)
                     && !commandLine.HasOption(OptionTable.DumpDefaultTocStyleSheet))
            {
                result = await BatchCommand.RunAsync(args, commandLine, streams, messages, cancellationToken).ConfigureAwait(false);
            }
            else if (commandLine.Command == CommandKind.Pdf)
            {
                result = await PdfCommand.RunAsync(commandLine, streams, messages, cancellationToken).ConfigureAwait(false);
            }
            else if (commandLine.Command == CommandKind.Image)
            {
                result = await ImageCommand.RunAsync(commandLine, streams, messages, cancellationToken).ConfigureAwait(false);
            }
            else if (commandLine.Command == CommandKind.InstallBrowser)
            {
                result = await InstallBrowserCommand.RunAsync(streams, messages).ConfigureAwait(false);
            }
            else
            {
                throw new CommandLineException(CliMessages.CommandMissing);
            }

            return result;
        }

        /// <summary>
        /// Applies the language given with --language before reading the rest of the command line, so that also its errors are
        /// in that language
        /// </summary>
        /// <param name="args">Command line arguments</param>
        /// <exception cref="CommandLineException">The language is not supported</exception>
        private static void ApplyLanguage(IReadOnlyList<string> args)
        {
            var value = CommandLineParser.FindLastValue(args, OptionTable.Language);

            if (value != null)
            {
                var settings = new ProgramSettings();

                OptionTable.Language.Apply(settings, new[] { value });

                if (settings.Language != null)
                {
                    CultureInfo.CurrentUICulture              = settings.Language;
                    CultureInfo.DefaultThreadCurrentUICulture = settings.Language;
                }
            }
        }

        /// <summary>
        /// Reads the settings of the program from the common options
        /// </summary>
        /// <param name="commandLine">Command line</param>
        /// <returns>Settings of the program</returns>
        /// <exception cref="CommandLineException">A value is not valid</exception>
        private static ProgramSettings ReadProgramSettings(ParsedCommandLine commandLine)
        {
            var result = new ProgramSettings();

            foreach (var option in commandLine.Options)
            {
                option.Definition.Apply(result, option.Values);
            }

            return result;
        }

        /// <summary>
        /// Makes the code pages available to --encoding on .NET, where only Unicode, ASCII and ISO-8859-1 are built in; on
        /// .NET Framework they are always available
        /// </summary>
        private static void RegisterEncodings()
        {
#if NET
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
        }

        /// <summary>
        /// Gets the version of the program, without the build metadata
        /// </summary>
        /// <returns>Version of the program (e.g. "0.1.0")</returns>
        private static string GetProgramVersion()
        {
            var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                          ?? typeof(Program).Assembly.GetName().Version?.ToString()
                          ?? string.Empty;

            return version.Split(VERSIONMETADATASEPARATOR)[0];
        }

        #endregion
    }
}
