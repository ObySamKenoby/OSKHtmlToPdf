using System;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// The command line is not valid; the message is localized and is shown to the user, followed by a hint to the help
    /// </summary>
    internal sealed class CommandLineException : Exception
    {
        #region Constructors

        /// <summary>
        /// Creates the exception with a localized message
        /// </summary>
        /// <param name="message">Localized description of the problem</param>
        public CommandLineException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// Creates the exception with a localized message and the error that caused it
        /// </summary>
        /// <param name="message">Localized description of the problem</param>
        /// <param name="innerException">Error that caused the problem</param>
        public CommandLineException(string message, Exception innerException)
            : base(message, innerException)
        {
        }

        #endregion
    }
}
