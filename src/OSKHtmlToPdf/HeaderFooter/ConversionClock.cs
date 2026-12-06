using System;
using System.Globalization;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Date, time and cultures of a conversion, read once when the conversion starts on the thread of the caller: the
    /// variables <c>[date]</c>, <c>[time]</c> and <c>[isodate]</c> are the same on every page, and the texts written in the
    /// document (the default title of the tables of contents) follow the language of the caller
    /// </summary>
    internal sealed class ConversionClock
    {
        #region Properties

        /// <summary>
        /// Date and time of the start of the conversion
        /// </summary>
        public DateTime    Now       { get; }
        /// <summary>
        /// Culture of the formats of date and time: the current culture of the caller
        /// </summary>
        public CultureInfo Culture   { get; }
        /// <summary>
        /// Culture of the texts written in the document: the current user interface culture of the caller
        /// </summary>
        public CultureInfo UICulture { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the clock of a conversion
        /// </summary>
        /// <param name="now">Date and time of the start of the conversion</param>
        /// <param name="culture">Culture of the formats of date and time</param>
        /// <param name="uiCulture">Culture of the texts written in the document</param>
        public ConversionClock(DateTime now, CultureInfo culture, CultureInfo uiCulture)
        {
            Now       = now;
            Culture   = culture;
            UICulture = uiCulture;
        }

        #endregion
    }
}
