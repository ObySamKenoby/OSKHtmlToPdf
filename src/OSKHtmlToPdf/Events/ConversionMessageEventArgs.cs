using System;

namespace OSKHtmlToPdf.Events
{
    /// <summary>
    /// Data of a message raised during a conversion: errors, warnings, progress and diagnostic details
    /// </summary>
    public class ConversionMessageEventArgs : EventArgs
    {
        #region Properties

        /// <summary>
        /// Severity of the message
        /// </summary>
        public MessageLevel Level { get; }

        /// <summary>
        /// Text of the message, in the language of <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>
        /// when the message was raised
        /// </summary>
        public string Message { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the data of a message
        /// </summary>
        /// <param name="level">Severity of the message</param>
        /// <param name="message">Localized text of the message</param>
        public ConversionMessageEventArgs(MessageLevel level, string message)
        {
            Level   = level;
            Message = message;
        }

        #endregion
    }
}
