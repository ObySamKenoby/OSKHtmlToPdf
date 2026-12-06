using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Resources;

namespace OSKHtmlToPdf.Cli.Tests.CommandLine
{
    /// <summary>
    /// Tests of the syntax of the command line: commands, scopes of the options, positional arguments and errors
    /// </summary>
    [TestClass]
    public class CommandLineParserTests
    {
        #region Methods

        #region Commands

        /// <summary>
        /// Without arguments there is no command and nothing else
        /// </summary>
        [TestMethod]
        public void Parse_NoArguments_ReturnsNoCommand()
        {
            // Act
            var result = CommandLineParser.Parse(new string[0]);

            // Assert
            Assert.AreEqual(CommandKind.None, result.Command);
            Assert.IsEmpty(result.Options);
            Assert.IsEmpty(result.Positionals);
        }

        /// <summary>
        /// The commands are recognized as first argument
        /// </summary>
        [TestMethod]
        [DataRow("pdf", (int)CommandKind.Pdf)]
        [DataRow("install-browser", (int)CommandKind.InstallBrowser)]
        [DataRow("image", (int)CommandKind.Image)]
        public void Parse_Command_ReturnsCommand(string argument, int expected)
        {
            // Act
            var result = CommandLineParser.Parse(new[] { argument });

            // Assert
            Assert.AreEqual((CommandKind)expected, result.Command);
        }

        /// <summary>
        /// A first argument that is neither a command nor an option is an unknown command
        /// </summary>
        [TestMethod]
        public void Parse_UnknownCommand_ThrowsCommandLineException()
        {
            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(new[] { "page.html", "page.pdf" }));
        }

