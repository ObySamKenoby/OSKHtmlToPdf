namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Part of the command line to which an option applies
    /// </summary>
    internal enum OptionScope
    {
        /// <summary>
        /// Option of the program, accepted by every command (help, version, messages, language)
        /// </summary>
        Common,

        /// <summary>
        /// Option of the whole conversion (page size and margins of the document, browser, network), accepted anywhere after
        /// the command
        /// </summary>
        Global,

        /// <summary>
        /// Option of a page: for the pdf command, written after an input it applies to that object, written before the first
        /// input it is the default of every object; for the image command it applies to the only page, wherever it is written
        /// </summary>
        Page,

        /// <summary>
        /// Option of a table of contents (title, style sheet, dotted lines): accepted only after the keyword toc, and applied to
        /// that table of contents
        /// </summary>
        TableOfContents,

        /// <summary>
        /// Option of the image command (size, crop, format, quality, transparency), accepted anywhere after the command
        /// </summary>
        Image
    }
}
