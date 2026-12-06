namespace OSKHtmlToPdf.Events
{
    /// <summary>
    /// Severity of a message raised during a conversion, from the most to the least severe
    /// </summary>
    public enum MessageLevel
    {
        /// <summary>
        /// Error that stops the conversion or the processing of an object
        /// </summary>
        Error,

        /// <summary>
        /// Problem that does not stop the conversion but may affect the result
        /// </summary>
        Warning,

        /// <summary>
        /// Progress of the conversion
        /// </summary>
        Information,

        /// <summary>
        /// Details useful to diagnose a problem
        /// </summary>
        Debug
    }
}
