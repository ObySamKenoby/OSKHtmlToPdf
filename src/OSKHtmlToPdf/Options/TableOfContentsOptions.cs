using System;
using System.Globalization;
using OSKHtmlToPdf.Resources;
using OSKHtmlToPdf.Toc;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Options of a table of contents: title, links, dotted lines, text size and indentation of the levels, XSL style sheet
    /// </summary>
    /// <remarks>
    /// <para>
    /// The table of contents is the HTML produced by an XSL style sheet (XSLT 1.0) from the XML of the outline of the document
    /// (<see cref="Outline.DocumentOutline.ToXml"/>), with the page numbers of the document. Title, links, dotted lines, text
    /// size and indentation are passed to the style sheet as the parameters <c>title</c>, <c>links</c>, <c>dottedLines</c>,
    /// <c>textSizeShrink</c> and <c>levelIndentation</c> (in points): the default style sheet uses them, a custom style sheet
    /// can use them or ignore them.
    /// </para>
    /// <para>
    /// A custom style sheet runs without the function <c>document()</c> and without scripts; its <c>xsl:import</c> and
    /// <c>xsl:include</c> are resolved against its file, and so are the relative resources of the HTML it produces (images,
    /// style sheets).
    /// </para>
    /// </remarks>
    public sealed class TableOfContentsOptions
    {
        #region Constants

        /// <summary>
        /// Default factor of the text size of each level
        /// </summary>
        private const double DEFAULTTEXTSIZESHRINK = 0.8;

        /// <summary>
        /// Default indentation of each level, in millimeters
        /// </summary>
        private const double DEFAULTLEVELINDENTATIONMILLIMETERS = 4;

        #endregion

        #region Properties

        /// <summary>
        /// Text of the default style sheet, the one used when <see cref="StyleSheet"/> is null: a starting point for a custom
        /// style sheet
        /// </summary>
        public static string DefaultStyleSheet => TocGenerator.DefaultStyleSheetText;

        /// <summary>
        /// Title of the table of contents, written as its heading and as the title of its entry in the outline; null for the
        /// default title in the language of the user interface of the caller ("Table of Contents", "Sommario"); default null
        /// </summary>
        public string? Title            { get; set; }
        /// <summary>
        /// Makes each entry a link to its heading in the document; default true
        /// </summary>
        public bool    Links            { get; set; }
        /// <summary>
        /// Draws a dotted line between the text of each entry and its page number; default true
        /// </summary>
        public bool    DottedLines      { get; set; }
        /// <summary>
        /// Factor applied to the text size at each level below the first, a finite number greater than zero; default 0.8
        /// </summary>
        public double  TextSizeShrink   { get; set; }
        /// <summary>
        /// Indentation of each level below the first, not negative; default 4 mm
        /// </summary>
        public Length  LevelIndentation { get; set; }
        /// <summary>
        /// Path of a custom XSL style sheet, relative to the current directory or absolute; null for the default style sheet;
        /// default null. The file is read and compiled at the start of the conversion
        /// </summary>
        public string? StyleSheet       { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the options with the default values: default title, links and dotted lines, text size shrink 0.8,
        /// indentation 4 mm and default style sheet
        /// </summary>
        public TableOfContentsOptions()
        {
            Title            = null;
            Links            = true;
            DottedLines      = true;
            TextSizeShrink   = DEFAULTTEXTSIZESHRINK;
            LevelIndentation = new Length(DEFAULTLEVELINDENTATIONMILLIMETERS, LengthUnit.Millimeter);
            StyleSheet       = null;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options
        /// </summary>
        /// <exception cref="ArgumentException">A value is not valid</exception>
        internal void Validate()
        {
            if (double.IsNaN(TextSizeShrink) || double.IsInfinity(TextSizeShrink) || TextSizeShrink <= 0)
            {
                throw new ArgumentException(Messages.OptionTocTextSizeShrinkInvalid);
            }

            // The property is not nullable, but a caller without nullable analysis can set null
            if (LevelIndentation == null)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing,
                    nameof(PdfObjectOptions.TableOfContentsOptions) + "." + nameof(LevelIndentation)));
            }

            if (LevelIndentation.ToPoints() < 0)
            {
                throw new ArgumentException(Messages.OptionTocLevelIndentationNegative);
            }

            if (StyleSheet != null && StyleSheet.Trim().Length == 0)
            {
                throw new ArgumentException(Messages.OptionTocStyleSheetEmpty);
            }
        }

        #endregion
    }
}
