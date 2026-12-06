using System.Globalization;
using OSKHelpers.Logging;

namespace OSKHtmlToPdf.Cli
{
    /// <summary>
    /// Settings of the program given by the common options, accepted by every command
    /// </summary>
    internal sealed class ProgramSettings
    {
        #region Properties

        /// <summary>
        /// Shows the help instead of running the command (--help)
        /// </summary>
        public bool         ShowHelp    { get; set; }
        /// <summary>
        /// Shows the version instead of running the command (--version)
        /// </summary>
        public bool         ShowVersion { get; set; }
        /// <summary>
        /// Shows the license of the program and the notices of the third party components instead of running the command
        /// (--license)
        /// </summary>
        public bool         ShowLicense { get; set; }
        /// <summary>
        /// Least severe level of the messages shown on the standard error and written to the log file; default
        /// <see cref="LogLevel.Info"/>
        /// </summary>
        public LogLevel     LogLevel    { get; set; }
        /// <summary>
        /// Folder of the log file; null to write no log file
        /// </summary>
        public string?      LogPath     { get; set; }
        /// <summary>
        /// Language of the messages; null for the language of the system
        /// </summary>
        public CultureInfo? Language    { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the settings with the default values
        /// </summary>
        public ProgramSettings()
        {
            ShowHelp    = false;
            ShowVersion = false;
            ShowLicense = false;
            LogLevel    = LogLevel.Info;
            LogPath     = null;
            Language    = null;
        }

        #endregion
    }
}
