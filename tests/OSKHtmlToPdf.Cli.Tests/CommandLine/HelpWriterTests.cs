using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Resources;

namespace OSKHtmlToPdf.Cli.Tests.CommandLine
{
    /// <summary>
    /// Tests of the general help and of the help of each command, generated from the table of the options
    /// </summary>
    [TestClass]
    public class HelpWriterTests
    {
        #region Constants

        private const string ENGLISHCULTURE = "en";
        private const string ITALIANCULTURE = "it";

        /// <summary>
        /// Maximum length of the lines of the texts of the help
        /// </summary>
        private const int MAXIMUMLINELENGTH = 100;

        #endregion

        #region Methods

        #region Options

        /// <summary>
        /// Every option of the table is described, with its names and its description, in the help of the commands that
        /// accept it: the common options in the general help, the others in the help of their command
        /// </summary>
        [TestMethod]
        [DataRow((int)OptionScope.Common,          (int)CommandKind.None)]
        [DataRow((int)OptionScope.Global,          (int)CommandKind.Pdf)]
        [DataRow((int)OptionScope.Page,            (int)CommandKind.Pdf)]
        [DataRow((int)OptionScope.TableOfContents, (int)CommandKind.Pdf)]
        [DataRow((int)OptionScope.Image,           (int)CommandKind.Image)]
        public void Write_EveryOption_IsDescribedInHelpOfCommand(int scope, int command)
        {
            // Arrange
            var culture     = new CultureInfo(ENGLISHCULTURE);
            var definitions = OptionTable.AllOptions.Where(definition => definition.Scope == (OptionScope)scope).ToList();

            // Act
            var help = WriteHelp(culture, (CommandKind)command);

            // Assert
            Assert.IsNotEmpty(definitions);
            foreach (var definition in definitions)
            {
                StringAssert.Contains(help, WriteNames(definition, culture) + " ");
                StringAssert.Contains(help, CliMessages.ResourceManager.GetString(definition.DescriptionKey, culture)!);
            }
        }

        /// <summary>
        /// The help of a command does not describe the options of the other commands nor the common options, and the
        /// general help describes only the common options
        /// </summary>
        [TestMethod]
        [DataRow((int)CommandKind.None,           "--page-size <", "--width <")]
        [DataRow((int)CommandKind.Pdf,            "--log-level <", "--width <")]
        [DataRow((int)CommandKind.Image,          "--log-level <", "--page-size <")]
        [DataRow((int)CommandKind.InstallBrowser, "--log-level <", "--page-size <")]
        public void Write_Command_DescribesOnlyItsOptions(int command, string missing1, string missing2)
        {
            // Act
            var help = WriteHelp(new CultureInfo(ENGLISHCULTURE), (CommandKind)command);

            // Assert
            Assert.IsFalse(help.Contains(missing1), help);
            Assert.IsFalse(help.Contains(missing2), help);
        }

        /// <summary>
        /// The names of an option show the short name, the long name and the argument
        /// </summary>
        [TestMethod]
        public void GetNames_OptionWithShortNameAndArgument_ShowsBoth()
        {
            // Arrange
            var definition = OptionTable.AllOptions.Single(option => option.LongName == "page-size");

            // Act
            var names = WriteNames(definition, new CultureInfo(ITALIANCULTURE));

            // Assert
            Assert.AreEqual("-s, --page-size <nome>", names);
        }

        /// <summary>
        /// The names of an option with two arguments show both arguments in order, aligned with the options with a short name
        /// </summary>
        [TestMethod]
        [DataRow(ENGLISHCULTURE, "    --replace <name> <value>")]
        [DataRow(ITALIANCULTURE, "    --replace <nome> <valore>")]
        public void GetNames_OptionWithTwoArguments_ShowsBoth(string culture, string expected)
        {
            // Arrange
            var definition = OptionTable.AllOptions.Single(option => option.LongName == "replace");

            // Act
            var names = WriteNames(definition, new CultureInfo(culture));

            // Assert
            Assert.AreEqual(expected, names);
        }

        #endregion

        #region General help

