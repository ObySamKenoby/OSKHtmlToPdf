using System.Collections.Generic;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Positional argument of the pdf command (input of a page or cover object, table of contents, or output) with the keyword
    /// written before it and the page options written after it; or input or output of the image command, without keyword and
    /// options
    /// </summary>
    internal sealed class ParsedObject
    {
        #region Properties

        /// <summary>
        /// Argument as written: path of a file, URL, "-" for the standard input or output, or the keyword "toc" itself for a
        /// table of contents
        /// </summary>
        public string            Location { get; }
        /// <summary>
        /// Keyword of the argument: "page" or "cover" written before the input, or "toc" for a table of contents; null if none,
        /// so the argument is a page or the output
        /// </summary>
        public string?           Keyword  { get; }
        /// <summary>
        /// Page options, and table of contents options for a table of contents, written after the argument, in order
        /// </summary>
        public List<OptionValue> Options  { get; }

        /// <summary>
        /// Tells whether the argument is the keyword "toc", which adds a table of contents without input
        /// </summary>
        public bool IsTableOfContents => Keyword == CommandLineParser.TOCKEYWORD;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a positional argument without options
        /// </summary>
        /// <param name="location">Argument as written</param>
        /// <param name="keyword">Keyword of the argument; null if none</param>
        public ParsedObject(string location, string? keyword)
        {
            Location = location;
            Keyword  = keyword;
            Options  = new List<OptionValue>();
        }

        #endregion
    }
}
