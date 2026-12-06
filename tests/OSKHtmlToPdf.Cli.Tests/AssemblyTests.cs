using System;
using System.Reflection;
using System.Resources;

namespace OSKHtmlToPdf.Cli.Tests
{
    /// <summary>
    /// Tests on the name and the attributes of the command line program assembly
    /// </summary>
    [TestClass]
    public class AssemblyTests
    {
        #region Constants

        /// <summary>
        /// Name of the library assembly
        /// </summary>
        private const string LIBRARYASSEMBLYNAME = "OSKHtmlToPdf";

        /// <summary>
        /// Culture of the neutral resources: English messages are the fallback for every culture without a translation
        /// </summary>
        private const string NEUTRALCULTURE = "en";

        #endregion

        #region Methods

        /// <summary>
        /// The program and library assemblies have names that differ also ignoring case, so that both are loaded and their
        /// files do not overwrite each other in the output folder on case-insensitive file systems
        /// </summary>
        [TestMethod]
        public void Name_ProgramAssembly_DiffersFromLibraryIgnoringCase()
        {
            // Arrange
            var programAssembly = typeof(Program).Assembly;
            var libraryAssembly = Assembly.Load(LIBRARYASSEMBLYNAME);

            // Act
            var programName = programAssembly.GetName().Name;
            var libraryName = libraryAssembly.GetName().Name;

            // Assert
            Assert.AreEqual(LIBRARYASSEMBLYNAME, libraryName);
            Assert.IsFalse(string.Equals(programName, libraryName, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// The program declares English as the language of its neutral resources
        /// </summary>
        [TestMethod]
        public void NeutralResourcesLanguage_ProgramAssembly_IsEnglish()
        {
            // Arrange
            var assembly = typeof(Program).Assembly;

            // Act
            var attribute = assembly.GetCustomAttribute<NeutralResourcesLanguageAttribute>();

            // Assert
            Assert.IsNotNull(attribute);
            Assert.AreEqual(NEUTRALCULTURE, attribute.CultureName);
        }

        #endregion
    }
}