        /// <summary>
        /// The general help starts with the usage, lists every command and every exit code after the general options, and
        /// ends with the search of the browser, in both languages
        /// </summary>
        [TestMethod]
        [DataRow(ENGLISHCULTURE)]
        [DataRow(ITALIANCULTURE)]
        public void Write_General_ListsCommandsExitCodesAndBrowser(string culture)
        {
            // Arrange
            var resources = CliMessages.ResourceManager.GetResourceSet(new CultureInfo(culture), true, true)!;
            var usage     = resources.GetString(nameof(CliMessages.HelpUsage))!;
            var options   = resources.GetString(nameof(CliMessages.HelpCommonOptions))!;
            var exitCodes = resources.GetString(nameof(CliMessages.HelpExitCodes))!;
            var browser   = resources.GetString(nameof(CliMessages.HelpBrowser))!;
            var commands  = new[] { CommandKind.Pdf, CommandKind.Image, CommandKind.InstallBrowser }.Select(CommandLineParser.GetCommandName);

            // Act
            var help = WriteHelp(new CultureInfo(culture), CommandKind.None);

            // Assert
            var lines          = help.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
            var optionsLine    = lines.IndexOf(options);
            var exitCodesLine  = lines.IndexOf(FirstLine(exitCodes));
            var browserLine    = lines.IndexOf(FirstLine(browser));
            StringAssert.StartsWith(help, FirstLine(usage));
            Assert.IsTrue(optionsLine > 0 && optionsLine < exitCodesLine && exitCodesLine < browserLine, help);
            StringAssert.EndsWith(help.TrimEnd(), LastLine(browser));
            foreach (var command in commands)
            {
                StringAssert.Matches(usage, new Regex(@"^  " + Regex.Escape(command) + " ", RegexOptions.Multiline), command);
            }
            foreach (ExitCode exitCode in Enum.GetValues(typeof(ExitCode)))
            {
                StringAssert.Matches(exitCodes, new Regex(@"^  " + (int)exitCode + " ", RegexOptions.Multiline), exitCode.ToString());
            }
            StringAssert.Contains(browser, BrowserOptions.EXECUTABLEPATHVARIABLE);
            StringAssert.Contains(usage, "--license");
        }

        #endregion

        #region Help of the pdf command

        /// <summary>
        /// The help of the pdf command starts with its usage and has the section on headers and footers, which lists every
        /// variable of the page in both languages
        /// </summary>
        [TestMethod]
        [DataRow(ENGLISHCULTURE)]
        [DataRow(ITALIANCULTURE)]
        public void Write_PdfHeadersAndFooters_ListsEveryVariable(string culture)
        {
            // Arrange: the variables of the page of the library
            var variables = new[]
            {
                "page", "frompage", "topage", "sitepage", "sitepages", "title", "doctitle", "webpage", "date", "time", "isodate",
                "section", "subsection", "subsubsection",
            };
            var usage     = CliMessages.ResourceManager.GetString(nameof(CliMessages.HelpPdfUsage), new CultureInfo(culture))!;
            var section   = CliMessages.ResourceManager.GetString(nameof(CliMessages.HelpHeadersFooters), new CultureInfo(culture))!;

            // Act
            var help = WriteHelp(new CultureInfo(culture), CommandKind.Pdf);

            // Assert
            StringAssert.StartsWith(help, FirstLine(usage));
            StringAssert.Contains(help, LastLine(section));
            foreach (var variable in variables)
            {
                StringAssert.Matches(section, new Regex(@"\b" + variable + @"\b"), variable);
            }
        }

        /// <summary>
        /// In the help of the pdf command the table of contents options follow their own title, after the page options; the
        /// section on the outline comes before the one on headers and footers and describes the contract of the style sheet
        /// in both languages
        /// </summary>
        [TestMethod]
        [DataRow(ENGLISHCULTURE)]
        [DataRow(ITALIANCULTURE)]
        public void Write_PdfTableOfContents_ListsOptionsAndContract(string culture)
        {
            // Arrange: the attributes of the XML and the parameters of the style sheet of the library
            var names   = new[] { "toc", "--dump-outline", "href", "backLink", "title", "links", "dottedLines", "textSizeShrink", "levelIndentation" };
            var outline = CliMessages.ResourceManager.GetString(nameof(CliMessages.HelpOutline), new CultureInfo(culture))!;
            var headers = CliMessages.ResourceManager.GetString(nameof(CliMessages.HelpHeadersFooters), new CultureInfo(culture))!;
            var titles  = new[] { nameof(CliMessages.HelpPageOptions), nameof(CliMessages.HelpTableOfContentsOptions) }
                .Select(key => CliMessages.ResourceManager.GetString(key, new CultureInfo(culture))!)
                .ToList();
            var option  = OptionTable.AllOptions.Single(definition => definition.LongName == "xsl-style-sheet");

            // Act
            var help = WriteHelp(new CultureInfo(culture), CommandKind.Pdf);

            // Assert
            var pageOptions    = help.IndexOf(titles[0], StringComparison.Ordinal);
            var tocOptions     = help.IndexOf(titles[1], StringComparison.Ordinal);
            var outlineSection = help.IndexOf(FirstLine(outline), StringComparison.Ordinal);
            var headersSection = help.IndexOf(FirstLine(headers), StringComparison.Ordinal);
            Assert.IsTrue(pageOptions >= 0 && pageOptions < tocOptions, help);
            Assert.IsTrue(tocOptions < help.IndexOf(WriteNames(option, new CultureInfo(culture)), StringComparison.Ordinal));
            Assert.IsTrue(tocOptions < outlineSection && outlineSection < headersSection);
            foreach (var name in names)
            {
                StringAssert.Contains(outline, name);
            }
        }

