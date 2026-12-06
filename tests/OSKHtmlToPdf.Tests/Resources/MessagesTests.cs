using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Tests.Resources
{
    /// <summary>
    /// Tests on the messages of the library: same keys and placeholders in English and Italian, no empty text, English as the
    /// fallback language
    /// </summary>
    [TestClass]
    public class MessagesTests
    {
        #region Constants

        /// <summary>
        /// Culture of the Italian satellite assembly
        /// </summary>
        private const string ITALIANCULTURE = "it";

        /// <summary>
        /// Specific Italian culture, resolved through its parent culture "it"
        /// </summary>
        private const string ITALIANSPECIFICCULTURE = "it-IT";

        /// <summary>
        /// Culture without a translation, for which the English messages are expected
        /// </summary>
        private const string UNTRANSLATEDCULTURE = "de-DE";

        /// <summary>
        /// Format placeholder such as {0} or {1:N2}: the group captures the index of the argument
        /// </summary>
        private const string PLACEHOLDERPATTERN = @"\{(\d+)[^{}]*\}";

        #endregion

        #region Methods

        /// <summary>
        /// The Italian satellite assembly is deployed and contains exactly the keys of the English neutral resources
        /// </summary>
        [TestMethod]
        public void Keys_ItalianResources_MatchNeutralResources()
        {
            // Arrange
            var neutral = ReadResources(CultureInfo.InvariantCulture);

            // Act
            var italian = ReadResources(new CultureInfo(ITALIANCULTURE));

            // Assert
            Assert.IsNotEmpty(neutral);
            CollectionAssert.AreEquivalent(neutral.Keys.ToList(), italian.Keys.ToList());
        }

        /// <summary>
        /// No message is empty, in English or in Italian
        /// </summary>
        [TestMethod]
        public void Values_AllLanguages_AreNotEmpty()
        {
            // Arrange
            var resources = ReadResources(CultureInfo.InvariantCulture).Concat(ReadResources(new CultureInfo(ITALIANCULTURE)));

            // Act
            var emptyKeys = resources.Where(resource => string.IsNullOrWhiteSpace(resource.Value))
                                     .Select(resource => resource.Key)
                                     .ToList();

            // Assert
            Assert.IsEmpty(emptyKeys, string.Join(", ", emptyKeys));
        }

        /// <summary>
        /// Every Italian message uses the same placeholders as the English one, so the same arguments fit both languages
        /// </summary>
        [TestMethod]
        public void Placeholders_ItalianResources_MatchNeutralResources()
        {
            // Arrange
            var neutral = ReadResources(CultureInfo.InvariantCulture);
            var italian = ReadResources(new CultureInfo(ITALIANCULTURE));

            // Act
            var mismatchedKeys = neutral.Where(resource => italian.ContainsKey(resource.Key)
                                                           && GetPlaceholders(resource.Value) != GetPlaceholders(italian[resource.Key]))
                                        .Select(resource => resource.Key)
                                        .ToList();

            // Assert
            Assert.IsEmpty(mismatchedKeys, string.Join(", ", mismatchedKeys));
        }

        /// <summary>
        /// A culture without a translation gets the English messages
        /// </summary>
        [TestMethod]
        public void GetString_UntranslatedCulture_ReturnsEnglish()
        {
            // Arrange
            var neutral = ReadResources(CultureInfo.InvariantCulture);
            var culture = new CultureInfo(UNTRANSLATEDCULTURE);

            // Act
            var mismatchedKeys = neutral.Where(resource => Messages.ResourceManager.GetString(resource.Key, culture) != resource.Value)
                                        .Select(resource => resource.Key)
                                        .ToList();

            // Assert
            Assert.IsEmpty(mismatchedKeys, string.Join(", ", mismatchedKeys));
        }

        /// <summary>
        /// The generated class follows the current UI culture: with a specific Italian culture it returns the Italian text
        /// </summary>
        [TestMethod]
        public void ErrorTimeout_ItalianUICulture_ReturnsItalian()
        {
            // Arrange
            var italian         = ReadResources(new CultureInfo(ITALIANCULTURE));
            var previousCulture = CultureInfo.CurrentUICulture;
            string message;

            // Act
            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(ITALIANSPECIFICCULTURE);
                message                      = Messages.ErrorTimeout;
            }
            finally
            {
                CultureInfo.CurrentUICulture = previousCulture;
            }

            // Assert
            Assert.AreEqual(italian[nameof(Messages.ErrorTimeout)], message);
        }

        #region Helper methods

        /// <summary>
        /// Reads the messages of a single culture, without falling back to the parent cultures
        /// </summary>
        /// <param name="culture">Culture to read; the invariant culture gives the neutral (English) resources</param>
        /// <returns>Messages by key; empty if the culture has no resources</returns>
        private static Dictionary<string, string> ReadResources(CultureInfo culture)
        {
            var result      = new Dictionary<string, string>();
            var resourceSet = Messages.ResourceManager.GetResourceSet(culture, true, false);

            if (resourceSet != null)
            {
                foreach (DictionaryEntry entry in resourceSet)
                {
                    result.Add((string)entry.Key, entry.Value as string ?? string.Empty);
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the distinct argument indexes used by the placeholders of a message, in ascending order
        /// </summary>
        /// <param name="message">Text of the message</param>
        /// <returns>Indexes separated by commas, e.g. "0,1"; empty if the message has no placeholders</returns>
        private static string GetPlaceholders(string message)
        {
            var indexes = Regex.Matches(message, PLACEHOLDERPATTERN)
                               .Cast<Match>()
                               .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
                               .Distinct()
                               .OrderBy(index => index);

            return string.Join(",", indexes);
        }

        #endregion

        #endregion
    }
}
