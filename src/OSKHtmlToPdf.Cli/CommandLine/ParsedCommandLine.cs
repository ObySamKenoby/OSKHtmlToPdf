using System.Collections.Generic;
using System.Linq;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Command line split into command, options and positional arguments, with the values still as text: the values are read
    /// when they are applied to the settings
    /// </summary>
    internal sealed class ParsedCommandLine
    {
        #region Properties

        /// <summary>
        /// Command of the command line, written after the common options that precede it
        /// </summary>
        public CommandKind        Command      { get; }
        /// <summary>
        /// Common and global options, in the order of the command line; for the image command every option
        /// </summary>
        public List<OptionValue>  Options      { get; }
        /// <summary>
        /// Page options written before the first positional argument: the defaults of every page object
        /// </summary>
        public List<OptionValue>  PageDefaults { get; }
        /// <summary>
        /// Positional arguments of the pdf and image commands, in order, each with the page options of the pdf command written
        /// after it; the last one is the output
        /// </summary>
        public List<ParsedObject> Positionals  { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates an empty command line for the given command
        /// </summary>
        /// <param name="command">Command of the command line</param>
        public ParsedCommandLine(CommandKind command)
        {
            Command      = command;
            Options      = new List<OptionValue>();
            PageDefaults = new List<OptionValue>();
            Positionals  = new List<ParsedObject>();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Tells whether an option is written among the common and global options
        /// </summary>
        /// <param name="definition">Option to find</param>
        /// <returns>True if the option is written at least once</returns>
        public bool HasOption(OptionDefinition definition)
            => Options.Exists(option => option.Definition == definition);

        /// <summary>
        /// Gets every option of the command line: common and global options, default page options and options of the
        /// positional arguments
        /// </summary>
        /// <returns>Options in the order of the parts of the command line</returns>
        public IEnumerable<OptionValue> GetAllOptions()
            => Options.Concat(PageDefaults).Concat(Positionals.SelectMany(positional => positional.Options));

        #endregion
    }
}