        /// <summary>
        /// In the help of the pdf command the section on the network comes after the one on the outline and before the one on
        /// headers and footers, and names the options whose rules it describes, in both languages
        /// </summary>
        [TestMethod]
        [DataRow(ENGLISHCULTURE)]
        [DataRow(ITALIANCULTURE)]
        public void Write_PdfNetwork_DescribesRulesBetweenOutlineAndHeaders(string culture)
        {
            // Arrange
            var names   = new[] { "--allow", "--enable-local-file-access", "--cookie", "--cookie-jar", "--proxy", "--bypass-proxy-for",
                                  "<-loopback>", "--load-media-error-handling", "--custom-header", "--password" };
            var network = CliMessages.ResourceManager.GetString(nameof(CliMessages.HelpNetwork), new CultureInfo(culture))!;
            var outline = CliMessages.ResourceManager.GetString(nameof(CliMessages.HelpOutline), new CultureInfo(culture))!;
            var headers = CliMessages.ResourceManager.GetString(nameof(CliMessages.HelpHeadersFooters), new CultureInfo(culture))!;

            // Act
            var help = WriteHelp(new CultureInfo(culture), CommandKind.Pdf);

            // Assert
            var outlineSection = help.IndexOf(FirstLine(outline), StringComparison.Ordinal);
            var networkSection = help.IndexOf(FirstLine(network), StringComparison.Ordinal);
            var headersSection = help.IndexOf(FirstLine(headers), StringComparison.Ordinal);
            Assert.IsTrue(outlineSection >= 0 && outlineSection < networkSection && networkSection < headersSection, help);
            foreach (var name in names)
            {
                StringAssert.Contains(network, name);
            }
        }

        #endregion

        #region Help of the batch mode

        /// <summary>
        /// The help of the pdf and image commands ends with the section on the batch mode, after headers and footers (pdf) or
        /// the network (image); the section names the options accepted only on the command line, in both languages
        /// </summary>
        [TestMethod]
        [DataRow(ENGLISHCULTURE, (int)CommandKind.Pdf,   nameof(CliMessages.HelpHeadersFooters))]
        [DataRow(ITALIANCULTURE, (int)CommandKind.Pdf,   nameof(CliMessages.HelpHeadersFooters))]
        [DataRow(ENGLISHCULTURE, (int)CommandKind.Image, nameof(CliMessages.HelpNetwork))]
        [DataRow(ITALIANCULTURE, (int)CommandKind.Image, nameof(CliMessages.HelpNetwork))]
        public void Write_ConversionCommand_EndsWithBatchSection(string culture, int command, string previousKey)
        {
            // Arrange
            var names    = new[] { "--read-args-from-stdin", "--browser", "--no-sandbox", "--allow-local-network-access", "#" };
            var batch    = CliMessages.ResourceManager.GetString(nameof(CliMessages.HelpBatch), new CultureInfo(culture))!;
            var previous = CliMessages.ResourceManager.GetString(previousKey, new CultureInfo(culture))!;

            // Act
            var help = WriteHelp(new CultureInfo(culture), (CommandKind)command);

            // Assert
            var previousSection = help.IndexOf(FirstLine(previous), StringComparison.Ordinal);
            var batchSection    = help.IndexOf(FirstLine(batch), StringComparison.Ordinal);
            Assert.IsTrue(previousSection >= 0 && previousSection < batchSection, help);
            StringAssert.EndsWith(help.TrimEnd(), LastLine(batch));
            foreach (var name in names)
            {
                StringAssert.Contains(batch, name);
            }
        }

        #endregion

        #region Help of the image command

