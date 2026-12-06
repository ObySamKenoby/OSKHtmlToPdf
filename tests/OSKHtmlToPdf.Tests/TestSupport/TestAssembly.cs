namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Initialization and cleanup of the whole test assembly (MSTest allows a single method of each kind per assembly)
    /// </summary>
    [TestClass]
    public class TestAssembly
    {
        #region Methods

        /// <summary>
        /// Closes the shared browser and the shared servers at the end of the tests
        /// </summary>
        [AssemblyCleanup]
        public static void Cleanup()
        {
            TestBrowser.CloseHost();
            TestServer.CloseInstance();
            TestHttpsServer.CloseInstance();
        }

        #endregion
    }
}
