using System;
using System.Globalization;
using System.IO;
using System.Linq;
using OSKHelpers.Logging;
using OSKHtmlToPdf.Cli.Tests.TestSupport;
using OSKHtmlToPdf.Events;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Cli.Tests
{
    /// <summary>
    /// Tests of the messages on the standard error and in the log file
    /// </summary>
    [TestClass]
    public class MessageWriterTests
    {
        #region Constants

        private const string MESSAGE = "MESSAGETOKEN";

        #endregion

        #region Methods

        /// <summary>
        /// Only the messages at least as severe as the log level are written
        /// </summary>
        [TestMethod]
        public void Write_WarningLevel_WritesOnlyErrorsAndWarnings()
        {
            // Arrange
            var error  = new StringWriter();
            var writer = new MessageWriter(error, LogLevel.Warning, null);

            // Act
            writer.Write(MessageLevel.Error, "E" + MESSAGE);
            writer.Write(MessageLevel.Warning, "W" + MESSAGE);
            writer.Write(MessageLevel.Information, "I" + MESSAGE);
            writer.Write(MessageLevel.Debug, "D" + MESSAGE);

            // Assert
            var lines = error.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.HasCount(2, lines);
            Assert.EndsWith("E" + MESSAGE, lines[0]);
            Assert.EndsWith("W" + MESSAGE, lines[1]);
        }

        /// <summary>
        /// With the level none nothing is written, not even the errors
        /// </summary>
        [TestMethod]
        public void Write_NoneLevel_WritesNothing()
        {
            // Arrange
            var error  = new StringWriter();
            var writer = new MessageWriter(error, LogLevel.None, null);

            // Act
            writer.Write(MessageLevel.Error, MESSAGE);

            // Assert
            Assert.AreEqual(string.Empty, error.ToString());
        }

        /// <summary>
        /// The information messages have no prefix, the others have the prefix of their level
        /// </summary>
        [TestMethod]
        public void Write_DebugLevel_PrefixesAllButInformation()
        {
            // Arrange
            var error  = new StringWriter();
            var writer = new MessageWriter(error, LogLevel.Debug, null);

            // Act
            writer.Write(MessageLevel.Information, MESSAGE);
            writer.Write(MessageLevel.Error, MESSAGE);
            writer.Write(MessageLevel.Debug, MESSAGE);

            // Assert
            var lines = error.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.HasCount(3, lines);
            Assert.AreEqual(MESSAGE, lines[0]);
            Assert.AreNotEqual(MESSAGE, lines[1]);
            Assert.AreNotEqual(MESSAGE, lines[2]);
        }

        /// <summary>
        /// The writer of a line of the batch mode starts every message with the number of the line, before the prefix of the
        /// level, with the level of the writer of the batch (messages in English)
        /// </summary>
        [TestMethod]
        public void ForLine_Messages_StartWithLineNumber()
        {
            // Arrange
            var error           = new StringWriter();
            var writer          = new MessageWriter(error, LogLevel.Info, null);
            var previousCulture = CultureInfo.CurrentUICulture;

            // Act
            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo("en");

                var lineWriter = writer.ForLine(3);
                lineWriter.Write(MessageLevel.Information, MESSAGE);
                lineWriter.Write(MessageLevel.Error, MESSAGE);
                lineWriter.Write(MessageLevel.Debug, MESSAGE);
                writer.Write(MessageLevel.Information, MESSAGE);
            }
            finally
            {
                CultureInfo.CurrentUICulture = previousCulture;
            }

            // Assert
            var lines = error.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.HasCount(3, lines);
            Assert.AreEqual("line 3: " + MESSAGE, lines[0]);
            Assert.AreEqual("line 3: Error: " + MESSAGE, lines[1]);
            Assert.AreEqual(MESSAGE, lines[2]);
        }

        /// <summary>
        /// V6: with a log folder SimpleLog writes the messages and the unexpected errors to a file, and never to the console,
        /// where the standard output may carry the PDF
        /// </summary>
        [TestMethod]
        public void Write_LogPath_WritesLogFileAndNothingOnConsole()
        {
            // Arrange
            var previousOut   = Console.Out;
            var previousError = Console.Error;
            var consoleOut    = new StringWriter();
            var consoleError  = new StringWriter();
            var error         = new StringWriter();
            string logText;

            using (var folder = new TemporaryFolder())
            {
                // Act
                try
                {
                    Console.SetOut(consoleOut);
                    Console.SetError(consoleError);

                    var writer = new MessageWriter(error, LogLevel.Info, folder.Path);
                    writer.Write(MessageLevel.Information, "I" + MESSAGE);
                    writer.Write(MessageLevel.Debug, "D" + MESSAGE);
                    writer.WriteUnexpectedError(new InvalidOperationException("X" + MESSAGE));
                }
                finally
                {
                    Console.SetOut(previousOut);
                    Console.SetError(previousError);
                }

                logText = string.Concat(Directory.GetFiles(folder.Path).Select(File.ReadAllText));
            }

            // Assert
            Assert.AreEqual(string.Empty, consoleOut.ToString());
            Assert.AreEqual(string.Empty, consoleError.ToString());
            StringAssert.Contains(error.ToString(), "I" + MESSAGE);
            StringAssert.Contains(logText, "I" + MESSAGE);
            StringAssert.Contains(logText, "X" + MESSAGE);
            Assert.DoesNotContain("D" + MESSAGE, logText);
        }

        /// <summary>
        /// The levels of the library map to the levels of the log
        /// </summary>
        [TestMethod]
        [DataRow(MessageLevel.Error, LogLevel.Error)]
        [DataRow(MessageLevel.Warning, LogLevel.Warning)]
        [DataRow(MessageLevel.Information, LogLevel.Info)]
        [DataRow(MessageLevel.Debug, LogLevel.Debug)]
        public void ToLogLevel_MessageLevel_ReturnsLogLevel(MessageLevel level, LogLevel expected)
        {
            // Act
            var result = MessageWriter.ToLogLevel(level);

            // Assert
            Assert.AreEqual(expected, result);
        }

        #endregion
    }
}
