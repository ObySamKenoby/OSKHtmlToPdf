using System.Reflection;
using System.Resources;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests on the attributes of the library assembly
    /// </summary>
    [TestClass]
    public class AssemblyTests
    {
        #region Constants

        /// <summary>
        /// Culture of the neutral resources: English messages are the fallback for every culture without a translation
        /// </summary>
        private const string NEUTRALCULTURE = "en";

        #endregion

        #region Methods

        /// <summary>
        /// The library declares English as the language of its neutral resources
        /// </summary>
        [TestMethod]
        public void NeutralResourcesLanguage_LibraryAssembly_IsEnglish()
        {
            // Arrange
            var assembly = typeof(ConversionException).Assembly;

            // Act
            var attribute = assembly.GetCustomAttribute<NeutralResourcesLanguageAttribute>();

            // Assert
            Assert.IsNotNull(attribute);
            Assert.AreEqual(NEUTRALCULTURE, attribute.CultureName);
        }

        #endregion
    }
}
