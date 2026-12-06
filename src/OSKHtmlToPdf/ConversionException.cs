using System;

namespace OSKHtmlToPdf
{
    /// <summary>
    /// Error that stops a conversion; <see cref="Error"/> tells the cause and <see cref="Exception.Message"/> describes it in the
    /// language of <see cref="System.Globalization.CultureInfo.CurrentUICulture"/>
    /// </summary>
    /// <remarks>
    /// Invalid options are reported with <see cref="ArgumentException"/> and a cancellation requested by the caller with
    /// <see cref="OperationCanceledException"/>; warnings never stop a conversion and are raised only as events.
    /// </remarks>
    public class ConversionException : Exception
    {
        #region Properties

        /// <summary>
        /// Cause of the failed conversion
        /// </summary>
        public ConversionError Error { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the exception with its cause and a localized message
        /// </summary>
        /// <param name="error">Cause of the failed conversion</param>
        /// <param name="message">Localized description of the error</param>
        public ConversionException(ConversionError error, string message)
            : base(message)
        {
            Error = error;
        }

        /// <summary>
        /// Creates the exception with its cause, a localized message and the exception that caused it
        /// </summary>
        /// <param name="error">Cause of the failed conversion</param>
        /// <param name="message">Localized description of the error</param>
        /// <param name="innerException">Exception that caused the error</param>
        public ConversionException(ConversionError error, string message, Exception? innerException)
            : base(message, innerException)
        {
            Error = error;
        }

        #endregion
    }
}
