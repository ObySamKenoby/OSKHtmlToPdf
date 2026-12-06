using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// HTML document of a text header or footer, printed like an HTML header
    /// </summary>
    /// <remarks>
    /// The three texts stand in three columns of a grid as wide as the strip: the left text aligned to the left, the center
    /// text centered, the right text aligned to the right; a long text wraps inside its column. The columns are aligned
    /// towards the content of the page, at the bottom in a header and at the top in a footer, so the texts shorter than the
    /// strip touch the side of the content and a clipping removes only the lines farthest from it. Every <c>[name]</c> of a
    /// variable or of a replacement, without distinction between upper and lower case, becomes an element with the class of
    /// the variable, which contains its value if known before the printing (for the sections, the longest title of their
    /// level), otherwise its name, until the values of the page are written: the document is measured with these texts. An unknown name stays text. The columns are identified
    /// by attributes, not by classes, so a replacement cannot have the name of a column. The line is not part of the
    /// document: it is drawn for text and HTML headers alike.
    /// </remarks>
    internal static class HeaderFooterTemplate
    {
        #region Constants

        /// <summary>
        /// Variable in a text: a name in square brackets, without spaces and brackets; the group captures the name
        /// </summary>
        private const string VARIABLEPATTERN = @"\[([^\[\]\s]+)\]";

        /// <summary>
        /// Generic font family used when the font of the options is not available
        /// </summary>
        private const string FALLBACKFONTFAMILY = "sans-serif";

        /// <summary>
        /// Start of the document, up to the font family; the style keeps the spaces of the texts and wraps long words
        /// </summary>
        private const string DOCUMENTSTART =
            "<!DOCTYPE html>\n" +
            "<html>\n" +
            "<head>\n" +
            "<meta charset=\"utf-8\">\n" +
            "<style>\n" +
            "html, body { margin: 0; padding: 0; }\n" +
            "body { color: #000; font-family: ";

        /// <summary>
        /// Part of the document between the font family and the font size
        /// </summary>
        private const string DOCUMENTFONTSIZE = "; font-size: ";

        /// <summary>
        /// Part of the document between the font size and the vertical alignment of the columns
        /// </summary>
        private const string DOCUMENTALIGNMENT =
            "pt; }\n" +
            "[data-zones] { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); align-items: ";

        /// <summary>
        /// Part of the document between the vertical alignment of the columns and the texts
        /// </summary>
        private const string DOCUMENTBODY =
            "; }\n" +
            "[data-zone] { white-space: pre-wrap; overflow-wrap: anywhere; }\n" +
            "[data-zone=left] { text-align: left; }\n" +
            "[data-zone=center] { text-align: center; }\n" +
            "[data-zone=right] { text-align: right; }\n" +
            "</style>\n" +
            "</head>\n" +
            "<body><div data-zones>";

        /// <summary>
        /// End of the document, after the texts
        /// </summary>
        private const string DOCUMENTEND = "</div></body>\n</html>\n";

        /// <summary>
        /// Vertical alignment of the columns of a header: at the bottom, against the content below
        /// </summary>
        private const string HEADERALIGNMENT = "end";

        /// <summary>
        /// Vertical alignment of the columns of a footer: at the top, against the content above
        /// </summary>
        private const string FOOTERALIGNMENT = "start";

        /// <summary>
        /// Name of the column of the left text, in its attribute <c>data-zone</c>
        /// </summary>
        private const string LEFTZONE = "left";

        /// <summary>
        /// Name of the column of the center text, in its attribute <c>data-zone</c>
        /// </summary>
        private const string CENTERZONE = "center";

        /// <summary>
        /// Name of the column of the right text, in its attribute <c>data-zone</c>
        /// </summary>
        private const string RIGHTZONE = "right";

        #endregion

        #region Methods

        /// <summary>
        /// Creates the HTML document of a text header or footer
        /// </summary>
        /// <param name="options">Options of the header or footer: texts, font name and size</param>
        /// <param name="position">Header or footer, for the vertical alignment of the columns</param>
        /// <param name="replacementNames">Names of the replacements of the object</param>
        /// <param name="knownValues">Values of the variables and of the replacements known before the printing, written in
        /// place of their names, without distinction between upper and lower case</param>
        /// <returns>HTML document, to load without base location</returns>
        public static string Create(HeaderFooterOptions options, HeaderFooterPosition position, IEnumerable<string> replacementNames,
            IReadOnlyDictionary<string, string> knownValues)
        {
            var names = replacementNames.ToList();

            var html = new StringBuilder();
            html.Append(DOCUMENTSTART);
            html.Append(QuoteCssString(options.FontName)).Append(", ").Append(FALLBACKFONTFAMILY);
            html.Append(DOCUMENTFONTSIZE);
            html.Append(options.FontSize.ToString("R", CultureInfo.InvariantCulture));
            html.Append(DOCUMENTALIGNMENT);
            html.Append(position == HeaderFooterPosition.Header ? HEADERALIGNMENT : FOOTERALIGNMENT);
            html.Append(DOCUMENTBODY);
            AppendZone(html, LEFTZONE,   options.Left,   names, knownValues);
            AppendZone(html, CENTERZONE, options.Center, names, knownValues);
            AppendZone(html, RIGHTZONE,  options.Right,  names, knownValues);
            html.Append(DOCUMENTEND);

            return html.ToString();
        }

        /// <summary>
        /// Tells whether the text model of a header or footer contains at least one of the given variables, without
        /// distinction between upper and lower case
        /// </summary>
        /// <param name="options">Options of the header or footer</param>
        /// <param name="variableNames">Names of the variables, in lower case (<see cref="PageVariables.Names"/>)</param>
        /// <returns>True if one of the three texts contains one of the variables; false for an HTML document, which is
        /// measured as it is loaded</returns>
        public static bool ContainsAnyVariable(HeaderFooterOptions options, IReadOnlyCollection<string> variableNames)
        {
            var result = false;

            if (options.Html == null)
            {
                result = new[] { options.Left, options.Center, options.Right }
                    .Where(text => !string.IsNullOrEmpty(text))
                    .SelectMany(text => Regex.Matches(text, VARIABLEPATTERN).Cast<Match>())
                    .Select(match => PageVariables.FindName(match.Groups[1].Value))
                    .Any(name => name != null && variableNames.Contains(name));
            }

            return result;
        }

        /// <summary>
        /// Appends the column of a text, also when the text is empty, so the other texts keep their column
        /// </summary>
        /// <param name="html">Document being created</param>
        /// <param name="zone">Name of the column</param>
        /// <param name="text">Text of the column; null or empty for none</param>
        /// <param name="replacementNames">Names of the replacements of the object</param>
        /// <param name="knownValues">Values known before the printing, by name</param>
        private static void AppendZone(StringBuilder html, string zone, string? text, IReadOnlyList<string> replacementNames,
            IReadOnlyDictionary<string, string> knownValues)
        {
            html.Append("<div data-zone=\"").Append(zone).Append("\">");

            if (!string.IsNullOrEmpty(text))
            {
                html.Append(ConvertText(text!, replacementNames, knownValues));
            }

            html.Append("</div>");
        }

        /// <summary>
        /// Converts a text to HTML: the text is encoded, and each variable or replacement becomes an element with its class,
        /// which contains its value if known, otherwise its name
        /// </summary>
        /// <param name="text">Text with variables in square brackets</param>
        /// <param name="replacementNames">Names of the replacements of the object</param>
        /// <param name="knownValues">Values known before the printing, by name</param>
        /// <returns>HTML of the text</returns>
        private static string ConvertText(string text, IReadOnlyList<string> replacementNames,
            IReadOnlyDictionary<string, string> knownValues)
        {
            var result   = new StringBuilder();
            var position = 0;

            foreach (Match match in Regex.Matches(text, VARIABLEPATTERN))
            {
                var name = FindName(match.Groups[1].Value, replacementNames);

                // An unknown name stays in the text with its brackets
                if (name != null)
                {
                    var content = knownValues.TryGetValue(name, out var value) ? value : name;

                    result.Append(WebUtility.HtmlEncode(text.Substring(position, match.Index - position)));
                    result.Append("<span class=\"").Append(WebUtility.HtmlEncode(name)).Append("\">");
                    result.Append(WebUtility.HtmlEncode(content)).Append("</span>");
                    position = match.Index + match.Length;
                }
            }

            result.Append(WebUtility.HtmlEncode(text.Substring(position)));

            return result.ToString();
        }

        /// <summary>
        /// Finds a variable or a replacement by name, without distinction between upper and lower case
        /// </summary>
        /// <param name="name">Name written in the text</param>
        /// <param name="replacementNames">Names of the replacements of the object</param>
        /// <returns>Name of the variable in lower case, or name of the replacement as defined; null if unknown</returns>
        private static string? FindName(string name, IReadOnlyList<string> replacementNames)
            => PageVariables.FindName(name)
               ?? replacementNames.FirstOrDefault(replacement => string.Equals(replacement, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Writes a text as a CSS string in double quotes; quotes, backslashes, line breaks and "&lt;" are escaped, so the
        /// text cannot close the string or the style element
        /// </summary>
        /// <param name="text">Text to write</param>
        /// <returns>CSS string</returns>
        private static string QuoteCssString(string text)
        {
            var result = new StringBuilder("\"");

            foreach (var character in text)
            {
                if (character == '"' || character == '\\' || character == '<' || character < ' ')
                {
                    // Hexadecimal escape followed by a space, which ends it and is not part of the string
                    result.Append('\\').Append(((int)character).ToString("x", CultureInfo.InvariantCulture)).Append(' ');
                }
                else
                {
                    result.Append(character);
                }
            }

            result.Append('"');

            return result.ToString();
        }

        #endregion
    }
}
