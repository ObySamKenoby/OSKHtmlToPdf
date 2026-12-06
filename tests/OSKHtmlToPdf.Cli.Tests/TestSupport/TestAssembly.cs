using OSKHtmlToPdf.Tests.TestSupport;

namespace OSKHtmlToPdf.Cli.Tests.TestSupport
{
    /// <summary>
    /// Cleanup of the whole test assembly (MSTest allows a single method of each kind per assembly)
    /// </summary>
    [TestClass]
    public class TestAssembly
    {
        #region Methods

        /// <summary>
        /// Closes the shared test server at the end of the tests
        /// </summary>
        [AssemblyCleanup]
        public static void Cleanup()
        {
            TestServer.CloseInstance();
        }

        #endregion
    }
}
