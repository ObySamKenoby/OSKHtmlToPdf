using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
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
    /// The image command: builds the options of the image from the command line, starts the browser and converts the page to
    /// an image file or to the standard output
    /// </summary>
    /// <remarks>
    /// Syntax: <c>image [options] input output</c>. The format is the one of --format, otherwise the one of the extension of
    /// the output; the standard output without --format receives a PNG image.
    /// </remarks>
    internal static class ImageCommand
    {
        #region Constants

        /// <summary>
        /// Number of positional arguments of the command: input and output
        /// </summary>
        private const int POSITIONALCOUNT = 2;

        #endregion

        #region Methods

        /// <summary>
        /// Runs the command: settings, validation, browser and conversion
        /// </summary>
        /// <param name="commandLine">Command line of the image command</param>
        /// <param name="streams">Standard streams: the input for "-" as input, the output for "-" as output</param>
        /// <param name="messages">Writer of the messages</param>
        /// <param name="cancellationToken">Cancels the conversion (Ctrl+C)</param>
        /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.ConversionFailed"/> if the image was written but the
        /// cookie file was not; the other errors are thrown</returns>
        /// <exception cref="CommandLineException">The command line is not valid</exception>
        /// <exception cref="ArgumentException">An option is not valid; the message is localized</exception>
        /// <exception cref="ConversionException">The browser is not available, or the conversion failed</exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        public static Task<ExitCode> RunAsync(ParsedCommandLine commandLine, StandardStreams streams, MessageWriter messages,
            CancellationToken cancellationToken)
        {
            var conversion = Prepare(commandLine, streams, messages, cancellationToken);

            return ConversionCommand.RunWithBrowserAsync(conversion, messages, cancellationToken);
        }

        /// <summary>
        /// Prepares the conversion without starting the browser: settings, output, warning on the quality, cookie file and
        /// validation, so that the invalid options are reported before the browser is started
        /// </summary>
        /// <param name="commandLine">Command line of the image command</param>
        /// <param name="streams">Standard streams: the input for "-" as input, the output for "-" as output</param>
        /// <param name="messages">Writer of the messages of the conversion</param>
        /// <param name="cancellationToken">Cancels the conversion (Ctrl+C)</param>
        /// <returns>Conversion ready to run with a started browser; it returns <see cref="ExitCode.Success"/>, or
        /// <see cref="ExitCode.ConversionFailed"/> if the image was written but the cookie file was not</returns>
        /// <exception cref="CommandLineException">The command line is not valid</exception>
        /// <exception cref="ArgumentException">An option is not valid; the message is localized</exception>
        internal static PreparedConversion Prepare(ParsedCommandLine commandLine, StandardStreams streams, MessageWriter messages,
            CancellationToken cancellationToken)
        {
            var settings = CreateSettings(commandLine, streams.Input);
            var output   = GetOutput(commandLine);
            var warning  = GetQualityWarning(settings);

            ConversionCommand.ReadCookieJar(settings);

            if (warning != null)
            {
                messages.Write(MessageLevel.Warning, warning);
            }

            settings.Image.Validate();
            settings.Browser.Validate();

            return new PreparedConversion(settings.Browser,
                host => ConvertWithBrowserAsync(host, settings, output, streams, messages, cancellationToken));
        }

        /// <summary>
        /// Gets the output, the second positional argument
        /// </summary>
        /// <param name="commandLine">Command line of the image command</param>
        /// <returns>Path of the image file, or "-" for the standard output</returns>
        /// <exception cref="CommandLineException">Input or output missing, or more than two positional arguments</exception>
        internal static string GetOutput(ParsedCommandLine commandLine)
        {
            CheckPositionals(commandLine);

            return commandLine.Positionals[POSITIONALCOUNT - 1].Location;
        }

        /// <summary>
        /// Creates the settings of the command: the origin of the input with --encoding, then every option, the exceptions of
        /// the proxy and the format
        /// </summary>
        /// <param name="commandLine">Command line of the image command</param>
        /// <param name="input">Standard input, read for the input "-"</param>
        /// <returns>Settings of the command, not yet validated</returns>
        /// <exception cref="CommandLineException">
        /// Input or output missing, more than two positional arguments, a value is not valid, --encoding is given for a URL,
        /// --bypass-proxy-for is given without --proxy, or the format cannot be deduced from the output
        /// </exception>
        /// <exception cref="ArgumentException">The input is not a valid path or URL</exception>
        internal static ImageCommandSettings CreateSettings(ParsedCommandLine commandLine, Stream input)
        {
            var output         = GetOutput(commandLine);
            var sourceSettings = new SourceSettings();

            // The origin is created with the options that affect it, then the settings receive every option
            foreach (var option in commandLine.Options)
            {
                option.Definition.Apply(sourceSettings, option.Values);
            }

            var source = ConversionCommand.CreateSource(commandLine.Positionals[0].Location, sourceSettings.Encoding, input);
            var result = new ImageCommandSettings(source);

            foreach (var option in commandLine.Options)
            {
                option.Definition.Apply(result, option.Values);
            }

            ConversionCommand.ApplyProxyBypassList(result);

            result.Image.Format = result.Format ?? GetOutputFormat(output);

            return result;
        }

        /// <summary>
        /// Gets the format of the image from the output, when --format is not given: PNG for the standard output, otherwise
        /// the format of the extension of the file
        /// </summary>
        /// <param name="output">Output as written: path of the file, or "-"</param>
        /// <returns>Format of the image</returns>
        /// <exception cref="CommandLineException">The extension is missing or is not of a supported format</exception>
        internal static ImageFormat GetOutputFormat(string output)
        {
            ImageFormat? result;

            if (output == ConversionCommand.STANDARDSTREAM)
            {
                result = ImageFormat.Png;
            }
            else
            {
                result = ImageFormat.FromExtension(Path.GetExtension(output));

                if (result == null)
                {
                    throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.ImageFormatUnknown, output));
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the warning for --quality given with a format that ignores it (PNG)
        /// </summary>
        /// <param name="settings">Settings of the command, with the format</param>
        /// <returns>Localized warning; null if --quality is not given or the format uses it</returns>
        internal static string? GetQualityWarning(ImageCommandSettings settings)
        {
            string? result = null;

            if (settings.QualityGiven && !settings.Image.Format.SupportsQuality)
            {
                result = string.Format(CultureInfo.CurrentCulture, CliMessages.QualityIgnored, settings.Image.Format);
            }

            return result;
        }

        /// <summary>
        /// Checks that the command has exactly an input and an output
        /// </summary>
        /// <param name="commandLine">Command line of the image command</param>
        /// <exception cref="CommandLineException">Input or output missing, or more than two positional arguments</exception>
        private static void CheckPositionals(ParsedCommandLine commandLine)
        {
            if (commandLine.Positionals.Count < POSITIONALCOUNT)
            {
                throw new CommandLineException(CliMessages.ImageInputOutputMissing);
            }

            if (commandLine.Positionals.Count > POSITIONALCOUNT)
            {
                throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.ArgumentUnexpected,
                    commandLine.Positionals[POSITIONALCOUNT].Location));
            }
        }

        /// <summary>
        /// Converts the page with the started browser, then writes the cookie file
        /// </summary>
        /// <param name="host">Started browser</param>
        /// <param name="settings">Settings of the command</param>
        /// <param name="output">Output: path of the image file, or "-" for the standard output</param>
        /// <param name="streams">Standard streams</param>
        /// <param name="messages">Writer of the messages</param>
        /// <param name="cancellationToken">Cancels the conversion (Ctrl+C)</param>
        /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.ConversionFailed"/> if the image was written but the
        /// cookie file was not; the other errors are thrown</returns>
        private static async Task<ExitCode> ConvertWithBrowserAsync(BrowserHost host, ImageCommandSettings settings, string output,
            StandardStreams streams, MessageWriter messages, CancellationToken cancellationToken)
        {
            IReadOnlyList<Cookie>? cookies   = null;
            var                    converter = new ImageConverter(host);

            ConversionCommand.AttachMessages(converter, messages);

            if (settings.CookieJar != null)
            {
                // The cookies are written only after a successful conversion
                converter.CookiesCollected += (sender, e) => cookies = e.Cookies;
            }

            await ConversionCommand.ConvertToOutputAsync(output, streams,
                stream => converter.ConvertAsync(settings.Image, stream, cancellationToken),
                path => converter.ConvertAsync(settings.Image, path, cancellationToken)).ConfigureAwait(false);

            return ConversionCommand.WriteCookieJar(settings.CookieJar, cookies, messages);
        }

        #endregion
    }
}