        /// <summary>
        /// Only the common options are accepted without a command
        /// </summary>
        [TestMethod]
        public void Parse_CommonOptionsWithoutCommand_ReturnsOptions()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "--help", "--language", "it" });

            // Assert
            Assert.AreEqual(CommandKind.None, result.Command);
            CollectionAssert.AreEqual(new[] { "help", "language" }, result.Options.Select(option => option.Definition.LongName).ToList());
            CollectionAssert.AreEqual(new[] { "it" }, result.Options[1].Values.ToList());
        }

        /// <summary>
        /// The command is recognized also after the common options, with their values, which come first among the options
        /// </summary>
        [TestMethod]
        public void Parse_CommandAfterCommonOptions_ReturnsCommandAndOptions()
        {
            // Arrange
            var args = new[] { "--language", "it", "-q", "pdf", "-s", "A4", "in.html", "out.pdf", "--log-level", "debug" };

            // Act
            var result = CommandLineParser.Parse(args);

            // Assert
            Assert.AreEqual(CommandKind.Pdf, result.Command);
            CollectionAssert.AreEqual(new[] { "language", "quiet", "page-size", "log-level" },
                result.Options.Select(option => option.Definition.LongName).ToList());
            CollectionAssert.AreEqual(new[] { "it", string.Empty, "A4", "debug" },
                result.Options.Select(option => string.Concat(option.Values)).ToList());
            CollectionAssert.AreEqual(new[] { "in.html", "out.pdf" }, result.Positionals.Select(positional => positional.Location).ToList());
        }

        /// <summary>
        /// The value of a common option written before the command is not taken as the command, even if it has its name
        /// </summary>
        [TestMethod]
        public void Parse_CommonOptionValueNamedLikeCommand_IsValue()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "--log-path", "image", "image", "in.html", "out.png" });

            // Assert
            Assert.AreEqual(CommandKind.Image, result.Command);
            Assert.AreEqual("image", result.Options.Single().Values.Single());
        }

        /// <summary>
        /// After the common options, an argument that is not a command is an unknown command
        /// </summary>
        [TestMethod]
        public void Parse_UnknownCommandAfterCommonOptions_ThrowsCommandUnknown()
        {
            // Arrange
            var expected = string.Format(CultureInfo.CurrentCulture, CliMessages.CommandUnknown, "page.html");

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(
                () => CommandLineParser.Parse(new[] { "--language", "it", "page.html", "page.pdf" }));

            // Assert
            Assert.AreEqual(expected, exception.Message);
        }

        /// <summary>
        /// An option of a command written before the command is rejected with the list of the commands that accept it
        /// </summary>
        [TestMethod]
        public void Parse_CommandOptionBeforeCommand_ThrowsOptionRequiresCommand()
        {
            // Arrange
            var expected = string.Format(CultureInfo.CurrentCulture, CliMessages.OptionRequiresCommand, "--page-size", "pdf");

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(
                () => CommandLineParser.Parse(new[] { "--language", "it", "--page-size", "A4", "pdf", "in.html", "out.pdf" }));

            // Assert
            Assert.AreEqual(expected, exception.Message);
        }

        #endregion

        #region Options and positional arguments

        /// <summary>
        /// Global options go to the options wherever they are written; page options before the first input are defaults, after
        /// an input they belong to it
        /// </summary>
        [TestMethod]
        public void Parse_PdfCommand_AssignsOptionsByScope()
        {
            // Arrange
            var args = new[] { "pdf", "-s", "A4", "--zoom", "2", "in.html", "--background", "-T", "5mm", "out.pdf", "-q" };

            // Act
            var result = CommandLineParser.Parse(args);

            // Assert
            CollectionAssert.AreEqual(new[] { "page-size", "margin-top", "quiet" },
                result.Options.Select(option => option.Definition.LongName).ToList());
            CollectionAssert.AreEqual(new[] { "A4", "5mm", string.Empty }, result.Options.Select(option => string.Concat(option.Values)).ToList());
            Assert.HasCount(1, result.PageDefaults);
            Assert.AreEqual("zoom", result.PageDefaults[0].Definition.LongName);
            Assert.AreEqual("2", result.PageDefaults[0].Values.Single());
            CollectionAssert.AreEqual(new[] { "in.html", "out.pdf" }, result.Positionals.Select(positional => positional.Location).ToList());
            Assert.HasCount(1, result.Positionals[0].Options);
            Assert.AreEqual("background", result.Positionals[0].Options[0].Definition.LongName);
            Assert.IsEmpty(result.Positionals[1].Options);
        }

        /// <summary>
        /// Every option of the image command goes with the options of the command, before or after the input and the output,
        /// and the positional arguments have no options
        /// </summary>
        [TestMethod]
        public void Parse_ImageCommand_KeepsEveryOptionWithCommand()
        {
            // Arrange
            var args = new[] { "image", "--zoom", "2", "in.html", "--width", "800", "out.png", "--timeout", "30", "-q" };

            // Act
            var result = CommandLineParser.Parse(args);

            // Assert
            CollectionAssert.AreEqual(new[] { "zoom", "width", "timeout", "quiet" },
                result.Options.Select(option => option.Definition.LongName).ToList());
            Assert.IsEmpty(result.PageDefaults);
            CollectionAssert.AreEqual(new[] { "in.html", "out.png" }, result.Positionals.Select(positional => positional.Location).ToList());
            Assert.IsTrue(result.Positionals.All(positional => positional.Keyword == null && positional.Options.Count == 0));
        }

        /// <summary>
        /// The image command has no keywords: page, cover and toc are names of files
        /// </summary>
        [TestMethod]
        public void Parse_ImageCommandKeywords_AreFileNames()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "image", "toc", "page" });

            // Assert
            CollectionAssert.AreEqual(new[] { "toc", "page" }, result.Positionals.Select(positional => positional.Location).ToList());
            Assert.IsTrue(result.Positionals.All(positional => positional.Keyword == null));
        }

        /// <summary>
        /// "-" alone is a positional argument (standard input or output), not an option
        /// </summary>
        [TestMethod]
        public void Parse_SingleDash_IsPositional()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "pdf", "-", "-" });

            // Assert
            CollectionAssert.AreEqual(new[] { "-", "-" }, result.Positionals.Select(positional => positional.Location).ToList());
        }

        /// <summary>
        /// The argument after the keyword page is always an input, also "page" itself
        /// </summary>
        [TestMethod]
        public void Parse_PageKeyword_TakesNextArgumentAsInput()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "pdf", "page", "page", "out.pdf" });

            // Assert
            CollectionAssert.AreEqual(new[] { "page", "out.pdf" }, result.Positionals.Select(positional => positional.Location).ToList());
        }

        /// <summary>
        /// The keywords page and cover at the end have no input
        /// </summary>
        [TestMethod]
        [DataRow("page")]
        [DataRow("cover")]
        public void Parse_KeywordAtEnd_ThrowsCommandLineException(string keyword)
        {
            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(new[] { "pdf", keyword }));
        }

        /// <summary>
        /// The argument after the keyword cover is a cover input, also when it is a keyword; the keyword is kept with the
        /// argument, and the arguments without keyword have none
        /// </summary>
        [TestMethod]
        public void Parse_CoverKeyword_TakesNextArgumentAsCoverInput()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "pdf", "cover", "cover.html", "page", "toc", "body.html", "out.pdf" });

            // Assert
            CollectionAssert.AreEqual(new[] { "cover.html", "toc", "body.html", "out.pdf" },
                result.Positionals.Select(positional => positional.Location).ToList());
            CollectionAssert.AreEqual(new[] { "cover", "page", null, null },
                result.Positionals.Select(positional => positional.Keyword).ToList());
            Assert.IsFalse(result.Positionals[1].IsTableOfContents);
        }

        /// <summary>
        /// The page options after a cover input apply to the cover
        /// </summary>
        [TestMethod]
        public void Parse_PageOptionsAfterCover_ApplyToCover()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "pdf", "cover", "cover.html", "--zoom", "2", "body.html", "out.pdf" });

            // Assert
            Assert.AreEqual("2", result.Positionals[0].Options.Single().Values.Single());
            Assert.IsEmpty(result.Positionals[1].Options);
        }

        /// <summary>
        /// The keyword toc is a table of contents without input: the options written after it, page and table of contents
        /// options, belong to it, and the next argument is read as usual
        /// </summary>
        [TestMethod]
        public void Parse_TocKeyword_AddsTableOfContentsWithOptions()
        {
            // Act
            var result = CommandLineParser.Parse(new[]
            {
                "pdf", "--zoom", "2", "toc", "--toc-header-text", "Index", "--zoom", "1", "--disable-dotted-lines", "in.html", "out.pdf",
            });

            // Assert
            CollectionAssert.AreEqual(new[] { "toc", "in.html", "out.pdf" }, result.Positionals.Select(positional => positional.Location).ToList());
            CollectionAssert.AreEqual(new[] { true, false, false }, result.Positionals.Select(positional => positional.IsTableOfContents).ToList());
            CollectionAssert.AreEqual(new[] { "toc-header-text", "zoom", "disable-dotted-lines" },
                result.Positionals[0].Options.Select(option => option.Definition.LongName).ToList());
            Assert.AreEqual("Index", result.Positionals[0].Options[0].Values.Single());
            Assert.AreEqual("zoom", result.PageDefaults.Single().Definition.LongName);
            Assert.IsEmpty(result.Positionals[1].Options);
        }

        /// <summary>
        /// The table of contents options are accepted only after the keyword toc: not before the first object, after a page or
        /// after the output
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "pdf", "--toc-header-text", "Index", "toc", "out.pdf" })]
        [DataRow(new[] { "pdf", "toc", "in.html", "--disable-toc-links", "out.pdf" })]
        [DataRow(new[] { "pdf", "toc", "in.html", "out.pdf", "--xsl-style-sheet", "toc.xsl" })]
        public void Parse_TocOptionOutsideToc_ThrowsCommandLineException(string[] args)
        {
            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(args));

            // Assert
            StringAssert.StartsWith(exception.Message,
                string.Format(CultureInfo.CurrentCulture, CliMessages.TocOptionOutsideToc, args.First(argument => argument.StartsWith(OptionDefinition.LONGPREFIX, System.StringComparison.Ordinal))));
        }

        /// <summary>
        /// The value of an option is the next argument, even if it starts with "-"
        /// </summary>
        [TestMethod]
        public void Parse_ValueStartingWithDash_IsTakenAsValue()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "pdf", "--run-script", "-1", "in.html", "out.pdf" });

            // Assert
            Assert.AreEqual("-1", result.PageDefaults[0].Values.Single());
            Assert.HasCount(2, result.Positionals);
        }

        /// <summary>
        /// A repeated option keeps every occurrence, in order
        /// </summary>
        [TestMethod]
        public void Parse_RepeatedOption_KeepsEveryOccurrence()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "pdf", "in.html", "--run-script", "a()", "--run-script", "b()", "out.pdf" });

            // Assert
            CollectionAssert.AreEqual(new[] { "a()", "b()" }, result.Positionals[0].Options.Select(option => option.Values.Single()).ToList());
        }

        /// <summary>
        /// An option with two arguments takes the two following arguments as values, in order, even if they start with "-"
        /// or are keywords; the arguments after them are read as usual
        /// </summary>
        [TestMethod]
        public void Parse_OptionWithTwoArguments_TakesBothValues()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "pdf", "--replace", "cover", "-1", "in.html", "--replace", "name", "value", "out.pdf" });

            // Assert
            CollectionAssert.AreEqual(new[] { "cover", "-1" }, result.PageDefaults.Single().Values.ToList());
            CollectionAssert.AreEqual(new[] { "name", "value" }, result.Positionals[0].Options.Single().Values.ToList());
            CollectionAssert.AreEqual(new[] { "in.html", "out.pdf" }, result.Positionals.Select(positional => positional.Location).ToList());
        }

        /// <summary>
        /// A global option with two arguments is a global option also when written after an input, and takes both values
        /// </summary>
        [TestMethod]
        public void Parse_GlobalOptionWithTwoArguments_IsGlobalWithBothValues()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "pdf", "in.html", "--cookie", "session", "-a b", "out.pdf" });

            // Assert
            var option = result.Options.Single();
            Assert.AreEqual("cookie", option.Definition.LongName);
            Assert.AreEqual(OptionScope.Global, option.Definition.Scope);
            CollectionAssert.AreEqual(new[] { "session", "-a b" }, option.Values.ToList());
            Assert.IsEmpty(result.Positionals[0].Options);
        }

        /// <summary>
        /// An option without arguments has no values
        /// </summary>
        [TestMethod]
        public void Parse_OptionWithoutArguments_HasNoValues()
        {
            // Act
            var result = CommandLineParser.Parse(new[] { "pdf", "--default-header", "in.html", "out.pdf" });

            // Assert
            Assert.IsEmpty(result.PageDefaults.Single().Values);
        }

        #endregion

        #region Errors

        /// <summary>
        /// An option with argument at the end has no value
        /// </summary>
        [TestMethod]
        public void Parse_OptionWithoutValue_ThrowsCommandLineException()
        {
            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(new[] { "pdf", "in.html", "out.pdf", "--zoom" }));
        }

        /// <summary>
        /// An option with two arguments followed by a single argument lacks a value, and the message tells how many are needed
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "pdf", "in.html", "out.pdf", "--replace", "name" })]
        [DataRow(new[] { "pdf", "in.html", "out.pdf", "--replace" })]
        public void Parse_OptionWithTwoArgumentsMissingValue_ThrowsCommandLineException(string[] args)
        {
            // Arrange
            var expected = string.Format(CultureInfo.CurrentCulture, CliMessages.OptionValuesMissing, "--replace", 2);

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(args));

            // Assert
            Assert.AreEqual(expected, exception.Message);
        }

        /// <summary>
        /// An option that does not exist is rejected
        /// </summary>
        [TestMethod]
        [DataRow("--zom")]
        [DataRow("-x")]
        [DataRow("--PAGE-SIZE")]
        public void Parse_UnknownOption_ThrowsCommandLineException(string option)
        {
            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(new[] { "pdf", option, "A4", "in.html", "out.pdf" }));
        }

        /// <summary>
        /// The options of the pdf command are rejected by the other commands and without a command
        /// </summary>
        [TestMethod]
        [DataRow("install-browser")]
        [DataRow("--quiet")]
        public void Parse_PdfOptionOutsidePdfCommand_ThrowsCommandLineException(string first)
        {
            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(new[] { first, "-s", "A4" }));
        }

        /// <summary>
        /// An option of the pdf command only, written with the image command, is rejected with the message that names the
        /// command, not as an unknown option
        /// </summary>
        [TestMethod]
        [DataRow("--page-size", "A4")]
        [DataRow("--viewport-size", "800x600")]
        [DataRow("--background", null)]
        [DataRow("--header-left", "x")]
        [DataRow("--outline", null)]
        [DataRow("--toc-header-text", "Index")]
        [DataRow("-s", "A4")]
        public void Parse_PdfOptionWithImageCommand_ThrowsOptionNotForCommand(string option, string? value)
        {
            // Arrange
            var args     = value != null ? new[] { "image", option, value, "in.html", "out.png" } : new[] { "image", option, "in.html", "out.png" };
            var expected = string.Format(CultureInfo.CurrentCulture, CliMessages.OptionNotForCommand, option, "image");

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(args));

            // Assert
            Assert.AreEqual(expected, exception.Message);
        }

        /// <summary>
        /// An option of the image command only, written with the pdf command, is rejected with the message that names the
        /// command
        /// </summary>
        [TestMethod]
        public void Parse_ImageOptionWithPdfCommand_ThrowsOptionNotForCommand()
        {
            // Arrange
            var expected = string.Format(CultureInfo.CurrentCulture, CliMessages.OptionNotForCommand, "--width", "pdf");

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(
                () => CommandLineParser.Parse(new[] { "pdf", "--width", "800", "in.html", "out.pdf" }));

            // Assert
            Assert.AreEqual(expected, exception.Message);
        }

        /// <summary>
        /// Without a command, an option of the conversions is rejected with the list of the commands that accept it
        /// </summary>
        [TestMethod]
        [DataRow("--zoom", "pdf, image")]
        [DataRow("--page-size", "pdf")]
        [DataRow("--quality", "image")]
        public void Parse_ConversionOptionWithoutCommand_ListsCommands(string option, string commands)
        {
            // Arrange
            var expected = string.Format(CultureInfo.CurrentCulture, CliMessages.OptionRequiresCommand, option, commands);

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(new[] { option, "1" }));

            // Assert
            Assert.AreEqual(expected, exception.Message);
        }

        /// <summary>
        /// A command without positional arguments rejects them
        /// </summary>
        [TestMethod]
        public void Parse_PositionalWithInstallBrowser_ThrowsCommandLineException()
        {
            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(() => CommandLineParser.Parse(new[] { "install-browser", "folder" }));
        }

        #endregion

        #region FindLastValue

        /// <summary>
        /// The value of the last occurrence is found without reading the rest of the command line, which may not be valid
        /// </summary>
        [TestMethod]
        public void FindLastValue_OptionWrittenTwice_ReturnsLastValue()
        {
            // Arrange
            var args = new[] { "--language", "en", "pdf", "--not-an-option", "--language", "it" };

            // Act
            var result = CommandLineParser.FindLastValue(args, OptionTable.Language);

            // Assert
            Assert.AreEqual("it", result);
        }

        /// <summary>
        /// An option at the end of the command line has no value
        /// </summary>
        [TestMethod]
        public void FindLastValue_OptionWithoutValue_ReturnsNull()
        {
            // Act
            var result = CommandLineParser.FindLastValue(new[] { "pdf", "--language" }, OptionTable.Language);

            // Assert
            Assert.IsNull(result);
        }

        #endregion

        #endregion
    }
}