        /// <summary>
        /// The help of the image command starts with its usage, then its own options, the list of the options of the pdf
        /// command it accepts, without the options of the pdf command only, the rules of the images and those of the network,
        /// in both languages
        /// </summary>
        [TestMethod]
        [DataRow(ENGLISHCULTURE)]
        [DataRow(ITALIANCULTURE)]
        public void Write_Image_ListsImageAndSharedOptions(string culture)
        {
            // Arrange
            var resources = CliMessages.ResourceManager.GetResourceSet(new CultureInfo(culture), true, true)!;
            var usage     = resources.GetString(nameof(CliMessages.HelpImageUsage))!;
            var title     = resources.GetString(nameof(CliMessages.HelpImageOptions))!;
            var shared    = resources.GetString(nameof(CliMessages.HelpImageSharedOptions))!;
            var rules     = FirstLine(resources.GetString(nameof(CliMessages.HelpImage))!);
            var network   = resources.GetString(nameof(CliMessages.HelpNetwork))!;

            // Act
            var help = WriteHelp(new CultureInfo(culture), CommandKind.Image);

            // Assert
            var lines       = help.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
            var titleLine   = lines.IndexOf(title);
            var sharedLine  = lines.IndexOf(shared);
            var rulesLine   = lines.IndexOf(rules);
            var networkLine = lines.IndexOf(FirstLine(network));
            var sharedList  = lines.Skip(sharedLine + 1).TakeWhile(line => line.Length > 0).ToList();
            var sharedNames = string.Join(" ", sharedList).Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            StringAssert.StartsWith(help, FirstLine(usage));
            Assert.IsTrue(titleLine > 0 && titleLine < sharedLine && sharedLine < rulesLine && rulesLine < networkLine, help);
            StringAssert.Contains(help, LastLine(network));
            StringAssert.Contains(string.Join("\n", lines.Skip(titleLine).Take(sharedLine - titleLine)), "--width <");
            CollectionAssert.AreEquivalent(
                OptionTable.AllOptions.Where(definition => definition.Scope != OptionScope.Image && definition.Scope != OptionScope.Common
                                                           && definition.IsAcceptedBy(CommandKind.Image))
                                      .Select(definition => definition.DisplayName).ToList(),
                sharedNames);
            CollectionAssert.DoesNotContain(sharedNames, "--page-size");
            CollectionAssert.Contains(sharedNames, "--zoom");
        }

        #endregion

        #region Help of the install-browser command

        /// <summary>
        /// The help of the install-browser command names the pinned build and the cache folder, in both languages
        /// </summary>
        [TestMethod]
        [DataRow(ENGLISHCULTURE)]
        [DataRow(ITALIANCULTURE)]
        public void Write_InstallBrowser_NamesBuildAndCacheFolder(string culture)
        {
            // Act
            var help = WriteHelp(new CultureInfo(culture), CommandKind.InstallBrowser);

            // Assert
            StringAssert.Contains(help, BrowserInstaller.BUILDID);
            StringAssert.Contains(help, BrowserInstaller.DefaultCacheDirectory);
            StringAssert.Contains(help, BrowserOptions.EXECUTABLEPATHVARIABLE);
        }

        #endregion

        #region Texts and languages

        /// <summary>
        /// Every line of every help that is not the line of an option has at most 100 characters, in both languages
        /// </summary>
        [TestMethod]
        [DataRow(ENGLISHCULTURE, (int)CommandKind.None)]
        [DataRow(ITALIANCULTURE, (int)CommandKind.None)]
        [DataRow(ENGLISHCULTURE, (int)CommandKind.Pdf)]
        [DataRow(ITALIANCULTURE, (int)CommandKind.Pdf)]
        [DataRow(ENGLISHCULTURE, (int)CommandKind.Image)]
        [DataRow(ITALIANCULTURE, (int)CommandKind.Image)]
        [DataRow(ENGLISHCULTURE, (int)CommandKind.InstallBrowser)]
        [DataRow(ITALIANCULTURE, (int)CommandKind.InstallBrowser)]
        public void Write_EveryHelp_HasShortLines(string culture, int command)
        {
            // Arrange: the lines of the options start with the indentation and the short name or its placeholder
            var optionLine = new Regex(@"^  (-\w, |    )--");

            // Act
            var help = WriteHelp(new CultureInfo(culture), (CommandKind)command);

            // Assert
            var longLines = help.Split('\n').Select(line => line.TrimEnd('\r'))
                                .Where(line => line.Length > MAXIMUMLINELENGTH && !optionLine.IsMatch(line))
                                .ToList();
            Assert.IsEmpty(longLines, string.Join("\n", longLines));
        }

