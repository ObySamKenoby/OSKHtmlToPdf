namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Command of the command line, written first or after the common options
    /// </summary>
    internal enum CommandKind
    {
        /// <summary>
        /// No command: only common options, such as --help or --version
        /// </summary>
        None,

        /// <summary>
        /// Conversion of HTML to PDF (pdf)
        /// </summary>
        Pdf,

        /// <summary>
        /// Download of the pinned browser build into the cache (install-browser)
        /// </summary>
        InstallBrowser,

        /// <summary>
        /// Conversion of an HTML page to an image (image)
        /// </summary>
        Image
    }
}
