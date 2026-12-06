using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OSKHtmlToPdf.Cli.Resources;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Splits a line of the standard input of the batch mode into arguments
    /// </summary>
    /// <remarks>
    /// Spaces and tabs separate the arguments. Double or single quotes enclose a part of an argument that contains spaces
    /// (<c>"C:\My pages\index.html"</c>, or <c>--title="A title"</c>); a double quote is written between single quotes and
    /// vice versa. There is no escape character, so the paths of Windows are written as they are. A line that is empty, made
    /// only of spaces, or whose first character that is not a space is <c>#</c> (a comment) gives no arguments.
    /// </remarks>
    internal static class BatchLineSplitter
    {
        #region Constants

        private const char SPACE        = ' ';
        private const char TAB          = '\t';
        private const char DOUBLEQUOTE  = '"';
        private const char SINGLEQUOTE  = '\'';
        private const char COMMENTSTART = '#';

        #endregion

        #region Methods

        /// <summary>
        /// Splits a line into arguments
        /// </summary>
        /// <param name="line">Line of the standard input, without the line terminator</param>
        /// <returns>Arguments of the line, without the quotes; empty for an empty line or a comment</returns>
        /// <exception cref="CommandLineException">A quote is not closed</exception>
        public static IReadOnlyList<string> Split(string line)
        {
            var result = new List<string>();

            if (!IsBlankOrComment(line))
            {
                var   argument   = new StringBuilder();
                var   inArgument = false;
                char? quote      = null;

                foreach (var character in line)
                {
                    if (quote != null)
                    {
                        // Inside quotes every character belongs to the argument, up to the same quote
                        if (character == quote)
                        {
                            quote = null;
                        }
                        else
                        {
                            argument.Append(character);
                        }
                    }
                    else if (character == SPACE || character == TAB)
                    {
                        if (inArgument)
                        {
                            result.Add(argument.ToString());
                            argument.Clear();
                            inArgument = false;
                        }
                    }
                    else if (character == DOUBLEQUOTE || character == SINGLEQUOTE)
                    {
                        // A pair of quotes starts an argument also when empty: "" is an empty argument
                        quote      = character;
                        inArgument = true;
                    }
                    else
                    {
                        argument.Append(character);
                        inArgument = true;
                    }
                }

                if (quote != null)
                {
                    throw new CommandLineException(string.Format(CultureInfo.CurrentCulture, CliMessages.BatchQuoteNotClosed, quote));
                }

                if (inArgument)
                {
                    result.Add(argument.ToString());
                }
            }

            return result;
        }

        /// <summary>
        /// Tells whether a line has no arguments: empty, made only of spaces and tabs, or a comment
        /// </summary>
        /// <param name="line">Line of the standard input</param>
        /// <returns>True if the line is ignored</returns>
        private static bool IsBlankOrComment(string line)
        {
            var trimmed = line.TrimStart(SPACE, TAB);

            return trimmed.Length == 0 || trimmed[0] == COMMENTSTART;
        }

        #endregion
    }
}
