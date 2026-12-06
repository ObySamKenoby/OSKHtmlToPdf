using PdfSharp.Pdf;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests on the versions of the dependencies that carry license constraints
    /// </summary>
    [TestClass]
    public class DependencyTests
    {
        #region Constants

        /// <summary>
        /// Only PDFsharp version allowed: from 6.5.0 PDFsharp is licensed under AGPL-3.0, incompatible with BSD-3-Clause
        /// </summary>
        private const string PDFSHARPVERSION = "6.2.4.0";

        #endregion

        #region Methods

        /// <summary>
        /// The PDFsharp assembly used by the library is version 6.2.4, the last one licensed under MIT
        /// </summary>
        [TestMethod]
        public void AssemblyVersion_PdfSharp_IsLastMitVersion()
        {
            // Arrange
            var assembly = typeof(PdfDocument).Assembly;

            // Act
            var version = assembly.GetName().Version;

            // Assert
            Assert.IsNotNull(version);
            Assert.AreEqual(PDFSHARPVERSION, version.ToString());
        }

        #endregion
    }
}
