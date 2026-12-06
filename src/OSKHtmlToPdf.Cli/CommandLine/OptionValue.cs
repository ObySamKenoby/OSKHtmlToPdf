using System.Collections.Generic;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Option written in the command line, with its values as text
    /// </summary>
    internal sealed class OptionValue
    {
        #region Properties

        /// <summary>
        /// Definition of the option
        /// </summary>
        public OptionDefinition      Definition { get; }
        /// <summary>
        /// Values of the option as written, one for each argument of the definition; empty for an option without arguments
        /// </summary>
        public IReadOnlyList<string> Values     { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates an option written in the command line
        /// </summary>
        /// <param name="definition">Definition of the option</param>
        /// <param name="values">Values as written, one for each argument of the definition</param>
        public OptionValue(OptionDefinition definition, IReadOnlyList<string> values)
        {
            Definition = definition;
            Values     = values;
        }

        #endregion
    }
}
