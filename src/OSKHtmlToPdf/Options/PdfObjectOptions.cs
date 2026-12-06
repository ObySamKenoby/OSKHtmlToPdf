using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Object of a PDF document: a page, a cover or a table of contents, with its origin and its load, request, rendering, link,
    /// header, footer and outline options
    /// </summary>
    /// <remarks>
    /// Objects are created with the factory methods <see cref="Page"/>, <see cref="Cover"/> and
    /// <see cref="TableOfContents(TableOfContentsOptions?)"/>. A table of contents has no origin: its HTML is generated from
    /// the outline of the document, and is loaded and printed with the options of the object like a page.
    /// </remarks>
    public sealed class PdfObjectOptions
    {
        #region Properties

        /// <summary>
        /// Kind of the object
        /// </summary>
        public PdfObjectKind               Kind                     { get; }
        /// <summary>
        /// Origin of the HTML of the object; null only for a table of contents, whose HTML is generated
        /// </summary>
        public HtmlSource?                 Source                   { get; }
        /// <summary>
        /// Load options
        /// </summary>
        public LoadOptions                 Load                     { get; }
        /// <summary>
        /// Request options: HTTP headers, POST fields, credentials, access to the local files and images; they apply also to the
        /// documents of the header and of the footer of the object, except the POST fields
        /// </summary>
        public RequestOptions              Requests                 { get; }
        /// <summary>
        /// Rendering options
        /// </summary>
        public WebOptions                  Web                      { get; }
        /// <summary>
        /// Keeps the links of the object to other web pages and files, which are not objects of the document; default true
        /// </summary>
        public bool                        ExternalLinks            { get; set; }
        /// <summary>
        /// Keeps the links of the object to its own elements and to the other objects of the document, which become links
        /// inside the PDF; default true
        /// </summary>
        public bool                        InternalLinks            { get; set; }
        /// <summary>
        /// Adds the headings <c>h1</c>-<c>h6</c> of the object to the outline: bookmarks, table of contents and section
        /// variables; default true. Ignored for a cover, which never has outline entries
        /// </summary>
        public bool                        IncludeInOutline         { get; set; }
        /// <summary>
        /// Adds to each heading of the object in the outline a link back to its entry in the first table of contents of the
        /// document, on the lines of the heading from the start of its text to the right margin; default false. Ignored for a
        /// cover and for a table of contents, which have no headings of their own, and without a table of contents
        /// </summary>
        public bool                        TableOfContentsBackLinks { get; set; }
        /// <summary>
        /// Header of the pages of the object; empty by default. Ignored for a cover
        /// </summary>
        public HeaderFooterOptions         Header                   { get; }
        /// <summary>
        /// Footer of the pages of the object; empty by default. Ignored for a cover
        /// </summary>
        public HeaderFooterOptions         Footer                   { get; }
        /// <summary>
        /// Replacements of the header and of the footer, name → value: used like the variables of the page, as
        /// <c>[name]</c> in the texts and as class <c>name</c> in the HTML documents; empty by default
        /// </summary>
        /// <remarks>
        /// Names are compared without distinction between upper and lower case; they must not be empty, contain spaces or
        /// square brackets, or be the name of a variable of the page (e.g. <c>page</c>).
        /// </remarks>
        public IDictionary<string, string> Replacements             { get; }
        /// <summary>
        /// Options of the table of contents: set only for a table of contents, null for the other kinds of object
        /// </summary>
        public TableOfContentsOptions?     TableOfContentsOptions   { get; }
        /// <summary>
        /// Description of the object for the messages: the description of its origin, or a localized text for a table of
        /// contents
        /// </summary>
        internal string                    Description              => Source?.ToString() ?? Messages.TableOfContentsDescription;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates an object with the default load, rendering and link options, no header, no footer and no replacements,
        /// included in the outline
        /// </summary>
        /// <param name="kind">Kind of the object</param>
        /// <param name="source">Origin of the HTML of the object; null for a table of contents</param>
        /// <param name="tableOfContents">Options of the table of contents; null for the other kinds of object</param>
        private PdfObjectOptions(PdfObjectKind kind, HtmlSource? source, TableOfContentsOptions? tableOfContents)
        {
            Kind                     = kind;
            Source                   = source;
            Load                     = new LoadOptions();
            Requests                 = new RequestOptions();
            Web                      = new WebOptions();
            ExternalLinks            = true;
            InternalLinks            = true;
            IncludeInOutline         = true;
            TableOfContentsBackLinks = false;
            Header                   = new HeaderFooterOptions();
            Footer                   = new HeaderFooterOptions();
            Replacements             = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            TableOfContentsOptions   = tableOfContents;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Creates a page object
        /// </summary>
        /// <param name="source">Origin of the HTML of the page</param>
        /// <returns>Page object with the default load and rendering options</returns>
        /// <exception cref="ArgumentNullException">The origin is null</exception>
        public static PdfObjectOptions Page(HtmlSource source)
            => new(PdfObjectKind.Page, source ?? throw new ArgumentNullException(nameof(source)), null);

        /// <summary>
        /// Creates a cover object, converted like a page; it never receives headers, footers or outline entries: its
        /// <see cref="Header"/>, <see cref="Footer"/>, <see cref="IncludeInOutline"/> and <see cref="TableOfContentsBackLinks"/>
        /// are ignored, but its pages count in the numbering of the document
        /// </summary>
        /// <param name="source">Origin of the HTML of the cover</param>
        /// <returns>Cover object with the default load and rendering options</returns>
        /// <exception cref="ArgumentNullException">The origin is null</exception>
        public static PdfObjectOptions Cover(HtmlSource source)
            => new(PdfObjectKind.Cover, source ?? throw new ArgumentNullException(nameof(source)), null);

        /// <summary>
        /// Creates a table of contents object: its HTML is generated from the outline of the document with an XSL style sheet
        /// and lists the headings of the objects included in the outline, itself included, with their page numbers
        /// </summary>
        /// <remarks>
        /// The table of contents has an entry in the outline with its title (bookmark, entry of the tables of contents, section
        /// of its pages), unless <see cref="IncludeInOutline"/> is false; its pages count in the numbering of the document, and it
        /// has headers and footers like a page. Its entries are links to the headings, which <see cref="InternalLinks"/> false
        /// removes; <see cref="TableOfContentsBackLinks"/> is ignored.
        /// </remarks>
        /// <param name="options">Options of the table of contents; null for the default options</param>
        /// <returns>Table of contents object with the default load and rendering options</returns>
        public static PdfObjectOptions TableOfContents(TableOfContentsOptions? options = null)
            => new(PdfObjectKind.TableOfContents, null, options ?? new TableOfContentsOptions());

        /// <summary>
        /// Checks the values of the options of the object
        /// </summary>
        /// <exception cref="ArgumentException">A value is not valid</exception>
        internal void Validate()
        {
            // The table of contents options are set only by the factory method of the table of contents
            TableOfContentsOptions?.Validate();
            Load.Validate();
            Requests.Validate(Source, Description);
            Web.Validate();
            Header.Validate(nameof(Header));
            Footer.Validate(nameof(Footer));
            ValidateReplacements();
        }

        /// <summary>
        /// Checks the names and the values of the replacements
        /// </summary>
        /// <exception cref="ArgumentException">A name is not valid or is the name of a variable, or a value is null</exception>
        private void ValidateReplacements()
        {
            foreach (var replacement in Replacements)
            {
                var name = replacement.Key;

                if (string.IsNullOrEmpty(name) || name.Any(character => char.IsWhiteSpace(character) || character == '[' || character == ']'))
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionReplacementNameInvalid, name));
                }

                if (PageVariables.FindName(name) != null)
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionReplacementNameReserved, name));
                }

                // The values are not nullable, but a caller without nullable analysis can set null
                if (replacement.Value == null)
                {
                    throw new ArgumentException(string.Format(
                        CultureInfo.CurrentCulture, Messages.OptionValueMissing, nameof(Replacements) + "[" + name + "]"));
                }
            }
        }

        #endregion
    }
}
