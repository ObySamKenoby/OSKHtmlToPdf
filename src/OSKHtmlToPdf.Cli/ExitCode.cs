namespace OSKHtmlToPdf.Cli
{
    /// <summary>
    /// Exit codes of the command line program
    /// </summary>
    internal enum ExitCode
    {
        /// <summary>
        /// The command completed successfully
        /// </summary>
        Success = 0,

        /// <summary>
        /// The conversion failed: page not loaded, nothing to print, page not printed, document not composed, timeout expired,
        /// output not written or unexpected error
        /// </summary>
        ConversionFailed = 1,

        /// <summary>
        /// The command line is not valid: unknown command or option, missing or invalid value, invalid combination of options
        /// </summary>
        InvalidCommandLine = 2,

        /// <summary>
        /// No browser is available: not found, not started, or not downloaded by the install-browser command
        /// </summary>
        BrowserUnavailable = 3,

        /// <summary>
        /// The command was cancelled with Ctrl+C; 128 + 2 (SIGINT), the convention of the Unix shells
        /// </summary>
        Cancelled = 130
    }
}
