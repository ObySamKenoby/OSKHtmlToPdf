using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.Cli.Commands;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Definition of a command line option: names, arguments, scope, commands that accept it, description and the action that
    /// applies the values to the settings. The parser and the help are both derived from the definitions of
    /// <see cref="OptionTable"/>
    /// </summary>
    /// <remarks>
    /// Each definition has exactly one action, on the target of its kind: the settings of the program (common options), the
    /// settings shared by the conversion commands (global options of pdf and image), the settings of the pdf command (global
    /// options of pdf only), the origins of a page (options needed to create them), the parts of a page shared by pdf and image
    /// (loading, appearance, requests), a page object of the pdf command (page options of pdf only), the options of a table of
    /// contents, or the settings of the image command (image options). The Apply methods run only the actions of their
    /// target, so the callers can apply every value to each target in the order of the command line. An option takes zero, one
    /// or two arguments, the following arguments of the command line.
    /// </remarks>
    internal sealed class OptionDefinition
    {
        #region Constants

        /// <summary>
        /// Prefix of the long names
        /// </summary>
        public const string LONGPREFIX = "--";

        /// <summary>
        /// Prefix of the short names
        /// </summary>
        public const string SHORTPREFIX = "-";

        /// <summary>
        /// Separator of the values of an option with several arguments in the messages
        /// </summary>
        private const string VALUESEPARATOR = " ";

        #endregion

        #region Fields

        private static readonly IReadOnlyList<CommandKind> _everyCommand;
        private static readonly IReadOnlyList<CommandKind> _pdfCommand;
        private static readonly IReadOnlyList<CommandKind> _imageCommand;
        private static readonly IReadOnlyList<CommandKind> _conversionCommands;

        private Action<ProgramSettings, IReadOnlyList<string>>?           _applyToProgram;
        private Action<ConversionCommandSettings, IReadOnlyList<string>>? _applyToConversion;
        private Action<PdfCommandSettings, IReadOnlyList<string>>?        _applyToPdfCommand;
        private Action<SourceSettings, IReadOnlyList<string>>?            _applyToSource;
        private Action<CommonPageOptions, IReadOnlyList<string>>?         _applyToCommonPage;
        private Action<PdfObjectOptions, IReadOnlyList<string>>?          _applyToPdfObject;
        private Action<TableOfContentsOptions, IReadOnlyList<string>>?    _applyToTableOfContents;
        private Action<ImageCommandSettings, IReadOnlyList<string>>?      _applyToImage;

        #endregion

        #region Properties

        /// <summary>
        /// Long name, without the "--" prefix (e.g. "page-size")
        /// </summary>
        public string                     LongName        { get; }
        /// <summary>
        /// Short name, without the "-" prefix (e.g. "s"); null if the option has no short name
        /// </summary>
        public string?                    ShortName       { get; }
        /// <summary>
        /// Keys in <see cref="CliMessages"/> of the names of the arguments shown in the help, in order; empty for an option
        /// without arguments
        /// </summary>
        public IReadOnlyList<string>      ArgumentKeys    { get; }
        /// <summary>
        /// Part of the command line to which the option applies
        /// </summary>
        public OptionScope                Scope           { get; }
        /// <summary>
        /// Commands that accept the option; every command, also no command, for a common option
        /// </summary>
        public IReadOnlyList<CommandKind> Commands        { get; }
        /// <summary>
        /// Key in <see cref="CliMessages"/> of the description shown in the help
        /// </summary>
        public string                     DescriptionKey  { get; }
        /// <summary>
        /// Tells whether, in the batch mode, the option is accepted only on the command line and not in the lines of the
        /// standard input, because it applies to the whole batch: the common options, the options of the browser and those
        /// that replace the conversion
        /// </summary>
        public bool                       CommandLineOnly { get; private set; }

        /// <summary>
        /// Number of arguments that the option takes from the command line after its name
        /// </summary>
        public int    ArgumentCount => ArgumentKeys.Count;
        /// <summary>
        /// Long name with the prefix, used in the messages (e.g. "--page-size")
        /// </summary>
        public string DisplayName   => LONGPREFIX + LongName;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the lists of the commands that accept the options
        /// </summary>
        static OptionDefinition()
        {
            _everyCommand       = Enum.GetValues(typeof(CommandKind)).Cast<CommandKind>().ToList();
            _pdfCommand         = new[] { CommandKind.Pdf };
            _imageCommand       = new[] { CommandKind.Image };
            _conversionCommands = new[] { CommandKind.Pdf, CommandKind.Image };
        }

        /// <summary>
        /// Creates a definition without action; the factory methods set the action of the right kind
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKeys">Resource keys of the argument names, empty for an option without arguments</param>
        /// <param name="scope">Part of the command line to which the option applies</param>
        /// <param name="commands">Commands that accept the option</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        private OptionDefinition(string longName, string? shortName, IReadOnlyList<string> argumentKeys, OptionScope scope,
            IReadOnlyList<CommandKind> commands, string descriptionKey)
        {
            LongName        = longName;
            ShortName       = shortName;
            ArgumentKeys    = argumentKeys;
            Scope           = scope;
            Commands        = commands;
            DescriptionKey  = descriptionKey;
            CommandLineOnly = scope == OptionScope.Common;
        }

        #endregion

        #region Methods

        #region Factory methods

        /// <summary>
        /// Creates a common option, accepted by every command
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the settings of the program</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition Common(string longName, string? shortName, string? argumentKey, string descriptionKey,
            Action<ProgramSettings, string> apply)
        {
            var result = new OptionDefinition(longName, shortName, GetArgumentKeys(argumentKey), OptionScope.Common, _everyCommand,
                descriptionKey);

            result._applyToProgram = WithSingleValue(apply);

            return result;
        }

        /// <summary>
        /// Creates a global option accepted by the pdf and image commands (browser, network, timeout)
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the settings shared by the
        /// conversion commands</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition SharedGlobal(string longName, string? shortName, string? argumentKey, string descriptionKey,
            Action<ConversionCommandSettings, string> apply)
        {
            var result = new OptionDefinition(longName, shortName, GetArgumentKeys(argumentKey), OptionScope.Global,
                _conversionCommands, descriptionKey);

            result._applyToConversion = WithSingleValue(apply);

            return result;
        }

        /// <summary>
        /// Creates a global option with two arguments accepted by the pdf and image commands, e.g.
        /// <c>--cookie &lt;name&gt; &lt;value&gt;</c>
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="firstArgumentKey">Resource key of the name of the first argument</param>
        /// <param name="secondArgumentKey">Resource key of the name of the second argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the two values, in the order of the command line, to the settings shared by the
        /// conversion commands</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition SharedGlobalWithTwoArguments(string longName, string firstArgumentKey,
            string secondArgumentKey, string descriptionKey, Action<ConversionCommandSettings, string, string> apply)
        {
            var result = new OptionDefinition(longName, null, new[] { firstArgumentKey, secondArgumentKey }, OptionScope.Global,
                _conversionCommands, descriptionKey);

            result._applyToConversion = (settings, values) => apply(settings, values[0], values[1]);

            return result;
        }

        /// <summary>
        /// Creates a global option of the pdf command only (document)
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the settings of the command</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition Global(string longName, string? shortName, string? argumentKey, string descriptionKey,
            Action<PdfCommandSettings, string> apply)
        {
            var result = new OptionDefinition(longName, shortName, GetArgumentKeys(argumentKey), OptionScope.Global, _pdfCommand,
                descriptionKey);

            result._applyToPdfCommand = WithSingleValue(apply);

            return result;
        }

        /// <summary>
        /// Creates a page option accepted by the pdf and image commands and needed to create the origins (the input and, for
        /// the pdf command, its header and footer documents), applied before the object exists
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the settings of the origins</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition SharedPageSource(string longName, string? shortName, string? argumentKey,
            string descriptionKey, Action<SourceSettings, string> apply)
            => CreatePageSource(longName, shortName, argumentKey, _conversionCommands, descriptionKey, apply);

        /// <summary>
        /// Creates a page option of the pdf command only needed to create the origins of the object (its header and footer
        /// documents), applied before the object exists
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the settings of the origins</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition PageSource(string longName, string? shortName, string? argumentKey, string descriptionKey,
            Action<SourceSettings, string> apply)
            => CreatePageSource(longName, shortName, argumentKey, _pdfCommand, descriptionKey, apply);

        /// <summary>
        /// Creates a page option accepted by the pdf and image commands, which changes loading, appearance or requests
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the shared parts of the page</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition SharedPage(string longName, string? shortName, string? argumentKey, string descriptionKey,
            Action<CommonPageOptions, string> apply)
        {
            var result = new OptionDefinition(longName, shortName, GetArgumentKeys(argumentKey), OptionScope.Page,
                _conversionCommands, descriptionKey);

            result._applyToCommonPage = WithSingleValue(apply);

            return result;
        }

        /// <summary>
        /// Creates a page option with two arguments accepted by the pdf and image commands, e.g.
        /// <c>--custom-header &lt;name&gt; &lt;value&gt;</c>
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="firstArgumentKey">Resource key of the name of the first argument</param>
        /// <param name="secondArgumentKey">Resource key of the name of the second argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the two values, in the order of the command line, to the shared parts of the page</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition SharedPageWithTwoArguments(string longName, string firstArgumentKey, string secondArgumentKey,
            string descriptionKey, Action<CommonPageOptions, string, string> apply)
        {
            var result = new OptionDefinition(longName, null, new[] { firstArgumentKey, secondArgumentKey }, OptionScope.Page,
                _conversionCommands, descriptionKey);

            result._applyToCommonPage = (page, values) => apply(page, values[0], values[1]);

            return result;
        }

        /// <summary>
        /// Creates a page option of the pdf command only
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the page object</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition Page(string longName, string? shortName, string? argumentKey, string descriptionKey,
            Action<PdfObjectOptions, string> apply)
        {
            var result = new OptionDefinition(longName, shortName, GetArgumentKeys(argumentKey), OptionScope.Page, _pdfCommand,
                descriptionKey);

            result._applyToPdfObject = WithSingleValue(apply);

            return result;
        }

        /// <summary>
        /// Creates a page option of the pdf command only with two arguments, e.g. <c>--replace &lt;name&gt; &lt;value&gt;</c>
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="firstArgumentKey">Resource key of the name of the first argument</param>
        /// <param name="secondArgumentKey">Resource key of the name of the second argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the two values, in the order of the command line, to the page object</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition PageWithTwoArguments(string longName, string firstArgumentKey, string secondArgumentKey,
            string descriptionKey, Action<PdfObjectOptions, string, string> apply)
        {
            var result = new OptionDefinition(longName, null, new[] { firstArgumentKey, secondArgumentKey }, OptionScope.Page,
                _pdfCommand, descriptionKey);

            result._applyToPdfObject = (page, values) => apply(page, values[0], values[1]);

            return result;
        }

        /// <summary>
        /// Creates a table of contents option, accepted only by the pdf command after the keyword toc
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the options of the table of
        /// contents</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition TableOfContents(string longName, string? argumentKey, string descriptionKey,
            Action<TableOfContentsOptions, string> apply)
        {
            var result = new OptionDefinition(longName, null, GetArgumentKeys(argumentKey), OptionScope.TableOfContents, _pdfCommand,
                descriptionKey);

            result._applyToTableOfContents = WithSingleValue(apply);

            return result;
        }

        /// <summary>
        /// Creates an option of the image command
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the settings of the image
        /// command</param>
        /// <returns>Definition of the option</returns>
        public static OptionDefinition Image(string longName, string? shortName, string? argumentKey, string descriptionKey,
            Action<ImageCommandSettings, string> apply)
        {
            var result = new OptionDefinition(longName, shortName, GetArgumentKeys(argumentKey), OptionScope.Image, _imageCommand,
                descriptionKey);

            result._applyToImage = WithSingleValue(apply);

            return result;
        }

        /// <summary>
        /// Creates a page option needed to create the origins
        /// </summary>
        /// <param name="longName">Long name without prefix</param>
        /// <param name="shortName">Short name without prefix, or null</param>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <param name="commands">Commands that accept the option</param>
        /// <param name="descriptionKey">Resource key of the description</param>
        /// <param name="apply">Applies the value (empty for an option without argument) to the settings of the origins</param>
        /// <returns>Definition of the option</returns>
        private static OptionDefinition CreatePageSource(string longName, string? shortName, string? argumentKey,
            IReadOnlyList<CommandKind> commands, string descriptionKey, Action<SourceSettings, string> apply)
        {
            var result = new OptionDefinition(longName, shortName, GetArgumentKeys(argumentKey), OptionScope.Page, commands,
                descriptionKey);

            result._applyToSource = WithSingleValue(apply);

            return result;
        }

        /// <summary>
        /// Marks the option as accepted only on the command line in the batch mode (<see cref="CommandLineOnly"/>); the common
        /// options are already marked
        /// </summary>
        /// <returns>This definition, for the table of the options</returns>
        public OptionDefinition OnlyOnCommandLine()
        {
            CommandLineOnly = true;

            return this;
        }

        /// <summary>
        /// Gets the argument keys of an option with at most one argument
        /// </summary>
        /// <param name="argumentKey">Resource key of the argument name, or null for an option without argument</param>
        /// <returns>The key alone, or no key</returns>
        private static IReadOnlyList<string> GetArgumentKeys(string? argumentKey)
            => argumentKey != null ? new[] { argumentKey } : Array.Empty<string>();

        /// <summary>
        /// Adapts the action of an option with at most one argument to the list of values
        /// </summary>
        /// <typeparam name="T">Target of the action</typeparam>
        /// <param name="apply">Action that receives the value, empty for an option without argument</param>
        /// <returns>Action that receives the list of values</returns>
        private static Action<T, IReadOnlyList<string>> WithSingleValue<T>(Action<T, string> apply)
            => (target, values) => apply(target, values.Count > 0 ? values[0] : string.Empty);

        #endregion

        #region Application of the values

        /// <summary>
        /// Tells whether an argument of the command line is the long or the short name of this option
        /// </summary>
        /// <param name="argument">Argument of the command line, with its prefix</param>
        /// <returns>True if the argument names this option</returns>
        public bool IsNamedBy(string argument)
            => argument == LONGPREFIX + LongName || (ShortName != null && argument == SHORTPREFIX + ShortName);

        /// <summary>
        /// Tells whether a command accepts this option
        /// </summary>
        /// <param name="command">Command of the command line</param>
        /// <returns>True if the option can be written with the command</returns>
        public bool IsAcceptedBy(CommandKind command)
            => Commands.Contains(command);

        /// <summary>
        /// Applies the values to the settings of the program, if this is a common option
        /// </summary>
        /// <param name="settings">Settings of the program</param>
        /// <param name="values">Values of the option, one for each argument</param>
        /// <exception cref="CommandLineException">A value is not valid</exception>
        public void Apply(ProgramSettings settings, IReadOnlyList<string> values)
            => ApplyValues(_applyToProgram, settings, values);

        /// <summary>
        /// Applies the values to the settings of the pdf command, if this is a global option accepted by the pdf command
        /// </summary>
        /// <param name="settings">Settings of the pdf command</param>
        /// <param name="values">Values of the option, one for each argument</param>
        /// <exception cref="CommandLineException">A value is not valid</exception>
        public void Apply(PdfCommandSettings settings, IReadOnlyList<string> values)
        {
            ApplyValues(_applyToConversion, settings, values);
            ApplyValues(_applyToPdfCommand, settings, values);
        }

        /// <summary>
        /// Applies the values to the settings of the image command, if this is a global, page or image option accepted by the
        /// image command, except the options needed to create the origin of the input
        /// </summary>
        /// <param name="settings">Settings of the image command</param>
        /// <param name="values">Values of the option, one for each argument</param>
        /// <exception cref="CommandLineException">A value is not valid</exception>
        public void Apply(ImageCommandSettings settings, IReadOnlyList<string> values)
        {
            ApplyValues(_applyToConversion, settings, values);
            ApplyValues(_applyToCommonPage, settings.Page, values);
            ApplyValues(_applyToImage, settings, values);
        }

        /// <summary>
        /// Applies the values to the settings of the origins of a page, if this option is needed to create them
        /// </summary>
        /// <param name="settings">Settings of the origins</param>
        /// <param name="values">Values of the option, one for each argument</param>
        /// <exception cref="CommandLineException">A value is not valid</exception>
        public void Apply(SourceSettings settings, IReadOnlyList<string> values)
            => ApplyValues(_applyToSource, settings, values);

        /// <summary>
        /// Applies the values to a page object of the pdf command, if this is a page option
        /// </summary>
        /// <param name="page">Page object</param>
        /// <param name="values">Values of the option, one for each argument</param>
        /// <exception cref="CommandLineException">A value is not valid</exception>
        public void Apply(PdfObjectOptions page, IReadOnlyList<string> values)
        {
            if (_applyToCommonPage != null)
            {
                ApplyValues(_applyToCommonPage, new CommonPageOptions(page.Load, page.Web, page.Requests), values);
            }

            ApplyValues(_applyToPdfObject, page, values);
        }

        /// <summary>
        /// Applies the values to the options of a table of contents, if this is a table of contents option
        /// </summary>
        /// <param name="tableOfContents">Options of the table of contents</param>
        /// <param name="values">Values of the option, one for each argument</param>
        /// <exception cref="CommandLineException">A value is not valid</exception>
        public void Apply(TableOfContentsOptions tableOfContents, IReadOnlyList<string> values)
            => ApplyValues(_applyToTableOfContents, tableOfContents, values);

        /// <summary>
        /// Runs an action, if any, and turns the errors of an invalid value into an error of the command line that names the
        /// option
        /// </summary>
        /// <typeparam name="T">Target of the action</typeparam>
        /// <param name="action">Action that applies the values; null if the option has no action on this target</param>
        /// <param name="target">Target of the action</param>
        /// <param name="values">Values of the option</param>
        /// <exception cref="CommandLineException">A value is not valid</exception>
        private void ApplyValues<T>(Action<T, IReadOnlyList<string>>? action, T target, IReadOnlyList<string> values)
        {
            if (action != null)
            {
                try
                {
                    action(target, values);
                }
                // CookieException, thrown by the name of a cookie that is not valid, derives from FormatException
                catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
                {
                    var value = string.Join(VALUESEPARATOR, values);

                    throw new CommandLineException(
                        string.Format(CultureInfo.CurrentCulture, CliMessages.OptionValueInvalid, DisplayName, value, ex.Message), ex);
                }
            }
        }

        #endregion

        #endregion
    }
}
