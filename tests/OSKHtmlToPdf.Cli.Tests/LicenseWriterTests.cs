using System;
using System.IO;
using System.Text;

namespace OSKHtmlToPdf.Cli.Tests
{
    /// <summary>
    /// Tests of the license and of the notices embedded in the program
    /// </summary>
    [TestClass]
    public class LicenseWriterTests
    {
        #region Constants

        /// <summary>
        /// Folder of the output of the tests with the copies of the files of the root of the solution
        /// </summary>
        private const string ROOTFOLDER = "Root";

        #endregion

        #region Methods

        /// <summary>
        /// The embedded texts are the files of the root of the solution
        /// </summary>
        [TestMethod]
        [DataRow(LicenseWriter.LICENSERESOURCE, "LICENSE")]
        [DataRow(LicenseWriter.NOTICESRESOURCE, "THIRD-PARTY-NOTICES.txt")]
        [DataRow(LicenseWriter.DOTNETNOTICESRESOURCE, "THIRD-PARTY-NOTICES-DOTNET.txt")]
        public void ReadResource_EmbeddedText_EqualsFileOfRoot(string resource, string fileName)
        {
            // Arrange
            var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, ROOTFOLDER, fileName), Encoding.UTF8);

            // Act
            var result = LicenseWriter.ReadResource(resource);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The license comes first, followed by the notices and by the notices of .NET, separated by an empty line
        /// </summary>
        [TestMethod]
        public void Write_LicenseAndNotices_AreSeparatedByEmptyLine()
        {
            // Arrange
            var license       = LicenseWriter.ReadResource(LicenseWriter.LICENSERESOURCE).TrimEnd();
            var notices       = LicenseWriter.ReadResource(LicenseWriter.NOTICESRESOURCE).TrimEnd();
            var dotNetNotices = LicenseWriter.ReadResource(LicenseWriter.DOTNETNOTICESRESOURCE).TrimEnd();

            using (var writer = new StringWriter())
            {
                writer.NewLine = "\n";

                // Act
                LicenseWriter.Write(writer);

                // Assert
                Assert.AreEqual(license + "\n\n" + notices + "\n\n" + dotNetNotices + "\n", writer.ToString());
            }
        }

        /// <summary>
        /// A resource not embedded in the program is an error
        /// </summary>
        [TestMethod]
        public void ReadResource_MissingResource_ThrowsInvalidOperationException()
        {
            // Act and assert
            Assert.ThrowsExactly<InvalidOperationException>(() => LicenseWriter.ReadResource("OSKHtmlToPdf.Cli.Missing"));
        }

        #endregion
    }
}
