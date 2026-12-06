using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Cli.Resources;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Writes the help of the program, with the texts in the current language: the general help (usage, commands, general
    /// options, exit codes, search of the browser) and the help of each command (usage, options of <see cref="OptionTable"/>
    /// grouped by scope, rules of the outline, the network, headers and footers and the batch mode for pdf; image options,
    /// list of the options of the pdf command accepted also by image, rules of the images, the network and the batch mode for
    /// image; build and cache folder for install-browser)
    /// </summary>
    internal static class HelpWriter
    {
        #region Constants

        /// <summary>
        /// Indentation of the lines of the options
        /// </summary>
        private const string INDENT = "  ";

        /// <summary>
        /// Space between the names of the options and their descriptions
        /// </summary>
        private const int COLUMNGAP = 2;

        /// <summary>
        /// Placeholder of the short name for the options without it, so that the long names stay aligned ("-s, ")
        /// </summary>
        private const string NOSHORTNAME = "    ";

        /// <summary>
        /// Maximum length of the lines of the list of the options shared by the pdf and image commands
        /// </summary>
        private const int MAXIMUMLINELENGTH = 100;

        /// <summary>
        /// Separator after each name, except the last, in the list of the options shared by the pdf and image commands
        /// </summary>
        private const string NAMESEPARATOR = ",";

        /// <summary>
        /// Space between the names of the list
        /// </summary>
        private const string NAMESPACE = " ";

        #endregion

        #region Methods

        /// <summary>
        /// Writes the help of a command, or the general help without a command
        /// </summary>
        /// <param name="writer">Destination of the text</param>
        /// <param name="command">Command whose help is written; <see cref="CommandKind.None"/> for the general help</param>
        public static void Write(TextWriter writer, CommandKind command)
        {
            switch (command)
            {
                case CommandKind.Pdf:
                    WritePdfHelp(writer);
                    break;
                case CommandKind.Image:
                    WriteImageHelp(writer);
                    break;
                case CommandKind.InstallBrowser:
                    WriteText(writer, string.Format(CultureInfo.CurrentCulture, CliMessages.HelpInstallBrowser,
                        BrowserInstaller.BUILDID, BrowserInstaller.DefaultCacheDirectory));
                    break;
                default:
                    WriteGeneralHelp(writer);
                    break;
            }
        }

        /// <summary>
        /// Gets the scopes of the options described by the help of a command
        /// </summary>
        /// <param name="command">Command; <see cref="CommandKind.None"/> for the general help</param>
        /// <returns>Scopes whose options are listed with their descriptions, in order</returns>
        internal static IReadOnlyList<OptionScope> GetScopes(CommandKind command)
        {
            IReadOnlyList<OptionScope> result;

            switch (command)
            {
                case CommandKind.Pdf:
                    result = new[] { OptionScope.Global, OptionScope.Page, OptionScope.TableOfContents };
                    break;
                case CommandKind.Image:
                    result = new[] { OptionScope.Image };
                    break;
                case CommandKind.InstallBrowser:
                    result = new OptionScope[0];
                    break;
                default:
                    result = new[] { OptionScope.Common };
                    break;
            }

            return result;
        }

        /// <summary>
        /// Writes the general help: usage and commands, general options, exit codes and search of the browser
        /// </summary>
        /// <param name="writer">Destination of the text</param>
        private static void WriteGeneralHelp(TextWriter writer)
        {
            WriteText(writer, CliMessages.HelpUsage);
            WriteOptionSections(writer, CommandKind.None);
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpExitCodes);
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpBrowser);
        }

        /// <summary>
        /// Writes the help of the pdf command: usage, objects and arguments, document, page and table of contents options,
        /// then the rules of the outline, of the network, of headers and footers and of the batch mode
        /// </summary>
        /// <param name="writer">Destination of the text</param>
        private static void WritePdfHelp(TextWriter writer)
        {
            WriteText(writer, CliMessages.HelpPdfUsage);
            WriteOptionSections(writer, CommandKind.Pdf);
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpOutline);
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpNetwork);
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpHeadersFooters);
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpBatch);
        }

        /// <summary>
        /// Writes the help of the image command: usage and arguments, image options, list of the options of the pdf command it
        /// accepts, then the rules of the images, of the network and of the batch mode
        /// </summary>
        /// <param name="writer">Destination of the text</param>
        private static void WriteImageHelp(TextWriter writer)
        {
            WriteText(writer, CliMessages.HelpImageUsage);
            WriteOptionSections(writer, CommandKind.Image);
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpImageSharedOptions);
            WriteNameList(writer, OptionTable.PdfOptions.Where(definition => definition.IsAcceptedBy(CommandKind.Image))
                                                        .Select(definition => definition.DisplayName));
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpImage);
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpNetwork);
            writer.WriteLine();
            WriteText(writer, CliMessages.HelpBatch);
        }

        /// <summary>
        /// Writes the sections of the options described by the help of a command, each preceded by an empty line and by its
        /// title
        /// </summary>
        /// <param name="writer">Destination of the text</param>
        /// <param name="command">Command; <see cref="CommandKind.None"/> for the general help</param>
        private static void WriteOptionSections(TextWriter writer, CommandKind command)
        {
            // A single column width for every section and command, so that all the descriptions are aligned
            var nameWidth = OptionTable.AllOptions.Max(definition => GetNames(definition).Length) + COLUMNGAP;

            foreach (var scope in GetScopes(command))
            {
                writer.WriteLine();
                writer.WriteLine(GetSectionTitle(scope));

                foreach (var definition in OptionTable.AllOptions.Where(definition => definition.Scope == scope))
                {
                    writer.WriteLine(INDENT + GetNames(definition).PadRight(nameWidth) + GetResource(definition.DescriptionKey));
                }
            }
        }

        /// <summary>
        /// Gets the title of the section of the options of a scope
        /// </summary>
        /// <param name="scope">Scope of the options</param>
        /// <returns>Title in the current language</returns>
        private static string GetSectionTitle(OptionScope scope)
        {
            string result;

            switch (scope)
            {
                case OptionScope.Global:
                    result = CliMessages.HelpGlobalOptions;
                    break;
                case OptionScope.Page:
                    result = CliMessages.HelpPageOptions;
                    break;
                case OptionScope.TableOfContents:
                    result = CliMessages.HelpTableOfContentsOptions;
                    break;
                case OptionScope.Image:
                    result = CliMessages.HelpImageOptions;
                    break;
                default:
                    result = CliMessages.HelpCommonOptions;
                    break;
            }

            return result;
        }

        /// <summary>
        /// Gets the names of an option as shown in the help, e.g. "-s, --page-size &lt;name&gt;" or
        /// "--replace &lt;name&gt; &lt;value&gt;"
        /// </summary>
        /// <param name="definition">Option</param>
        /// <returns>Short name (or spaces), long name and arguments in the current language</returns>
        internal static string GetNames(OptionDefinition definition)
        {
            var shortName = definition.ShortName != null
                ? OptionDefinition.SHORTPREFIX + definition.ShortName + ", "
                : NOSHORTNAME;
            var arguments = string.Concat(definition.ArgumentKeys.Select(key => " <" + GetResource(key) + ">"));

            return shortName + OptionDefinition.LONGPREFIX + definition.LongName + arguments;
        }

        /// <summary>
        /// Gets a text of the resources in the current language
        /// </summary>
        /// <param name="key">Key of the text in <see cref="CliMessages"/></param>
        /// <returns>Text of the resource; the key itself if the resource is missing (checked by the tests)</returns>
        private static string GetResource(string key)
            => CliMessages.ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ?? key;

        /// <summary>
        /// Writes a list of names separated by commas, indented and wrapped at <see cref="MAXIMUMLINELENGTH"/> characters
        /// </summary>
        /// <param name="writer">Destination of the text</param>
        /// <param name="names">Names to write, in order</param>
        private static void WriteNameList(TextWriter writer, IEnumerable<string> names)
        {
            var line  = INDENT;
            var items = names.ToList();

            for (var index = 0; index < items.Count; index++)
            {
                var item = index < items.Count - 1 ? items[index] + NAMESEPARATOR : items[index];

                if (line.Length > INDENT.Length && line.Length + NAMESPACE.Length + item.Length > MAXIMUMLINELENGTH)
                {
                    writer.WriteLine(line);
                    line = INDENT;
                }

                line += line.Length > INDENT.Length ? NAMESPACE + item : item;
            }

            writer.WriteLine(line);
        }

        /// <summary>
        /// Writes a text of several lines with the line terminator of the writer
        /// </summary>
        /// <param name="writer">Destination of the text</param>
        /// <param name="text">Text whose lines are separated by "\n" (with or without "\r")</param>
        private static void WriteText(TextWriter writer, string text)
        {
            foreach (var line in text.Split('\n'))
            {
                writer.WriteLine(line.TrimEnd('\r'));
            }
        }

        #endregion
    }
}
