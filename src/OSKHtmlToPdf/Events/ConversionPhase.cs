namespace OSKHtmlToPdf.Events
{
    /// <summary>
    /// Phase of a conversion, in the order in which the phases are executed
    /// </summary>
    /// <remarks>
    /// The conversion to PDF goes from <see cref="LoadingPages"/> to <see cref="ComposingDocument"/>; the conversion to image
    /// has only <see cref="LoadingPages"/> and <see cref="CapturingImage"/>.
    /// </remarks>
    public enum ConversionPhase
    {
        /// <summary>
        /// The pages of the objects are being loaded in the browser
        /// </summary>
        LoadingPages,

        /// <summary>
        /// The documents of the headers and footers are being loaded and measured, and the margins of the objects adapted to
        /// them; only when at least one printed object, not a cover, has a header or a footer. The progress counts the distinct
        /// documents: the objects whose header or footer would load the same document in the same way share it
        /// </summary>
        LoadingHeadersAndFooters,

        /// <summary>
        /// The links between the loaded objects are being found, and their destinations marked for the composition
        /// </summary>
        ResolvingLinks,

        /// <summary>
        /// The loaded pages and covers are being printed to PDF by the browser
        /// </summary>
        PrintingPages,

        /// <summary>
        /// The tables of contents are being generated from the outline, loaded and printed, in more passes until their number
        /// of pages does not change; only when the document has at least one table of contents
        /// </summary>
        PrintingTableOfContents,

        /// <summary>
        /// The strips of the headers and footers are being printed, one for each page of their object, with the numbering of
        /// the pages and the other variables; only when at least one printed object, not a cover, has a header or a footer.
        /// The progress counts the distinct documents, each printed for all the objects that share it
        /// </summary>
        PrintingHeadersAndFooters,

        /// <summary>
        /// The printed PDFs are being composed into the final document: pages, strips of headers and footers, metadata and
        /// compression
        /// </summary>
        ComposingDocument,

        /// <summary>
        /// The loaded page is being captured to an image: width of the window, captured area and screenshot; only in the
        /// conversion to image, after <see cref="LoadingPages"/>, with a single step of progress
        /// </summary>
        CapturingImage
    }
}
