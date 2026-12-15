using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;

namespace OSKHtmlToPdf.Tests
{
    /// <summary>
    /// Tests of the fonts of the text on Linux: replacement of the common fonts of Windows described in the README
    /// </summary>
    public partial class PdfConverterTests
    {
        #region Constants

        /// <summary>
        /// Text of the test page of the fonts
        /// </summary>
        private const string FONTTOKEN = "FONTTOKEN";

        #endregion

        #region Methods

        #region Fonts

        /// <summary>
        /// Intervento 024: on Linux the common fonts of Windows are replaced with the Liberation font of the same metrics. The
        /// rules of the replacement are in the package fontconfig-config: without it Chromium prints every text in Liberation
        /// Mono, with no error. The font itself is accepted too, if it is installed
        /// </summary>
        /// <param name="fontFamily">Font family of the page</param>
        /// <param name="fontName">Beginning of the name of the font in the PDF, if the font is installed</param>
        /// <param name="replacementName">Beginning of the name of the replacement in the PDF</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("Arial",           "Arial",         "LiberationSans")]
        [DataRow("Times New Roman", "TimesNewRoman", "LiberationSerif")]
        [DataRow("Courier New",     "CourierNew",    "LiberationMono")]
        public async Task ConvertAsync_WindowsFontOnLinux_UsesFontWithSameMetrics(
            string fontFamily, string fontName, string replacementName)
        {
            // Arrange
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                Assert.Inconclusive("The replacement of the fonts is tested only on Linux");
            }

            var document = TestPdf.CreateDocument(HtmlSource.FromHtml(
                "<!DOCTYPE html><html><body><p style=\"font-family: '" + fontFamily + "'\">" + FONTTOKEN + "</p></body></html>"));

            // Act
            var pdf = await TestPdf.ConvertAsync(document);

            // Assert: the name of an embedded font has the prefix of the subset, e.g. AAAAAA+LiberationSans
            using (var reader = TestPdf.Open(pdf))
            {
                var names = TestPdf.FindWord(reader.GetPage(1), FONTTOKEN).Letters
                    .Select(letter => (letter.FontName ?? string.Empty).Split('+').Last())
                    .Distinct()
                    .ToArray();

                Assert.HasCount(1, names);
                Assert.IsTrue(names[0].StartsWith(fontName) || names[0].StartsWith(replacementName), names[0]);
            }
        }

        #endregion

        #endregion
    }
}
