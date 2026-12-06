using System.Linq;
using OSKHtmlToPdf.Cli.CommandLine;

namespace OSKHtmlToPdf.Cli.Tests.CommandLine
{
    /// <summary>
    /// Tests of the consistency of the table of the options
    /// </summary>
    [TestClass]
    public class OptionTableTests
    {
        #region Methods

        /// <summary>
        /// No two options share a long or a short name
        /// </summary>
        [TestMethod]
        public void AllOptions_Names_AreUnique()
        {
            // Arrange
            var names = OptionTable.AllOptions.Select(definition => OptionDefinition.LONGPREFIX + definition.LongName)
                .Concat(OptionTable.AllOptions.Where(definition => definition.ShortName != null)
                                             .Select(definition => OptionDefinition.SHORTPREFIX + definition.ShortName))
                .ToList();

            // Act
            var duplicates = names.GroupBy(name => name).Where(group => group.Count() > 1).Select(group => group.Key).ToList();

            // Assert
            Assert.IsEmpty(duplicates, string.Join(", ", duplicates));
        }

        /// <summary>
        /// The common options are all and only those of scope Common, and the language option is among them
        /// </summary>
        [TestMethod]
        public void CommonOptions_Scope_IsCommon()
        {
            // Act
            var commonScope = OptionTable.AllOptions.Where(definition => definition.Scope == OptionScope.Common).ToList();

            // Assert
            CollectionAssert.AreEqual(commonScope, OptionTable.CommonOptions.ToList());
            CollectionAssert.Contains(OptionTable.CommonOptions.ToList(), OptionTable.Language);
        }

        /// <summary>
        /// The common options are accepted by every command and without command; every other option by the pdf command, the
        /// image command or both
        /// </summary>
        [TestMethod]
        public void AllOptions_Commands_AreDeclared()
        {
            // Act
            var common      = OptionTable.CommonOptions.Where(definition => !System.Enum.GetValues(typeof(CommandKind)).Cast<CommandKind>()
                                                                                .All(definition.IsAcceptedBy))
                                                       .ToList();
            var conversions = OptionTable.AllOptions.Except(OptionTable.CommonOptions)
                                                    .Where(definition => definition.Commands.Count == 0
                                                                         || definition.Commands.Any(command => command != CommandKind.Pdf
                                                                                                               && command != CommandKind.Image))
                                                    .ToList();

            // Assert
            Assert.IsEmpty(common);
            Assert.IsEmpty(conversions, string.Join(", ", conversions.Select(definition => definition.DisplayName)));
        }

        /// <summary>
        /// The options of the image command only have the scope Image and are not accepted by the pdf command
        /// </summary>
        [TestMethod]
        public void ImageCommandOptions_ScopeAndCommands_AreImageOnly()
        {
            // Act
            var imageScope = OptionTable.AllOptions.Where(definition => definition.Scope == OptionScope.Image).ToList();

            // Assert
            CollectionAssert.AreEqual(imageScope, OptionTable.ImageCommandOptions.ToList());
            Assert.IsTrue(imageScope.All(definition => definition.IsAcceptedBy(CommandKind.Image) && !definition.IsAcceptedBy(CommandKind.Pdf)));
        }

        /// <summary>
        /// The image command accepts the options of loading, appearance, requests, network, browser and timeout, and none of
        /// those of the PDF document, of the headers and footers, of the links and of the outline
        /// </summary>
        [TestMethod]
        [DataRow("timeout", true)]
        [DataRow("browser", true)]
        [DataRow("no-sandbox", true)]
        [DataRow("proxy", true)]
        [DataRow("cookie", true)]
        [DataRow("cookie-jar", true)]
        [DataRow("allow-local-network-access", true)]
        [DataRow("zoom", true)]
        [DataRow("print-media-type", true)]
        [DataRow("user-style-sheet", true)]
        [DataRow("disable-javascript", true)]
        [DataRow("javascript-delay", true)]
        [DataRow("window-status", true)]
        [DataRow("run-script", true)]
        [DataRow("load-error-handling", true)]
        [DataRow("encoding", true)]
        [DataRow("custom-header", true)]
        [DataRow("post", true)]
        [DataRow("username", true)]
        [DataRow("allow", true)]
        [DataRow("no-images", true)]
        [DataRow("page-size", false)]
        [DataRow("viewport-size", false)]
        [DataRow("copies", false)]
        [DataRow("grayscale", false)]
        [DataRow("load-concurrency", false)]
        [DataRow("dump-outline", false)]
        [DataRow("background", false)]
        [DataRow("no-background", false)]
        [DataRow("enable-external-links", false)]
        [DataRow("exclude-from-outline", false)]
        [DataRow("header-left", false)]
        [DataRow("footer-html", false)]
        [DataRow("replace", false)]
        [DataRow("toc-header-text", false)]
        public void IsAcceptedBy_ImageCommand_AcceptsSharedOptionsOnly(string longName, bool expected)
        {
            // Arrange
            var definition = OptionTable.AllOptions.Single(option => option.LongName == longName);

            // Act
            var result = definition.IsAcceptedBy(CommandKind.Image);

            // Assert
            Assert.AreEqual(expected, result);
            Assert.IsTrue(definition.IsAcceptedBy(CommandKind.Pdf));
        }

        /// <summary>
        /// The options accepted only on the command line of the batch mode are the common options, the options of the
        /// browser, --dump-default-toc-xsl and --read-args-from-stdin itself
        /// </summary>
        [TestMethod]
        public void AllOptions_CommandLineOnly_AreCommonBrowserAndBatchOptions()
        {
            // Arrange
            var expected = OptionTable.CommonOptions.Select(definition => definition.LongName)
                .Concat(new[] { "browser", "no-sandbox", "allow-local-network-access", "dump-default-toc-xsl", "read-args-from-stdin" })
                .ToList();

            // Act
            var result = OptionTable.AllOptions.Where(definition => definition.CommandLineOnly)
                                               .Select(definition => definition.LongName)
                                               .ToList();

            // Assert
            CollectionAssert.AreEquivalent(expected, result);
            Assert.IsTrue(OptionTable.ReadArgumentsFromStandardInput.IsAcceptedBy(CommandKind.Pdf)
                          && OptionTable.ReadArgumentsFromStandardInput.IsAcceptedBy(CommandKind.Image));
        }

        #endregion
    }
}
