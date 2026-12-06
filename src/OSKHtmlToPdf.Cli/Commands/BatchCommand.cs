using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Events;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// The batch mode of the pdf and image commands (--read-args-from-stdin): each line of the standard input is a conversion
    /// whose arguments are added after those of the command line, and every line is converted in turn with a single browser
    /// </summary>
    /// <remarks>
    /// A failed line does not stop the batch: its messages start with the number of the line, and the exit code is the one of
    /// the first failed line. The browser is started at the first line to convert, so a batch of invalid lines starts no
    /// browser; if it stops during the batch it is started again for the next line. A browser that cannot be started and
    /// Ctrl+C stop the batch. The options of the whole batch (<see cref="OptionDefinition.CommandLineOnly"/>) are accepted
    /// only on the command line, and the standard input and output cannot be used in the lines.
    /// </remarks>
    internal sealed class BatchCommand
    {
        #region Constants

        /// <summary>
        /// Size of the buffer used to read the lines of the standard input
        /// </summary>
        private const int LINEBUFFERSIZE = 4096;

        #endregion

        #region Fields

        private readonly IReadOnlyList<string> _arguments;
        private readonly CommandKind           _command;
        private readonly StandardStreams       _streams;
        private readonly MessageWriter         _messages;
        private readonly CancellationToken     _cancellationToken;
        private          BrowserHost?          _host;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the batch of a command line
        /// </summary>
        /// <param name="arguments">Arguments of the command line, to which the arguments of each line are added</param>
        /// <param name="command">Command of the command line: pdf or image</param>
        /// <param name="streams">Standard streams: the input carries the lines</param>
        /// <param name="messages">Writer of the messages of the batch</param>
        /// <param name="cancellationToken">Cancels the batch (Ctrl+C)</param>
        private BatchCommand(IReadOnlyList<string> arguments, CommandKind command, StandardStreams streams, MessageWriter messages,
            CancellationToken cancellationToken)
        {
            _arguments         = arguments;
            _command           = command;
            _streams           = streams;
            _messages          = messages;
            _cancellationToken = cancellationToken;
            _host              = null;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Runs the batch: reads the lines of the standard input and converts them in turn, then writes the summary
        /// </summary>
        /// <param name="arguments">Arguments of the command line</param>
        /// <param name="commandLine">Command line of the pdf or image command, with --read-args-from-stdin</param>
        /// <param name="streams">Standard streams: the input carries the lines</param>
        /// <param name="messages">Writer of the messages</param>
        /// <param name="cancellationToken">Cancels the batch (Ctrl+C)</param>
        /// <returns><see cref="ExitCode.Success"/> if every line is converted, <see cref="ExitCode.Cancelled"/> after Ctrl+C,
        /// <see cref="ExitCode.BrowserUnavailable"/> if the browser cannot be started, otherwise the exit code of the first
        /// failed line</returns>
        /// <exception cref="CommandLineException">An input or an output is written on the command line</exception>
        public static async Task<ExitCode> RunAsync(IReadOnlyList<string> arguments, ParsedCommandLine commandLine,
            StandardStreams streams, MessageWriter messages, CancellationToken cancellationToken)
        {
            CheckCommandLine(commandLine);

            var batch = new BatchCommand(arguments, commandLine.Command, streams, messages, cancellationToken);

            return await batch.RunLinesAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// Checks that the command line has no positional argument: the inputs and the output are written in the lines
        /// </summary>
        /// <param name="commandLine">Command line of the batch</param>
        /// <exception cref="CommandLineException">An input, an output or a keyword is written on the command line</exception>
        internal static void CheckCommandLine(ParsedCommandLine commandLine)
        {
            if (commandLine.Positionals.Count > 0)
            {
                throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.BatchArgumentOnCommandLine,
                    commandLine.Positionals[0].Location));
            }
        }

        /// <summary>
        /// Checks the arguments of a line, read alone after the command: no option of the whole batch and no standard input
        /// or output
        /// </summary>
        /// <param name="command">Command of the batch</param>
        /// <param name="lineArguments">Arguments of the line</param>
        /// <exception cref="CommandLineException">The line is not valid alone, or contains an option of the whole batch or
        /// "-" as input or output</exception>
        internal static void CheckLine(CommandKind command, IReadOnlyList<string> lineArguments)
        {
            var arguments = new[] { CommandLineParser.GetCommandName(command) }.Concat(lineArguments).ToList();
            var line      = CommandLineParser.Parse(arguments);
            var option    = line.GetAllOptions().FirstOrDefault(value => value.Definition.CommandLineOnly);

            if (option != null)
            {
                throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.BatchOptionNotInLine,
                    option.Definition.DisplayName));
            }

            if (line.Positionals.Any(positional => positional.Location == ConversionCommand.STANDARDSTREAM))
            {
                throw new CommandLineException(CliMessages.BatchStandardStreamInLine);
            }
        }

        /// <summary>
        /// Reads the lines and converts them in turn, then closes the browser and writes the summary
        /// </summary>
        /// <returns>Exit code of the batch</returns>
        private async Task<ExitCode> RunLinesAsync()
        {
            var result         = ExitCode.Success;
            var lineNumber     = 0;
            var conversions    = 0;
            var failures       = 0;
            var browserStopped = false;

            try
            {
                // The lines are in UTF-8; a byte order mark, also of another Unicode encoding, is tolerated
                using (var reader = new StreamReader(_streams.Input, new UTF8Encoding(false), true, LINEBUFFERSIZE, true))
                {
                    var line = await ReadLineAsync(reader, _cancellationToken).ConfigureAwait(false);

                    while (line != null && !browserStopped)
                    {
                        lineNumber++;

                        var lineMessages = _messages.ForLine(lineNumber);
                        var lineResult   = await RunLineAsync(line, lineMessages).ConfigureAwait(false);

                        if (lineResult != null)
                        {
                            conversions++;

                            if (lineResult != ExitCode.Success)
                            {
                                failures++;

                                if (result == ExitCode.Success)
                                {
                                    result = lineResult.Value;
                                }

                                browserStopped = lineResult == ExitCode.BrowserUnavailable;
                            }
                        }

                        if (browserStopped)
                        {
                            // The next lines would fail in the same way
                            result = ExitCode.BrowserUnavailable;
                        }
                        else
                        {
                            line = await ReadLineAsync(reader, _cancellationToken).ConfigureAwait(false);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _messages.Write(MessageLevel.Error, CliMessages.Cancelled);
                result = ExitCode.Cancelled;
            }
            finally
            {
                await CloseBrowserAsync().ConfigureAwait(false);
            }

            var summary = string.Format(CultureInfo.CurrentCulture, CliMessages.BatchSummary, conversions, failures);

            _messages.Write(failures > 0 || result != ExitCode.Success ? MessageLevel.Error : MessageLevel.Information, summary);

            return result;
        }

        /// <summary>
        /// Converts a line, reporting its errors with its number
        /// </summary>
        /// <param name="line">Line of the standard input</param>
        /// <param name="lineMessages">Writer of the messages of the line</param>
        /// <returns>Exit code of the line; null for an empty line or a comment. <see cref="ExitCode.BrowserUnavailable"/> only
        /// when the browser cannot be started</returns>
        /// <exception cref="OperationCanceledException">The batch was cancelled (Ctrl+C)</exception>
        private async Task<ExitCode?> RunLineAsync(string line, MessageWriter lineMessages)
        {
            ExitCode? result = null;

            try
            {
                var lineArguments = BatchLineSplitter.Split(line);

                if (lineArguments.Count > 0)
                {
                    result = await ConvertLineAsync(lineArguments, lineMessages).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                result = Program.ReportError(ex, lineMessages);

                if (result == ExitCode.BrowserUnavailable && _host != null)
                {
                    // Only the start of the browser gives this code: once started, a lost browser is a failed conversion
                    result = ExitCode.ConversionFailed;
                }
            }

            return result;
        }

        /// <summary>
        /// Converts the arguments of a line added after those of the command line, with the browser of the batch
        /// </summary>
        /// <param name="lineArguments">Arguments of the line</param>
        /// <param name="lineMessages">Writer of the messages of the line</param>
        /// <returns>Exit code of a conversion whose result is written</returns>
        /// <exception cref="CommandLineException">The line is not valid</exception>
        /// <exception cref="ArgumentException">An option is not valid; the message is localized</exception>
        /// <exception cref="ConversionException">The browser is not available, or the conversion failed</exception>
        /// <exception cref="OperationCanceledException">The batch was cancelled</exception>
        private async Task<ExitCode> ConvertLineAsync(IReadOnlyList<string> lineArguments, MessageWriter lineMessages)
        {
            CheckLine(_command, lineArguments);

            var commandLine = CommandLineParser.Parse(_arguments.Concat(lineArguments).ToList());
            var conversion  = _command == CommandKind.Pdf
                ? PdfCommand.Prepare(commandLine, PdfCommand.CreateSettings(commandLine), _streams, lineMessages, _cancellationToken)
                : ImageCommand.Prepare(commandLine, _streams, lineMessages, _cancellationToken);
            var host        = await GetBrowserAsync(conversion.Browser, lineMessages).ConfigureAwait(false);

            return await ConversionCommand.RunConversionAsync(conversion, host, lineMessages).ConfigureAwait(false);
        }

        /// <summary>
        /// Gets the browser of the batch: started at the first conversion, and started again if it is no longer running. The
        /// options of the browser are the same for every line, because they are accepted only on the command line
        /// </summary>
        /// <param name="browserOptions">Options of the browser of the line, already validated</param>
        /// <param name="lineMessages">Writer of the messages of the line</param>
        /// <returns>Running browser</returns>
        /// <exception cref="ConversionException">The browser cannot be started</exception>
        /// <exception cref="OperationCanceledException">The batch was cancelled</exception>
        private async Task<BrowserHost> GetBrowserAsync(BrowserOptions browserOptions, MessageWriter lineMessages)
        {
            if (_host != null && !_host.IsConnected)
            {
                lineMessages.Write(MessageLevel.Warning, CliMessages.BatchBrowserRestarting);
                await CloseBrowserAsync().ConfigureAwait(false);
            }

            if (_host == null)
            {
                _host = await ConversionCommand.LaunchBrowserAsync(browserOptions, _messages, _cancellationToken).ConfigureAwait(false);
            }

            return _host;
        }

        /// <summary>
        /// Closes every process of the browser of the batch, if started
        /// </summary>
        /// <returns>Task of the closing</returns>
        private async Task CloseBrowserAsync()
        {
            if (_host != null)
            {
                await _host.DisposeAsync().ConfigureAwait(false);
                _host = null;
            }
        }

        /// <summary>
        /// Reads the next line of the standard input; Ctrl+C stops also the wait for a line
        /// </summary>
        /// <param name="reader">Reader of the standard input</param>
        /// <param name="cancellationToken">Cancels the wait (Ctrl+C)</param>
        /// <returns>Line read, without the terminator; null at the end of the standard input</returns>
        /// <exception cref="OperationCanceledException">The batch was cancelled</exception>
        private static async Task<string?> ReadLineAsync(TextReader reader, CancellationToken cancellationToken)
        {
            string? result;

            cancellationToken.ThrowIfCancellationRequested();

            using (var waitCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                var readTask = reader.ReadLineAsync();

                // The read of the standard input cannot be cancelled: after Ctrl+C it is abandoned, and the program ends
                await Task.WhenAny(readTask, Task.Delay(Timeout.Infinite, waitCancellation.Token)).ConfigureAwait(false);
                waitCancellation.Cancel();
                cancellationToken.ThrowIfCancellationRequested();

                result = await readTask.ConfigureAwait(false);
            }

            return result;
        }

        #endregion
    }
}
