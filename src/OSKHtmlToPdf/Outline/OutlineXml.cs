using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace OSKHtmlToPdf.Outline
{
    /// <summary>
    /// XML of the outline: the file of <c>--dump-outline</c> and the input of the XSL style sheet of the table of contents
    /// </summary>
    /// <remarks>
    /// The structure and the namespace are the ones of wkhtmltopdf, so the style sheets written for it remain usable; the
    /// values of <c>link</c> and <c>backLink</c> are the ones of this library.
    /// </remarks>
    internal static class OutlineXml
    {
        #region Constants

        /// <summary>
        /// Namespace of the elements
        /// </summary>
        internal const string NAMESPACE = "http://wkhtmltopdf.org/outline";

        /// <summary>
        /// Host of the placeholder URLs of the items: the top-level domain <c>invalid</c> is reserved and never resolved
        /// </summary>
        internal const string LINKHOST = "outline.oskhtmltopdf.invalid";

        /// <summary>
        /// Start of the placeholder URLs of the items, followed by the identifier of the item
        /// </summary>
        private const string LINKPREFIX = "https://" + LINKHOST + "/";

        /// <summary>
        /// Start of the HTML identifiers of the items in the table of contents, followed by the identifier of the item
        /// </summary>
        private const string BACKLINKPREFIX = "oskhtmltopdf-outline-";

        /// <summary>
        /// Names of the elements
        /// </summary>
        private const string OUTLINEELEMENT = "outline";
        private const string ITEMELEMENT    = "item";

        /// <summary>
        /// Names of the attributes of an item
        /// </summary>
        private const string TITLEATTRIBUTE    = "title";
        private const string PAGEATTRIBUTE     = "page";
        private const string LINKATTRIBUTE     = "link";
        private const string BACKLINKATTRIBUTE = "backLink";

        /// <summary>
        /// Indentation of the nested elements
        /// </summary>
        private const string INDENTCHARS = "  ";

        /// <summary>
        /// End of line, the same on every platform
        /// </summary>
        private const string NEWLINE = "\n";

        #endregion

        #region Methods

        /// <summary>
        /// Writes an outline in XML
        /// </summary>
        /// <param name="outline">Outline of the document</param>
        /// <returns>XML document with its declaration, encoding UTF-8</returns>
        public static string Write(DocumentOutline outline)
        {
            string result;
            var    encoding = new UTF8Encoding(false);
            var    settings = new XmlWriterSettings
            {
                Encoding     = encoding,
                Indent       = true,
                IndentChars  = INDENTCHARS,
                NewLineChars = NEWLINE,
            };

            // Written in a stream, so the declaration has the encoding UTF-8 and not the UTF-16 of a string writer
            using (var stream = new MemoryStream())
            {
                using (var writer = XmlWriter.Create(stream, settings))
                {
                    writer.WriteStartDocument();
                    writer.WriteStartElement(OUTLINEELEMENT, NAMESPACE);
                    WriteItems(writer, outline.Items);
                    writer.WriteEndElement();
                    writer.WriteEndDocument();
                }

                result = encoding.GetString(stream.ToArray());
            }

            return result;
        }

        /// <summary>
        /// Gets the placeholder URL of an item, the value of its attribute <c>link</c>
        /// </summary>
        /// <param name="id">Identifier of the item</param>
        /// <returns>Absolute URL, e.g. <c>https://outline.oskhtmltopdf.invalid/3</c></returns>
        public static string GetLink(int id)
            => LINKPREFIX + id.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Tells whether a URI is a placeholder URL of the outline (<see cref="GetLink"/>), of a known item or not: the host is
        /// compared without distinction between upper and lower case, as the browser normalizes it
        /// </summary>
        /// <param name="uri">URI of a link; null for none</param>
        /// <returns>True for an absolute URI with the host of the placeholder URLs</returns>
        public static bool IsLink(string? uri)
            => TryParseLink(uri, out _);

        /// <summary>
        /// Reads the identifier of the item of a placeholder URL of the outline
        /// </summary>
        /// <param name="uri">URI of a link; null for none</param>
        /// <param name="id">Identifier of the item; 0 if the URI is not the placeholder URL of an item</param>
        /// <returns>True for a placeholder URL whose path is the identifier of an item, e.g.
        /// <c>https://outline.oskhtmltopdf.invalid/3</c></returns>
        public static bool TryGetLinkId(string? uri, out int id)
        {
            var result = false;

            id = 0;

            if (TryParseLink(uri, out var link))
            {
                // The path starts with the slash after the host
                result = int.TryParse(link.AbsolutePath.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out id);
            }

            return result;
        }

        /// <summary>
        /// Gets the HTML identifier of an item in the table of contents, the value of its attribute <c>backLink</c>
        /// </summary>
        /// <param name="id">Identifier of the item</param>
        /// <returns>Identifier, e.g. <c>oskhtmltopdf-outline-3</c></returns>
        public static string GetBackLink(int id)
            => BACKLINKPREFIX + id.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Parses a URI and tells whether it has the host of the placeholder URLs
        /// </summary>
        /// <param name="uri">URI of a link; null for none</param>
        /// <param name="link">Parsed URI; null if the URI is not a placeholder URL</param>
        /// <returns>True for an absolute URI with the host of the placeholder URLs</returns>
        private static bool TryParseLink(string? uri, [NotNullWhen(true)] out Uri? link)
        {
            var result = Uri.TryCreate(uri, UriKind.Absolute, out link)
                && string.Equals(link!.Host, LINKHOST, StringComparison.OrdinalIgnoreCase);

            if (!result)
            {
                link = null;
            }

            return result;
        }

        /// <summary>
        /// Writes items and their children
        /// </summary>
        /// <param name="writer">Writer of the XML, inside the parent element</param>
        /// <param name="items">Items to write, in order</param>
        private static void WriteItems(XmlWriter writer, IReadOnlyList<OutlineItem> items)
        {
            foreach (var item in items)
            {
                writer.WriteStartElement(ITEMELEMENT, NAMESPACE);
                writer.WriteAttributeString(TITLEATTRIBUTE, RemoveInvalidCharacters(item.Title));
                writer.WriteAttributeString(PAGEATTRIBUTE, item.PageNumber.ToString(CultureInfo.InvariantCulture));
                writer.WriteAttributeString(LINKATTRIBUTE, GetLink(item.Id));
                writer.WriteAttributeString(BACKLINKATTRIBUTE, GetBackLink(item.Id));
                WriteItems(writer, item.Children);
                writer.WriteEndElement();
            }
        }

        /// <summary>
        /// Removes the characters that XML does not allow (control characters, unpaired surrogates), which the writer would
        /// reject: a title comes from the text of a page or from its title
        /// </summary>
        /// <param name="text">Text to write</param>
        /// <returns>Text with only the characters allowed by XML</returns>
        private static string RemoveInvalidCharacters(string text)
        {
            var result = new StringBuilder(text.Length);

            for (var index = 0; index < text.Length; index++)
            {
                var character = text[index];

                if (XmlConvert.IsXmlChar(character))
                {
                    result.Append(character);
                }
                else if (index + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[index + 1], character))
                {
                    result.Append(character).Append(text[index + 1]);
                    index++;
                }
            }

            return result.ToString();
        }

        #endregion
    }
}
