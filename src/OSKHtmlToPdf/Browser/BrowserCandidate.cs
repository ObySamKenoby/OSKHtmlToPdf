namespace OSKHtmlToPdf.Browser
{
    /// <summary>
    /// Possible location of the browser executable, with the place of the search it comes from
    /// </summary>
    internal sealed class BrowserCandidate
    {
        #region Properties

        /// <summary>
        /// Full path of the executable
        /// </summary>
        public string        Path   { get; }
        /// <summary>
        /// Place of the search the path comes from
        /// </summary>
        public BrowserSource Source { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the candidate
        /// </summary>
        /// <param name="path">Full path of the executable</param>
        /// <param name="source">Place of the search the path comes from</param>
        public BrowserCandidate(string path, BrowserSource source)
        {
            Path   = path;
            Source = source;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Returns the path and the source, for diagnostics
        /// </summary>
        /// <returns>Description of the candidate</returns>
        public override string ToString()
            => Source + ": " + Path;

        #endregion
    }
}
