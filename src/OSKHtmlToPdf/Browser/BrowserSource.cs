namespace OSKHtmlToPdf.Browser
{
    /// <summary>
    /// Where the browser used by a <see cref="BrowserHost"/> was found
    /// </summary>
    public enum BrowserSource
    {
        /// <summary>
        /// Path given in <see cref="BrowserOptions.ExecutablePath"/>
        /// </summary>
        ExplicitPath,

        /// <summary>
        /// Path given in the environment variable <see cref="BrowserOptions.EXECUTABLEPATHVARIABLE"/>
        /// </summary>
        EnvironmentVariable,

        /// <summary>
        /// Build of chrome-headless-shell pinned by the library, installed by <see cref="BrowserInstaller"/>
        /// </summary>
        Cache,

        /// <summary>
        /// Chrome, Edge or Chromium installed in a standard location of the operating system
        /// </summary>
        Installed
    }
}
