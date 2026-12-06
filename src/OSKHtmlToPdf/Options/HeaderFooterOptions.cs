using System;
using System.Globalization;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Options of the header or of the footer of an object: three texts with variables, or an HTML document, and an optional
    /// line towards the content
    /// </summary>
    /// <remarks>
    /// The texts and the HTML document can contain the variables of the page: in a text a variable is written in square
    /// brackets, e.g. <c>[page]/[topage]</c>, without distinction between upper and lower case; in an HTML document the
    /// elements with the class of a variable, e.g. <c>&lt;span class="page"&gt;</c>, receive its value as text. The
    /// replacements of the object (<see cref="PdfObjectOptions.Replacements"/>) are used in the same way. A header is either
    /// text or HTML: the validation rejects both together.
    /// </remarks>
    public class HeaderFooterOptions
    {
        #region Constants

        /// <summary>
        /// Default font of the texts, as in wkhtmltopdf
        /// </summary>
        private const string DEFAULTFONTNAME = "Arial";

        /// <summary>
        /// Default font size of the texts in points, as in wkhtmltopdf
        /// </summary>
        private const double DEFAULTFONTSIZE = 12;

        #endregion

        #region Properties

        /// <summary>
        /// Text aligned to the left; null or empty for none
        /// </summary>
        public string?     Left     { get; set; }
        /// <summary>
        /// Centered text; null or empty for none
        /// </summary>
        public string?     Center   { get; set; }
        /// <summary>
        /// Text aligned to the right; null or empty for none
        /// </summary>
        public string?     Right    { get; set; }
        /// <summary>
        /// Font of the texts, with the generic <c>sans-serif</c> font as fallback; default Arial
        /// </summary>
        public string      FontName { get; set; }
        /// <summary>
        /// Font size of the texts in points, greater than zero; default 12
        /// </summary>
        public double      FontSize { get; set; }
        /// <summary>
        /// Draws a line between the header (or footer) and the content, also with an HTML document; default false
        /// </summary>
        public bool        Line     { get; set; }
        /// <summary>
        /// Distance between the header (or footer) and the content, not negative; default 0 mm
        /// </summary>
        /// <remarks>
        /// The margins of the document are the distance of the content from the edge of the page and are a minimum: the margin
        /// grows if the header and its spacing do not fit in it.
        /// </remarks>
        public Length      Spacing  { get; set; }
        /// <summary>
        /// HTML document of the header (or footer), loaded once for each object; null for none
        /// </summary>
        /// <remarks>
        /// The document inherits from the object JavaScript, JavaScript delay, console messages, load error handling,
        /// background, media type and zoom; the scripts to run, the window status and the user style sheet of the object are
        /// not applied. A load error follows the error handling of the object: with <see cref="LoadErrorHandling.Skip"/> the
        /// object is printed without the header. The document is laid out as wide as the space between the left and right
        /// margins, and the height of its body as loaded is the height of the header on every page: an element of a variable
        /// can hold sample text as long as its values. The content of the body is then copied once for each page, and the
        /// elements with the class of a variable receive its value as text; the scripts of the document do not run again for
        /// the copies, the canvases are copied with their drawing, and a fixed element is placed in the strip of each page.
        /// The <c>vh</c> units refer to the browser window when the document is measured and to the strip when it is printed,
        /// so they should be avoided.
        /// </remarks>
        public HtmlSource? Html     { get; set; }

        /// <summary>
        /// Tells whether at least one of the texts is set
        /// </summary>
        internal bool HasText
            => !string.IsNullOrEmpty(Left) || !string.IsNullOrEmpty(Center) || !string.IsNullOrEmpty(Right);

        /// <summary>
        /// Tells whether the header (or footer) is printed: it has at least a text, the line or an HTML document
        /// </summary>
        internal bool IsActive
            => HasText || Line || Html != null;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the options of an empty header or footer, with the default font and spacing
        /// </summary>
        public HeaderFooterOptions()
        {
            Left     = null;
            Center   = null;
            Right    = null;
            FontName = DEFAULTFONTNAME;
            FontSize = DEFAULTFONTSIZE;
            Line     = false;
            Spacing  = new Length(0, LengthUnit.Millimeter);
            Html     = null;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options
        /// </summary>
        /// <param name="name">Name of the option of the object (<c>Header</c> or <c>Footer</c>), for the messages</param>
        /// <exception cref="ArgumentException">A value is not valid, or texts and HTML document are set together</exception>
        internal void Validate(string name)
        {
            if (HasText && Html != null)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionHeaderFooterTextAndHtml, name));
            }

            if (string.IsNullOrWhiteSpace(FontName))
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionFontNameEmpty, name));
            }

            if (double.IsNaN(FontSize) || double.IsInfinity(FontSize) || FontSize <= 0)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionFontSizeNotPositive, name));
            }

            // The property is not nullable, but a caller without nullable analysis can set null
            if (Spacing == null)
            {
                throw new ArgumentException(
                    string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing, name + "." + nameof(Spacing)));
            }

            if (Spacing.ToPoints() < 0)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionSpacingNegative, name));
            }
        }

        #endregion
    }
}
