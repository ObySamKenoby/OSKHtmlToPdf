using System.Collections.Generic;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.HeaderFooter
{
    /// <summary>
    /// Tests of the margins with which an object is printed: minimum margins of the options, growth for header and footer,
    /// debug messages and pages without space for the content
    /// </summary>
    [TestClass]
    public class EffectiveMarginsTests
    {
        #region Constants

        /// <summary>
        /// Description of the origin of the object in the messages
        /// </summary>
        private const string SOURCE = "page.html";

        /// <summary>
        /// Default margin of the options, 10 mm, in points
        /// </summary>
        private const double DEFAULTMARGINPOINTS = 10 * 72 / 25.4;

        /// <summary>
        /// Tolerance on the margins, in points
        /// </summary>
        private const double TOLERANCE = 0.0001;

        #endregion

        #region Methods

        /// <summary>
        /// Without header and footer, or with strips that fit in the margins, the margins of the options are returned as they
        /// are, without messages
        /// </summary>
        /// <param name="headerExtent">Space of the header in points</param>
        /// <param name="footerExtent">Space of the footer in points</param>
        [TestMethod]
        [DataRow(0, 0)]
        [DataRow(20, 28)]
        [DataRow(DEFAULTMARGINPOINTS, DEFAULTMARGINPOINTS)]
        public void Calculate_StripsWithinMargins_ReturnsMarginsOfOptions(double headerExtent, double footerExtent)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var messages = new List<(MessageLevel Level, string Text)>();

            // Act
            var margins = EffectiveMargins.Calculate(document, headerExtent, footerExtent, SOURCE,
                (level, message) => messages.Add((level, message)));

            // Assert
            Assert.AreSame(document.Margins, margins);
            Assert.IsEmpty(messages);
        }

        /// <summary>
        /// A header larger than the top margin makes it grow to the space of the header, with a debug message; the other
        /// margins stay the ones of the options
        /// </summary>
        [TestMethod]
        public void Calculate_HeaderLargerThanMargin_GrowsTopMarginWithDebugMessage()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var messages = new List<(MessageLevel Level, string Text)>();

            // Act
            var margins = EffectiveMargins.Calculate(document, 50, 0, SOURCE, (level, message) => messages.Add((level, message)));

            // Assert
            Assert.AreEqual(50, margins.Top.ToPoints(), TOLERANCE);
            Assert.AreSame(document.Margins.Bottom, margins.Bottom);
            Assert.AreSame(document.Margins.Left, margins.Left);
            Assert.AreSame(document.Margins.Right, margins.Right);
            Assert.HasCount(1, messages);
            Assert.AreEqual(MessageLevel.Debug, messages[0].Level);
            StringAssert.Contains(messages[0].Text, SOURCE);
        }

        /// <summary>
        /// A footer larger than the bottom margin makes it grow, with a debug message; the top margin stays the one of the
        /// options
        /// </summary>
        [TestMethod]
        public void Calculate_FooterLargerThanMargin_GrowsBottomMarginWithDebugMessage()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var messages = new List<(MessageLevel Level, string Text)>();

            // Act
            var margins = EffectiveMargins.Calculate(document, 0, 60.5, SOURCE, (level, message) => messages.Add((level, message)));

            // Assert
            Assert.AreEqual(60.5, margins.Bottom.ToPoints(), TOLERANCE);
            Assert.AreEqual(DEFAULTMARGINPOINTS, margins.Top.ToPoints(), TOLERANCE);
            Assert.HasCount(1, messages);
            Assert.AreEqual(MessageLevel.Debug, messages[0].Level);
        }

        /// <summary>
        /// The margins of the document options are not changed by the growth
        /// </summary>
        [TestMethod]
        public void Calculate_MarginsGrow_LeavesOptionsUnchanged()
        {
            // Arrange
            var document = new PdfDocumentOptions();

            // Act
            EffectiveMargins.Calculate(document, 80, 90, SOURCE, (level, message) => { });

            // Assert
            Assert.AreEqual(DEFAULTMARGINPOINTS, document.Margins.Top.ToPoints(), TOLERANCE);
            Assert.AreEqual(DEFAULTMARGINPOINTS, document.Margins.Bottom.ToPoints(), TOLERANCE);
        }

        /// <summary>
        /// Margins that leave no space for the content stop the printing of the object with PrintFailed
        /// </summary>
        /// <param name="headerExtent">Space of the header in points</param>
        /// <param name="footerExtent">Space of the footer in points</param>
        [TestMethod]
        [DataRow(900, 0)]
        [DataRow(0, 900)]
        [DataRow(420, 422)]
        public void Calculate_NoSpaceForContent_ThrowsPrintFailed(double headerExtent, double footerExtent)
        {
            // Arrange: A4, 841.89 points high
            var document = new PdfDocumentOptions();

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(
                () => EffectiveMargins.Calculate(document, headerExtent, footerExtent, SOURCE, (level, message) => { }));

            // Assert
            Assert.AreEqual(ConversionError.PrintFailed, exception.Error);
            StringAssert.Contains(exception.Message, SOURCE);
        }

        #endregion
    }
}
