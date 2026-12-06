using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.Cli.Resources;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Splits the command line into command, options and positional arguments, following the definitions of
    /// <see cref="OptionTable"/>. The parser checks only the syntax: values and combinations are checked when they are applied
    /// </summary>
    /// <remarks>
    /// Syntax of the pdf command: <c>pdf [options] [[page|cover] input [page options] | toc [page and toc options]]... output</c>.
    /// Common and global options are accepted anywhere; a page option applies to the last positional argument written before
    /// it, or is the default of every object when written before the first one; a table of contents option applies to the
    /// table of contents written before it and is not accepted elsewhere. The argument after the keyword "page" or "cover" is
    /// always an input, even if it starts with "-" or is a keyword itself, so a file named toc is written "page toc" or
    /// "./toc". Syntax of the image command: <c>image [options] input output</c>, with every option accepted anywhere and no
    /// keyword. Each command accepts only the options that declare it (<see cref="OptionDefinition.Commands"/>). The common
    /// options can also be written before the command (<c>--language it pdf ...</c>), where the options of a command are not
    /// accepted.
    /// </remarks>
    internal static class CommandLineParser
    {
        #region Constants

        /// <summary>
        /// Command that converts HTML to PDF
        /// </summary>
        public const string PDFCOMMAND = "pdf";

        /// <summary>
        /// Command that downloads the pinned browser build
        /// </summary>
        public const string INSTALLBROWSERCOMMAND = "install-browser";

        /// <summary>
        /// Command that converts an HTML page to an image
        /// </summary>
        public const string IMAGECOMMAND = "image";

        /// <summary>
        /// Separator of the commands in the messages
        /// </summary>
        private const string COMMANDSEPARATOR = ", ";

        /// <summary>
        /// Optional keyword before the input of a page object, as in wkhtmltopdf
        /// </summary>
        public const string PAGEKEYWORD = "page";

        /// <summary>
        /// Keyword before the input of a cover object, as in wkhtmltopdf
        /// </summary>
        public const string COVERKEYWORD = "cover";

        /// <summary>
        /// Keyword of a table of contents object, without input, as in wkhtmltopdf
        /// </summary>
        public const string TOCKEYWORD = "toc";

        #endregion

        #region Methods

        /// <summary>
        /// Splits the command line
        /// </summary>
        /// <param name="args">Arguments of the command line</param>
        /// <returns>Command, options and positional arguments, with the values as text</returns>
        /// <exception cref="CommandLineException">
        /// Unknown command or option, option not accepted by the command or written before it, missing value, missing input
        /// after "page" or "cover",
        /// table of contents option not written after "toc", or positional argument given to a command without positional
        /// arguments
        /// </exception>
        public static ParsedCommandLine Parse(IReadOnlyList<string> args)
        {
            var leadingOptions = ReadLeadingOptions(args);
            var index          = leadingOptions.Sum(option => option.Values.Count + 1);
            var command        = CommandKind.None;

            if (index < args.Count)
            {
                // The first argument that is not an option must be the command
                command = GetCommand(args[index]);

                if (command == CommandKind.None)
                {
                    throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.CommandUnknown, args[index]));
                }

                index++;
            }

            var result = new ParsedCommandLine(command);
            ParsedObject? current = null;

            result.Options.AddRange(leadingOptions);

            while (index < args.Count)
            {
                var argument = args[index];

                if (IsOptionName(argument))
                {
                    var definition = FindOption(argument, command);
                    var values     = ReadValues(args, index, definition, argument);

                    index += values.Count;
                    AddOption(result, current, new OptionValue(definition, values));
                }
                else if (command == CommandKind.Image)
                {
                    // Input and output of the image, without keywords: the options are not tied to a positional argument
                    result.Positionals.Add(new ParsedObject(argument, null));
                }
                else if (command == CommandKind.Pdf)
                {
                    string? keyword = null;

                    if (argument == TOCKEYWORD)
                    {
                        // The table of contents has no input: the keyword itself is the positional argument
                        keyword = argument;
                    }
                    else if (argument == PAGEKEYWORD || argument == COVERKEYWORD)
                    {
                        if (index + 1 >= args.Count)
                        {
                            throw new CommandLineException(
                                string.Format(CultureInfo.CurrentCulture, CliMessages.KeywordInputMissing, argument));
                        }

                        keyword = argument;
                        index++;
                        argument = args[index];
                    }

                    current = new ParsedObject(argument, keyword);
                    result.Positionals.Add(current);
                }
                else
                {
                    throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.ArgumentUnexpected, argument));
                }

                index++;
            }

            return result;
        }

        /// <summary>
        /// Finds the value of an option without reading the rest of the command line, which may not be valid; used for the
        /// options that must be applied before everything else, such as --language
        /// </summary>
        /// <param name="args">Arguments of the command line</param>
        /// <param name="definition">Option with argument to find</param>
        /// <returns>Value of the last occurrence of the option; null if the option is not written or has no value</returns>
        public static string? FindLastValue(IReadOnlyList<string> args, OptionDefinition definition)
        {
            string? result = null;

            for (var index = 0; index < args.Count - 1; index++)
            {
                if (definition.IsNamedBy(args[index]))
                {
                    index++;
                    result = args[index];
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the name of a command as written in the command line
        /// </summary>
        /// <param name="command">Command</param>
        /// <returns>Name of the command; empty for no command</returns>
        public static string GetCommandName(CommandKind command)
        {
            string result;

            switch (command)
            {
                case CommandKind.Pdf:
                    result = PDFCOMMAND;
                    break;
                case CommandKind.InstallBrowser:
                    result = INSTALLBROWSERCOMMAND;
                    break;
                case CommandKind.Image:
                    result = IMAGECOMMAND;
                    break;
                default:
                    result = string.Empty;
                    break;
            }

            return result;
        }

        /// <summary>
        /// Reads the options written before the command, which can only be common options (e.g.
        /// <c>oskhtmltopdf --language it pdf ...</c>)
        /// </summary>
        /// <param name="args">Arguments of the command line</param>
        /// <returns>Options before the first argument that is not an option, with their values</returns>
        /// <exception cref="CommandLineException">
        /// Unknown option, option of a command written before the command, or missing value
        /// </exception>
        private static List<OptionValue> ReadLeadingOptions(IReadOnlyList<string> args)
        {
            var result = new List<OptionValue>();
            var index  = 0;

            while (index < args.Count && IsOptionName(args[index]))
            {
                var definition = FindOption(args[index], CommandKind.None);
                var values     = ReadValues(args, index, definition, args[index]);

                result.Add(new OptionValue(definition, values));
                index += values.Count + 1;
            }

            return result;
        }

        /// <summary>
        /// Gets the command named by an argument
        /// </summary>
        /// <param name="argument">First argument of the command line that is not an option</param>
        /// <returns>Command named by the argument; <see cref="CommandKind.None"/> if the argument is not a command</returns>
        private static CommandKind GetCommand(string argument)
        {
            var result = CommandKind.None;

            foreach (CommandKind command in Enum.GetValues(typeof(CommandKind)))
            {
                if (command != CommandKind.None && GetCommandName(command) == argument)
                {
                    result = command;
                }
            }

            return result;
        }

        /// <summary>
        /// Tells whether an argument is the name of an option: it starts with "-" and is not "-" alone, which stands for the
        /// standard input or output
        /// </summary>
        /// <param name="argument">Argument of the command line</param>
        /// <returns>True for the name of an option</returns>
        private static bool IsOptionName(string argument)
            => argument.Length > 1 && argument.StartsWith(OptionDefinition.SHORTPREFIX, StringComparison.Ordinal);

        /// <summary>
        /// Finds the definition of an option among those accepted by the command
        /// </summary>
        /// <param name="argument">Name of the option with its prefix</param>
        /// <param name="command">Command of the command line</param>
        /// <returns>Definition of the option</returns>
        /// <exception cref="CommandLineException">
        /// The option does not exist, is not accepted by the command (e.g. an option of the PDF document with the image
        /// command), or is written without a command that accepts it
        /// </exception>
        private static OptionDefinition FindOption(string argument, CommandKind command)
        {
            var result = OptionTable.AllOptions.FirstOrDefault(definition => definition.IsNamedBy(argument));

            if (result == null)
            {
                throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.OptionUnknown, argument));
            }

            if (!result.IsAcceptedBy(command))
            {
                string message;

                if (command == CommandKind.None)
                {
                    var commands = string.Join(COMMANDSEPARATOR, result.Commands.Select(GetCommandName));

                    message = string.Format(CultureInfo.CurrentCulture, CliMessages.OptionRequiresCommand, argument, commands);
                }
                else
                {
                    message = string.Format(CultureInfo.CurrentCulture, CliMessages.OptionNotForCommand, argument,
                        GetCommandName(command));
                }

                throw new CommandLineException(message);
            }

            return result;
        }

        /// <summary>
        /// Reads the values of an option: the arguments that follow its name, one for each argument of the definition, taken
        /// as written even if they start with "-"
        /// </summary>
        /// <param name="args">Arguments of the command line</param>
        /// <param name="index">Position of the name of the option</param>
        /// <param name="definition">Definition of the option</param>
        /// <param name="argument">Name of the option as written, for the messages</param>
        /// <returns>Values of the option; empty for an option without arguments</returns>
        /// <exception cref="CommandLineException">The command line ends before all the values</exception>
        private static List<string> ReadValues(IReadOnlyList<string> args, int index, OptionDefinition definition, string argument)
        {
            if (index + definition.ArgumentCount >= args.Count)
            {
                var message = definition.ArgumentCount == 1
                    ? string.Format(CultureInfo.CurrentCulture, CliMessages.OptionValueMissing, argument)
                    : string.Format(CultureInfo.CurrentCulture, CliMessages.OptionValuesMissing, argument, definition.ArgumentCount);

                throw new CommandLineException(message);
            }

            return args.Skip(index + 1).Take(definition.ArgumentCount).ToList();
        }

        /// <summary>
        /// Adds an option to the part of the command line to which it applies; every option of the image command goes with
        /// the options of the command, because the image has a single page
        /// </summary>
        /// <param name="commandLine">Command line being built</param>
        /// <param name="current">Last positional argument written before the option; null if none</param>
        /// <param name="option">Option to add</param>
        /// <exception cref="CommandLineException">A table of contents option is not written after the keyword toc</exception>
        private static void AddOption(ParsedCommandLine commandLine, ParsedObject? current, OptionValue option)
        {
            if (commandLine.Command == CommandKind.Image)
            {
                commandLine.Options.Add(option);
            }
            else if (option.Definition.Scope == OptionScope.Page)
            {
                if (current != null)
                {
                    current.Options.Add(option);
                }
                else
                {
                    commandLine.PageDefaults.Add(option);
                }
            }
            else if (option.Definition.Scope == OptionScope.TableOfContents)
            {
                if (current != null && current.IsTableOfContents)
                {
                    current.Options.Add(option);
                }
                else
                {
                    throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.TocOptionOutsideToc,
                        option.Definition.DisplayName));
                }
            }
            else
            {
                commandLine.Options.Add(option);
            }
        }

        #endregion
    }
}
