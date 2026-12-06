namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Categories of the tests that need more than the code under test
    /// </summary>
    internal static class TestCategories
    {
        #region Constants

        /// <summary>
        /// Tests that start a browser; inconclusive when the test browser is not available
        /// </summary>
        public const string INTEGRATION = "Integration";

        /// <summary>
        /// Tests that download from the network; excluded from the normal runs by the run settings of the project
        /// </summary>
        public const string DOWNLOAD = "Download";

        #endregion
    }
}
