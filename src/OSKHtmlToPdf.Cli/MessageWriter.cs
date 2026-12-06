using System;
using System.Globalization;
using System.IO;
using OSKHelpers.Logging;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Events;

namespace OSKHtmlToPdf.Cli
{
    /// <summary>
    /// Writes the messages of the program and of the library on the standard error, filtered by the log level, and to the log
    /// file of <see cref="SimpleLog"/> when a log folder is given. The standard output is never used: it may carry the PDF
    /// </summary>
    /// <remarks>
    /// The messages of the library arrive on thread pool threads, also at the same time: the writes are serialized.
    /// <see cref="SimpleLog"/> is configured only with a log folder, because its default folder (Logs next to the program) may
    /// not be writable; it never writes to the console.
    /// </remarks>
    internal sealed class MessageWriter
    {
        #region Constants

        /// <summary>
        /// Prefix of the name of the log file: OSKHtmlToPdfLogyyyyMMdd.txt
        /// </summary>
        private const string LOGFILEPREFIX = "OSKHtmlToPdf";

        #endregion

        #region Fields

        private readonly object     _lock;
        private readonly TextWriter _error;
        private readonly LogLevel   _level;
        private readonly bool       _logToFile;
        private readonly int?       _lineNumber;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the writer of the messages
        /// </summary>
        /// <param name="error">Standard error</param>
        /// <param name="level">Least severe level of the messages to write; <see cref="OSKHelpers.Logging.LogLevel.None"/> to write nothing</param>
        /// <param name="logPath">Folder of the log file; null to write no log file</param>
        public MessageWriter(TextWriter error, LogLevel level, string? logPath)
        {
            _lock       = new object();
            _error      = error;
            _level      = level;
            _logToFile  = logPath != null;
            _lineNumber = null;

            if (logPath != null)
            {
                SimpleLog.EnableConsoleLog = false;
                SimpleLog.LogPath          = logPath;
                SimpleLog.Prefix           = LOGFILEPREFIX;
                SimpleLog.LogLevel         = level;
            }
        }

        /// <summary>
        /// Creates a writer that adds the number of a line of the batch mode to the messages of another writer, sharing its
        /// destinations and its lock
        /// </summary>
        /// <param name="writer">Writer of the batch</param>
        /// <param name="lineNumber">Number of the line of the standard input</param>
        private MessageWriter(MessageWriter writer, int lineNumber)
        {
            _lock       = writer._lock;
            _error      = writer._error;
            _level      = writer._level;
            _logToFile  = writer._logToFile;
            _lineNumber = lineNumber;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Creates the writer of the messages of a line of the batch mode, which start with the number of the line
        /// </summary>
        /// <param name="lineNumber">Number of the line of the standard input, from 1</param>
        /// <returns>Writer with the same level and destinations</returns>
        public MessageWriter ForLine(int lineNumber)
            => new MessageWriter(this, lineNumber);

        /// <summary>
        /// Writes a message, if its level is enabled
        /// </summary>
        /// <param name="level">Level of the message</param>
        /// <param name="message">Localized text of the message</param>
        public void Write(MessageLevel level, string message)
        {
            var logLevel = ToLogLevel(level);

            if (IsEnabled(logLevel))
            {
                var line = Format(level, message, _lineNumber);

                lock (_lock)
                {
                    _error.WriteLine(line);
                }

                if (_logToFile)
                {
                    SimpleLog.Write(logLevel, line, null, false);
                }
            }
        }

        /// <summary>
        /// Writes an unexpected error: its message as an error, its details at the debug level; the log file always receives
        /// the stack trace
        /// </summary>
        /// <param name="exception">Unexpected error</param>
        public void WriteUnexpectedError(Exception exception)
        {
            Write(MessageLevel.Error, string.Format(CultureInfo.CurrentCulture, CliMessages.UnexpectedError, exception.Message));
            Write(MessageLevel.Debug, exception.ToString());

            if (_logToFile)
            {
                SimpleLog.LogError(exception, true);
            }
        }

        /// <summary>
        /// Tells whether the messages of a level are written
        /// </summary>
        /// <param name="level">Level of the messages</param>
        /// <returns>True if the level is at least as severe as the log level of the writer</returns>
        internal bool IsEnabled(LogLevel level)
            => _level != LogLevel.None && level <= _level;

        /// <summary>
        /// Converts the level of a message of the library into the level of the log
        /// </summary>
        /// <param name="level">Level of the message</param>
        /// <returns>Corresponding level of the log</returns>
        internal static LogLevel ToLogLevel(MessageLevel level)
        {
            LogLevel result;

            switch (level)
            {
                case MessageLevel.Error:
                    result = LogLevel.Error;
                    break;
                case MessageLevel.Warning:
                    result = LogLevel.Warning;
                    break;
                case MessageLevel.Information:
                    result = LogLevel.Info;
                    break;
                default:
                    result = LogLevel.Debug;
                    break;
            }

            return result;
        }

        /// <summary>
        /// Adds to a message the localized prefix of its level, and before it the number of the line of the batch mode; the
        /// information messages have no prefix of the level
        /// </summary>
        /// <param name="level">Level of the message</param>
        /// <param name="message">Text of the message</param>
        /// <param name="lineNumber">Number of the line of the batch mode; null outside the lines</param>
        /// <returns>Line to write</returns>
        private static string Format(MessageLevel level, string message, int? lineNumber)
        {
            string result;

            switch (level)
            {
                case MessageLevel.Error:
                    result = string.Format(CultureInfo.CurrentCulture, CliMessages.MessageError, message);
                    break;
                case MessageLevel.Warning:
                    result = string.Format(CultureInfo.CurrentCulture, CliMessages.MessageWarning, message);
                    break;
                case MessageLevel.Debug:
                    result = string.Format(CultureInfo.CurrentCulture, CliMessages.MessageDebug, message);
                    break;
                default:
                    result = message;
                    break;
            }

            if (lineNumber != null)
            {
                result = string.Format(CultureInfo.CurrentCulture, CliMessages.BatchLinePrefix, lineNumber, result);
            }

            return result;
        }

        #endregion
    }
}
