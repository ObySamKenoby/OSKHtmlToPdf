namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Kind of an object of a PDF document
    /// </summary>
    public enum PdfObjectKind
    {
        /// <summary>
        /// Page converted from HTML
        /// </summary>
        Page,

        /// <summary>
        /// Cover converted from HTML: it is converted like a page, but never receives headers, footers or outline entries
        /// </summary>
        Cover,

        /// <summary>
        /// Table of contents generated from the outline of the document with an XSL style sheet: it has no origin of its own
        /// and is converted like a page, with headers, footers and page numbers
        /// </summary>
        TableOfContents
    }
}
