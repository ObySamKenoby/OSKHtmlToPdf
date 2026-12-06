using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Comparison of texts that contain local paths: on Windows the paths do not distinguish upper and lower case, and Chromium
    /// writes the drive letter of the file URLs in upper case, while the folder of the tests can have it in lower case
    /// </summary>
    internal static class TestPaths
    {
        #region Methods

        /// <summary>
        /// Prepares texts with local paths for an exact comparison: in upper case on Windows, unchanged elsewhere
        /// </summary>
        /// <param name="texts">Texts to compare</param>
        /// <returns>Texts ready for the comparison</returns>
        public static string[] ForComparison(IEnumerable<string> texts)
            => texts.Select(text => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? text.ToUpperInvariant() : text).ToArray();

        #endregion
    }
}