        /// <summary>
        /// Every description and argument name of the table and every text of the help exists in English and in Italian,
        /// without falling back on the other language
        /// </summary>
        [TestMethod]
        public void Resources_EveryOptionAndHelpText_ExistInBothLanguages()
        {
            // Arrange
            var helpTexts = new[]
            {
                nameof(CliMessages.HelpUsage), nameof(CliMessages.HelpCommonOptions), nameof(CliMessages.HelpExitCodes),
                nameof(CliMessages.HelpBrowser), nameof(CliMessages.HelpPdfUsage), nameof(CliMessages.HelpGlobalOptions),
                nameof(CliMessages.HelpPageOptions), nameof(CliMessages.HelpTableOfContentsOptions), nameof(CliMessages.HelpOutline),
                nameof(CliMessages.HelpNetwork), nameof(CliMessages.HelpHeadersFooters), nameof(CliMessages.HelpImageUsage),
                nameof(CliMessages.HelpImageOptions), nameof(CliMessages.HelpImageSharedOptions), nameof(CliMessages.HelpImage),
                nameof(CliMessages.HelpInstallBrowser), nameof(CliMessages.HelpBatch),
            };
            var keys    = OptionTable.AllOptions.Select(definition => definition.DescriptionKey)
                .Concat(OptionTable.AllOptions.SelectMany(definition => definition.ArgumentKeys))
                .Concat(helpTexts)
                .Distinct()
                .ToList();
            var english = CliMessages.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
            var italian = CliMessages.ResourceManager.GetResourceSet(new CultureInfo(ITALIANCULTURE), true, false)!;

            // Act
            var missing = keys.Where(key => string.IsNullOrWhiteSpace(english.GetString(key))
                                            || string.IsNullOrWhiteSpace(italian.GetString(key)))
                              .ToList();

            // Assert
            Assert.IsEmpty(missing, string.Join(", ", missing));
        }

        /// <summary>
        /// With the Italian culture every help is in Italian
        /// </summary>
        [TestMethod]
        [DataRow((int)CommandKind.None,           nameof(CliMessages.OptionHelp))]
        [DataRow((int)CommandKind.Pdf,            nameof(CliMessages.HelpPageOptions))]
        [DataRow((int)CommandKind.Image,          nameof(CliMessages.HelpImageOptions))]
        [DataRow((int)CommandKind.InstallBrowser, nameof(CliMessages.HelpInstallBrowser))]
        public void Write_ItalianCulture_IsInItalian(int command, string key)
        {
            // Arrange
            var italian = CliMessages.ResourceManager.GetResourceSet(new CultureInfo(ITALIANCULTURE), true, false)!;

            // Act
            var help = WriteHelp(new CultureInfo(ITALIANCULTURE), (CommandKind)command);

            // Assert
            StringAssert.Contains(help, FirstLine(italian.GetString(key)!));
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Writes the help of a command with a UI culture
        /// </summary>
        /// <param name="culture">UI culture of the help</param>
        /// <param name="command">Command; <see cref="CommandKind.None"/> for the general help</param>
        /// <returns>Text of the help</returns>
        private static string WriteHelp(CultureInfo culture, CommandKind command)
            => RunWithCulture(culture, () =>
            {
                using (var writer = new StringWriter())
                {
                    HelpWriter.Write(writer, command);

                    return writer.ToString();
                }
            });

        /// <summary>
        /// Gets the names of an option with a UI culture
        /// </summary>
        /// <param name="definition">Option</param>
        /// <param name="culture">UI culture</param>
        /// <returns>Names of the option</returns>
        private static string WriteNames(OptionDefinition definition, CultureInfo culture)
            => RunWithCulture(culture, () => HelpWriter.GetNames(definition));

        /// <summary>
        /// Gets the first line of a text of the resources
        /// </summary>
        /// <param name="text">Text of several lines</param>
        /// <returns>First line, without the line terminator</returns>
        private static string FirstLine(string text)
            => text.Split('\n')[0].TrimEnd('\r');

        /// <summary>
        /// Gets the last line of a text of the resources
        /// </summary>
        /// <param name="text">Text of several lines</param>
        /// <returns>Last line, without the line terminator</returns>
        private static string LastLine(string text)
            => text.Split('\n').Last().TrimEnd('\r');

        /// <summary>
        /// Runs a function with a UI culture, then restores the previous one
        /// </summary>
        /// <param name="culture">UI culture</param>
        /// <param name="function">Function to run</param>
        /// <returns>Result of the function</returns>
        private static string RunWithCulture(CultureInfo culture, Func<string> function)
        {
            string result;
            var    previousCulture = CultureInfo.CurrentUICulture;

            try
            {
                CultureInfo.CurrentUICulture = culture;
                result                       = function();
            }
            finally
            {
                CultureInfo.CurrentUICulture = previousCulture;
            }

            return result;
        }

        #endregion

        #endregion
    }
}
