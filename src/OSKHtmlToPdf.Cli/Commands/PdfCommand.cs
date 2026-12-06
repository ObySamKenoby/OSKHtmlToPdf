using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// The pdf command: builds the options of the document from the command line, starts the browser and converts the objects
    /// to a PDF file or to the standard output, writing the outline to a file if requested; or writes the default style sheet
    /// of the table of contents
    /// </summary>
    internal static class PdfCommand
    {
        #region Methods

        /// <summary>
        /// Runs the command: writes the default style sheet of the table of contents with --dump-default-toc-xsl, otherwise
        /// runs the conversion
        /// </summary>
        /// <param name="commandLine">Command line of the pdf command</param>
        /// <param name="streams">Standard streams: the input for "-" as input, the output for "-" as output and for the style
        /// sheet</param>
        /// <param name="messages">Writer of the messages</param>
        /// <param name="cancellationToken">Cancels the conversion (Ctrl+C)</param>
        /// <returns>Exit code of a successful command, or of a conversion whose outline could not be written; the other errors
        /// are thrown</returns>
        /// <exception cref="CommandLineException">The command line is not valid</exception>
        /// <exception cref="ArgumentException">An option is not valid; the message is localized</exception>
        /// <exception cref="ConversionException">The browser is not available, or the conversion failed</exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        public static async Task<ExitCode> RunAsync(ParsedCommandLine commandLine, StandardStreams streams, MessageWriter messages,
            CancellationToken cancellationToken)
        {
            ExitCode result;
            var      settings = CreateSettings(commandLine);

            if (settings.DumpDefaultTocStyleSheet)
            {
                // Like --help, without inputs, output and browser
                streams.OutputWriter.Write(TableOfContentsOptions.DefaultStyleSheet);
                streams.OutputWriter.Flush();
                result = ExitCode.Success;
            }
            else
            {
                var conversion = Prepare(commandLine, settings, streams, messages, cancellationToken);

                result = await ConversionCommand.RunWithBrowserAsync(conversion, messages, cancellationToken).ConfigureAwait(false);
            }

            return result;
        }

        /// <summary>
        /// Gets the output, the last positional argument
        /// </summary>
        /// <param name="commandLine">Command line of the pdf command</param>
        /// <returns>Path of the PDF file, or "-" for the standard output</returns>
        /// <exception cref="CommandLineException">
        /// Input or output missing, last argument written after a keyword (so it is an input) or keyword toc, or page options
        /// written after the output
        /// </exception>
        internal static string GetOutput(ParsedCommandLine commandLine)
        {
            if (commandLine.Positionals.Count < 2)
            {
                throw new CommandLineException(CliMessages.PdfInputOutputMissing);
            }

            var output = commandLine.Positionals[commandLine.Positionals.Count - 1];

            if (output.IsTableOfContents)
            {
                throw new CommandLineException(CliMessages.OutputMissingAfterToc);
            }

            if (output.Keyword != null)
            {
                throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.OutputMissingAfterKeyword,
                    output.Location, output.Keyword));
            }

            if (output.Options.Count > 0)
            {
                throw new CommandLineException(
                    string.Format(CultureInfo.CurrentCulture, CliMessages.PageOptionsAfterOutput, output.Location));
            }

            return output.Location;
        }

        /// <summary>
        /// Creates the settings of the command from the global options: options of the document, without objects, and of the
        /// browser, outline and cookie files and default style sheet
        /// </summary>
        /// <param name="commandLine">Command line of the pdf command</param>
        /// <returns>Settings of the command, not yet validated</returns>
        /// <exception cref="CommandLineException">A value is not valid, or --bypass-proxy-for is given without --proxy</exception>
        internal static PdfCommandSettings CreateSettings(ParsedCommandLine commandLine)
        {
            var result = new PdfCommandSettings();

            foreach (var option in commandLine.Options)
            {
                option.Definition.Apply(result, option.Values);
            }

            ConversionCommand.ApplyProxyBypassList(result);

            return result;
        }

        /// <summary>
        /// Adds to the document one page, cover or table of contents object for each input or keyword toc, with the default
        /// page options followed by its own
        /// </summary>
        /// <param name="commandLine">Command line of the pdf command; the last positional argument is the output</param>
        /// <param name="settings">Settings of the command, whose document receives the objects</param>
        /// <param name="input">Standard input, read for the input "-"</param>
        /// <exception cref="CommandLineException">
        /// A value is not valid, --encoding is given for a URL, or the standard input is given as input more than once
        /// </exception>
        /// <exception cref="ArgumentException">An input or a header or footer document is not a valid path or URL</exception>
        internal static void AddObjects(ParsedCommandLine commandLine, PdfCommandSettings settings, Stream input)
        {
            var inputs = commandLine.Positionals.Take(commandLine.Positionals.Count - 1).ToList();

            // The standard input can be read only once: checked before reading it
            if (inputs.Count(positional => positional.Location == ConversionCommand.STANDARDSTREAM) > 1)
            {
                throw new CommandLineException(CliMessages.StandardInputRepeated);
            }

            foreach (var positional in inputs)
            {
                var options        = commandLine.PageDefaults.Concat(positional.Options).ToList();
                var sourceSettings = new SourceSettings();

                // The origins are created with the options that affect them, then the object receives the other page options
                // and, for a table of contents, its own options
                foreach (var option in options)
                {
                    option.Definition.Apply(sourceSettings, option.Values);
                }

                var documentObject = CreateObject(positional, sourceSettings.Encoding, input);

                foreach (var option in options)
                {
                    option.Definition.Apply(documentObject, option.Values);

                    if (documentObject.TableOfContentsOptions != null)
                    {
                        option.Definition.Apply(documentObject.TableOfContentsOptions, option.Values);
                    }
                }

                // A text and a document in the same header are left to the validation of the library, which rejects them
                if (sourceSettings.HeaderHtml != null)
                {
                    documentObject.Header.Html = ConversionCommand.CreateDocumentSource(sourceSettings.HeaderHtml, sourceSettings.Encoding);
                }

                if (sourceSettings.FooterHtml != null)
                {
                    documentObject.Footer.Html = ConversionCommand.CreateDocumentSource(sourceSettings.FooterHtml, sourceSettings.Encoding);
                }

                settings.Document.Objects.Add(documentObject);
            }
        }

        /// <summary>
        /// Prepares the conversion without starting the browser: output, objects of the document, cookie file and validation,
        /// so that the invalid options are reported before the browser is started
        /// </summary>
        /// <param name="commandLine">Command line of the pdf command</param>
        /// <param name="settings">Settings of the command from the global options; the objects are added here</param>
        /// <param name="streams">Standard streams: the input for "-" as input, the output for "-" as output</param>
        /// <param name="messages">Writer of the messages of the conversion</param>
        /// <param name="cancellationToken">Cancels the conversion (Ctrl+C)</param>
        /// <returns>Conversion ready to run with a started browser; it returns <see cref="ExitCode.Success"/>, or
        /// <see cref="ExitCode.ConversionFailed"/> if the PDF was written but the outline or cookie file was not</returns>
        /// <exception cref="CommandLineException">The command line is not valid</exception>
        /// <exception cref="ArgumentException">An option is not valid; the message is localized</exception>
        internal static PreparedConversion Prepare(ParsedCommandLine commandLine, PdfCommandSettings settings,
            StandardStreams streams, MessageWriter messages, CancellationToken cancellationToken)
        {
            var output = GetOutput(commandLine);

            AddObjects(commandLine, settings, streams.Input);
            ConversionCommand.ReadCookieJar(settings);

            settings.Document.Validate();
            settings.Browser.Validate();

            return new PreparedConversion(settings.Browser,
                host => ConvertWithBrowserAsync(host, settings, output, streams, messages, cancellationToken));
        }

        /// <summary>
        /// Converts the document with the started browser, then writes the outline and cookie files
        /// </summary>
        /// <param name="host">Started browser</param>
        /// <param name="settings">Settings of the command, with the objects</param>
        /// <param name="output">Output: path of the PDF file, or "-" for the standard output</param>
        /// <param name="streams">Standard streams</param>
        /// <param name="messages">Writer of the messages</param>
        /// <param name="cancellationToken">Cancels the conversion (Ctrl+C)</param>
        /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.ConversionFailed"/> if the PDF was written but the
        /// outline or cookie file was not; the other errors are thrown</returns>
        private static async Task<ExitCode> ConvertWithBrowserAsync(BrowserHost host, PdfCommandSettings settings, string output,
            StandardStreams streams, MessageWriter messages, CancellationToken cancellationToken)
        {
            string?                outlineXml = null;
            IReadOnlyList<Cookie>? cookies    = null;
            var                    converter  = new PdfConverter(host);

            ConversionCommand.AttachMessages(converter, messages);

            if (settings.DumpOutline != null)
            {
                // The outline is kept and written only after a successful conversion
                converter.OutlineCreated += (sender, e) => outlineXml = e.Outline.ToXml();
            }

            if (settings.CookieJar != null)
            {
                // Like the outline, the cookies are written only after a successful conversion
                converter.CookiesCollected += (sender, e) => cookies = e.Cookies;
            }

            await ConversionCommand.ConvertToOutputAsync(output, streams,
                stream => converter.ConvertAsync(settings.Document, stream, cancellationToken),
                path => converter.ConvertAsync(settings.Document, path, cancellationToken)).ConfigureAwait(false);

            var outlineResult = WriteOutline(settings.DumpOutline, outlineXml, messages);
            var cookiesResult = ConversionCommand.WriteCookieJar(settings.CookieJar, cookies, messages);

            return outlineResult == ExitCode.Success ? cookiesResult : outlineResult;
        }

        /// <summary>
        /// Writes the XML of the outline to the file of --dump-outline, in UTF-8 without byte order mark, as declared by the XML
        /// </summary>
        /// <param name="path">Full path of the file; null if no outline file is requested</param>
        /// <param name="outlineXml">XML of the outline; null if the outline was not created</param>
        /// <param name="messages">Writer of the messages, for the error</param>
        /// <returns><see cref="ExitCode.Success"/>, or <see cref="ExitCode.ConversionFailed"/> if the file could not be
        /// written</returns>
        internal static ExitCode WriteOutline(string? path, string? outlineXml, MessageWriter messages)
        {
            var result = ExitCode.Success;

            if (path != null && outlineXml != null)
            {
                result = ConversionCommand.WriteFile(path, () => File.WriteAllText(path, outlineXml, new UTF8Encoding(false)),
                    CliMessages.DumpOutlineFailed, messages);
            }

            return result;
        }

        /// <summary>
        /// Creates the object of a positional argument: a table of contents for the keyword toc, otherwise a page or a cover
        /// with the origin of its input
        /// </summary>
        /// <param name="positional">Positional argument</param>
        /// <param name="encoding">Encoding of the local file or of the standard input; null to detect it</param>
        /// <param name="input">Standard input</param>
        /// <returns>Object of the document, with the default options</returns>
        /// <exception cref="CommandLineException">An encoding is given for a URL</exception>
        /// <exception cref="ArgumentException">The input is not a valid path or URL</exception>
        private static PdfObjectOptions CreateObject(ParsedObject positional, Encoding? encoding, Stream input)
        {
            PdfObjectOptions result;

            if (positional.IsTableOfContents)
            {
                // The --encoding of a table of contents applies only to its header and footer documents
                result = PdfObjectOptions.TableOfContents();
            }
            else
            {
                var source = ConversionCommand.CreateSource(positional.Location, encoding, input);

                result = positional.Keyword == CommandLineParser.COVERKEYWORD
                    ? PdfObjectOptions.Cover(source)
                    : PdfObjectOptions.Page(source);
            }

            return result;
        }

        #endregion
    }
}
