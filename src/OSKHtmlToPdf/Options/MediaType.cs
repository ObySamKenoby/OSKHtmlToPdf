namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// CSS media type emulated while a page is loaded and printed, which selects the style rules of the page
    /// (<c>@media screen</c> or <c>@media print</c>)
    /// </summary>
    public enum MediaType
    {
        /// <summary>
        /// The page is printed as it is shown on screen
        /// </summary>
        Screen,

        /// <summary>
        /// The page is printed with its print style rules
        /// </summary>
        Print
    }
}
