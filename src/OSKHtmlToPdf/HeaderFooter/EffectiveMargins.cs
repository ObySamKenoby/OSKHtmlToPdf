using System;
using System.Globalization;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Margins with which an object is printed: the margins of the options are the distance of the content from the edge of
    /// the page and are a minimum, which grows when the header or the footer, with its spacing, does not fit in it
    /// </summary>
    /// <remarks>
    /// The margins are calculated for each object: covers and objects without headers and footers keep the margins of the
    /// options, and the measure of an object does not depend on the other objects. The left and right margins never change.
    /// </remarks>
    internal static class EffectiveMargins
    {
        #region Methods

        /// <summary>
        /// Calculates the margins of an object
        /// </summary>
        /// <param name="document">Options of the document: page size and margins</param>
        /// <param name="headerExtent">Space taken by the header above the content, strip and spacing, in points; 0 without
        /// header</param>
        /// <param name="footerExtent">Space taken by the footer below the content, strip and spacing, in points; 0 without
        /// footer</param>
        /// <param name="source">Description of the origin of the object, for the messages</param>
        /// <param name="report">Receives a debug message for each margin that grows</param>
        /// <returns>Margins of the object; the margins of the options if none grows</returns>
        /// <exception cref="ConversionException">The margins leave no space for the content
        /// (<see cref="ConversionError.PrintFailed"/>)</exception>
        public static Margins Calculate(PdfDocumentOptions document, double headerExtent, double footerExtent, string source,
            Action<MessageLevel, string> report)
        {
            var margins = document.Margins;
            var top     = GetMargin(margins.Top, headerExtent, Messages.MarginTopGrown, source, report);
            var bottom  = GetMargin(margins.Bottom, footerExtent, Messages.MarginBottomGrown, source, report);
            var height  = document.GetPageHeight().ToPoints();

            if (top.ToPoints() + bottom.ToPoints() >= height)
            {
                throw new ConversionException(ConversionError.PrintFailed, string.Format(CultureInfo.CurrentCulture,
                    Messages.PrintNoContentArea, source, top.ToPoints(), bottom.ToPoints(), height));
            }

            return ReferenceEquals(top, margins.Top) && ReferenceEquals(bottom, margins.Bottom)
                ? margins
                : new Margins(top, margins.Right, bottom, margins.Left);
        }

        /// <summary>
        /// Gets the margin of a side: the margin of the options, or the space of the strip if larger
        /// </summary>
        /// <param name="margin">Margin of the options</param>
        /// <param name="extent">Space of the strip and of its spacing, in points</param>
        /// <param name="message">Debug message of the growth: origin, old and new margin in points</param>
        /// <param name="source">Description of the origin of the object</param>
        /// <param name="report">Receives the debug message</param>
        /// <returns>Margin of the options, the same instance, or the new margin in points</returns>
        private static Length GetMargin(Length margin, double extent, string message, string source,
            Action<MessageLevel, string> report)
        {
            var result = margin;

            if (extent > margin.ToPoints())
            {
                result = new Length(extent, LengthUnit.Point);
                report(MessageLevel.Debug, string.Format(CultureInfo.CurrentCulture, message, source, margin.ToPoints(), extent));
            }

            return result;
        }

        #endregion
    }
}
