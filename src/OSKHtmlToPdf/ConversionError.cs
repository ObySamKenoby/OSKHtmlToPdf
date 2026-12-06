namespace OSKHtmlToPdf
{
    /// <summary>
    /// Cause of a failed conversion, reported by <see cref="ConversionException.Error"/>
    /// </summary>
    public enum ConversionError
    {
        /// <summary>
        /// No browser was found: the given path does not exist, or no browser is installed in the searched locations
        /// </summary>
        BrowserNotFound,

        /// <summary>
        /// The browser was found but could not be started
        /// </summary>
        BrowserLaunchFailed,

        /// <summary>
        /// A page could not be loaded (network error or HTTP error status) and the load error handling requires to abort
        /// </summary>
        LoadFailed,

        /// <summary>
        /// The conversion did not complete within the timeout
        /// </summary>
        Timeout,

        /// <summary>
        /// There is nothing to print: every object was skipped because of a load error
        /// </summary>
        NoPageToPrint,

        /// <summary>
        /// The browser could not print a loaded page
        /// </summary>
        PrintFailed,

        /// <summary>
        /// The download of the browser with <see cref="Browser.BrowserInstaller"/> failed
        /// </summary>
        BrowserDownloadFailed,

        /// <summary>
        /// The PDF or the image was created but could not be written to the output stream or file
        /// </summary>
        OutputFailed,

        /// <summary>
        /// The printed PDFs could not be composed into the final document
        /// </summary>
        CompositionFailed,

        /// <summary>
        /// The image of a loaded page could not be captured: the crop area is outside the page, the image is larger than the
        /// limit of the browser, or the browser could not take the screenshot
        /// </summary>
        CaptureFailed,

        /// <summary>
        /// The browser stopped during the conversion (closed or terminated from outside): the host is no longer connected
        /// (<see cref="Browser.BrowserHost.IsConnected"/>) and must be replaced by a new one
        /// </summary>
        BrowserDisconnected
    }
}
