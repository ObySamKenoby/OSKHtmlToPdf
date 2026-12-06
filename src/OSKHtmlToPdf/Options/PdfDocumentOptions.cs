using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Options of a PDF document: page size and margins, conversion settings, network options and the objects that make up the
    /// document
    /// </summary>
    /// <remarks>
    /// The document contains one or more page and cover objects, converted in order, and optionally tables of contents,
    /// generated from the outline of the other objects.
    /// </remarks>
    /// <example>
    /// <code>
    /// var document = new PdfDocumentOptions();
    /// document.PaperSize   = PaperSize.Letter;
    /// document.Orientation = Orientation.Landscape;
    /// document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com")));
    /// </code>
    /// </example>
    public class PdfDocumentOptions
    {
        #region Constants

        /// <summary>
        /// Default width of the viewport in CSS pixels, the default of PuppeteerSharp
        /// </summary>
        private const int DEFAULTVIEWPORTWIDTH = 800;

        /// <summary>
        /// Default height of the viewport in CSS pixels, the default of PuppeteerSharp
        /// </summary>
        private const int DEFAULTVIEWPORTHEIGHT = 600;

        /// <summary>
        /// Default timeout of the whole conversion, in seconds; also of the conversion to image
        /// </summary>
        internal const int DEFAULTTIMEOUTSECONDS = 60;

        /// <summary>
        /// Minimum number of copies, also the default
        /// </summary>
        private const int MINIMUMCOPIES = 1;

        /// <summary>
        /// Default number of levels of the bookmarks
        /// </summary>
        private const int DEFAULTOUTLINEDEPTH = 4;

        /// <summary>
        /// Minimum number of documents loaded at the same time: one at a time
        /// </summary>
        private const int MINIMUMLOADCONCURRENCY = 1;

        /// <summary>
        /// Default number of documents loaded at the same time: beyond it the gain is smaller and the load of the browser
        /// grows (plan of intervention 014)
        /// </summary>
        private const int DEFAULTLOADCONCURRENCY = 4;

        #endregion

        #region Properties

        /// <summary>
        /// Standard page size, used when <see cref="PageWidth"/> and <see cref="PageHeight"/> are not set; default A4
        /// </summary>
        public PaperSize               PaperSize       { get; set; }
        /// <summary>
        /// Width of a custom page size in portrait orientation; set together with <see cref="PageHeight"/>, it replaces
        /// <see cref="PaperSize"/>
        /// </summary>
        public Length?                 PageWidth       { get; set; }
        /// <summary>
        /// Height of a custom page size in portrait orientation; set together with <see cref="PageWidth"/>, it replaces
        /// <see cref="PaperSize"/>
        /// </summary>
        public Length?                 PageHeight      { get; set; }
        /// <summary>
        /// Orientation of the pages; default <see cref="Orientation.Portrait"/>
        /// </summary>
        public Orientation             Orientation     { get; set; }
        /// <summary>
        /// Margins of the pages; default 10 mm on every side
        /// </summary>
        public Margins                 Margins         { get; set; }
        /// <summary>
        /// Size of the browser window for the screen layout of the pages; default 800 × 600
        /// </summary>
        public ViewportSize            ViewportSize    { get; set; }
        /// <summary>
        /// Maximum duration of the whole conversion (loading, waits and printing), greater than zero, or
        /// <see cref="Timeout.InfiniteTimeSpan"/> for no limit; default 60 seconds
        /// </summary>
        public TimeSpan                Timeout         { get; set; }
        /// <summary>
        /// Title of the PDF document; null or empty for the title of the first printed object, which the browser takes from
        /// the title of its page; default null
        /// </summary>
        public string?                 Title           { get; set; }
        /// <summary>
        /// Compresses the uncompressed streams of the composed PDF with the Flate filter; the streams written by the browser
        /// are already compressed and stay unchanged; default true
        /// </summary>
        public bool                    Compression     { get; set; }
        /// <summary>
        /// Number of copies of the objects in the document, at least 1; every copy has its own links, which point to the pages
        /// of the same copy; default 1
        /// </summary>
        public int                     Copies          { get; set; }
        /// <summary>
        /// Order of the pages with more copies: true to repeat the whole sequence of the pages for each copy (1-2-3, 1-2-3),
        /// false to repeat each page for each copy before the next one (1-1, 2-2, 3-3); default true
        /// </summary>
        public bool                    Collate         { get; set; }
        /// <summary>
        /// Shows the pages in shades of gray: a white rectangle with the <c>Saturation</c> blend mode covers every page, so
        /// text and graphics stay vectorial and extractable. The colors stay in the file: the effect is in the display and in
        /// the printing, and an image extracted from the PDF keeps its colors; default false
        /// </summary>
        public bool                    Grayscale       { get; set; }
        /// <summary>
        /// Number added to the position of each page in the document for the variables <c>[page]</c>, <c>[frompage]</c> and
        /// <c>[topage]</c> of headers and footers: with 0 the first page is 1, with -1 a cover of one page has number 0 and the
        /// following page number 1; the pages of the covers are counted; default 0
        /// </summary>
        public int                     PageOffset      { get; set; }
        /// <summary>
        /// Writes the bookmarks of the PDF, from the headings <c>h1</c>-<c>h6</c> of the objects included in the outline; the
        /// outline is built also without bookmarks, for the table of contents and the section variables; default true
        /// </summary>
        public bool                    Outline         { get; set; }
        /// <summary>
        /// Number of levels of the bookmarks, not negative: 0 writes no bookmark; the levels follow the nesting of the headings,
        /// not their tags, and the limit applies only to the bookmarks; default 4
        /// </summary>
        public int                     OutlineDepth    { get; set; }
        /// <summary>
        /// Maximum number of documents loaded at the same time, each in its own tab, at least 1: the pages and covers, then the
        /// documents of the headers and footers, whose text models share a single tab and are loaded one at a time. The waits
        /// of the documents (JavaScript delay, network) overlap; results,
        /// messages, progress and errors stay in the order of the objects. With 1 the documents are loaded one at a time, for
        /// pages that depend on cookies or data set by the pages before them; default 4
        /// </summary>
        public int                     LoadConcurrency { get; set; }
        /// <summary>
        /// Network options shared by all the documents of the conversion: proxy, initial cookies, certificate errors and access
        /// to the local network
        /// </summary>
        public NetworkOptions          Network         { get; }
        /// <summary>
        /// Objects of the document, pages, covers and tables of contents, in order; at least one page or cover
        /// </summary>
        public IList<PdfObjectOptions> Objects         { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the document options with the default values and no objects
        /// </summary>
        public PdfDocumentOptions()
        {
            PaperSize       = PaperSize.A4;
            PageWidth       = null;
            PageHeight      = null;
            Orientation     = Orientation.Portrait;
            Margins         = new Margins();
            ViewportSize    = new ViewportSize(DEFAULTVIEWPORTWIDTH, DEFAULTVIEWPORTHEIGHT);
            Timeout         = TimeSpan.FromSeconds(DEFAULTTIMEOUTSECONDS);
            Title           = null;
            Compression     = true;
            Copies          = MINIMUMCOPIES;
            Collate         = true;
            Grayscale       = false;
            PageOffset      = 0;
            Outline         = true;
            OutlineDepth    = DEFAULTOUTLINEDEPTH;
            LoadConcurrency = DEFAULTLOADCONCURRENCY;
            Network         = new NetworkOptions();
            Objects         = new List<PdfObjectOptions>();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options of the document and of its objects; the conversion calls it before starting
        /// </summary>
        /// <exception cref="ArgumentException">A value is not valid; the message is localized</exception>
        public void Validate()
        {
            CheckValueSet(PaperSize, nameof(PaperSize));
            CheckValueSet(Margins, nameof(Margins));
            CheckValueSet(ViewportSize, nameof(ViewportSize));

            ValidatePageSize();
            ValidateMargins();

            ValidateTimeout(Timeout);

            if (Copies < MINIMUMCOPIES)
            {
                throw new ArgumentException(Messages.OptionCopiesNotPositive);
            }

            if (OutlineDepth < 0)
            {
                throw new ArgumentException(Messages.OptionOutlineDepthNegative);
            }

            if (LoadConcurrency < MINIMUMLOADCONCURRENCY)
            {
                throw new ArgumentException(Messages.OptionLoadConcurrencyNotPositive);
            }

            Network.Validate();

            if (Objects.Count == 0)
            {
                throw new ArgumentException(Messages.OptionObjectsMissing);
            }

            foreach (var documentObject in Objects)
            {
                CheckValueSet(documentObject, nameof(Objects));
                documentObject.Validate();
            }

            // A table of contents lists the headings of the other objects: without them there is nothing to print
            if (Objects.All(documentObject => documentObject.Kind == PdfObjectKind.TableOfContents))
            {
                throw new ArgumentException(Messages.OptionObjectsOnlyTableOfContents);
            }
        }

        /// <summary>
        /// Gets the width of the pages, with the orientation applied
        /// </summary>
        /// <returns>Width of the pages</returns>
        internal Length GetPageWidth()
            => Orientation == Orientation.Landscape ? GetPortraitHeight() : GetPortraitWidth();

        /// <summary>
        /// Gets the height of the pages, with the orientation applied
        /// </summary>
        /// <returns>Height of the pages</returns>
        internal Length GetPageHeight()
            => Orientation == Orientation.Landscape ? GetPortraitWidth() : GetPortraitHeight();

        #region Validation

        /// <summary>
        /// Checks the custom page size and the size of the pages
        /// </summary>
        /// <exception cref="ArgumentException">Only one custom dimension is set, or a dimension is not greater than zero</exception>
        private void ValidatePageSize()
        {
            if ((PageWidth == null) != (PageHeight == null))
            {
                throw new ArgumentException(Messages.OptionPageSizeIncomplete);
            }

            if (GetPageWidth().ToPoints() <= 0 || GetPageHeight().ToPoints() <= 0)
            {
                throw new ArgumentException(Messages.OptionPageSizeNotPositive);
            }
        }

        /// <summary>
        /// Checks that the margins are set, not negative and smaller than the page
        /// </summary>
        /// <exception cref="ArgumentException">A margin is not set or negative, or the margins leave no printable area</exception>
        private void ValidateMargins()
        {
            CheckValueSet(Margins.Top, nameof(Margins) + "." + nameof(Margins.Top));
            CheckValueSet(Margins.Right, nameof(Margins) + "." + nameof(Margins.Right));
            CheckValueSet(Margins.Bottom, nameof(Margins) + "." + nameof(Margins.Bottom));
            CheckValueSet(Margins.Left, nameof(Margins) + "." + nameof(Margins.Left));

            var top    = Margins.Top.ToPoints();
            var right  = Margins.Right.ToPoints();
            var bottom = Margins.Bottom.ToPoints();
            var left   = Margins.Left.ToPoints();

            if (top < 0 || right < 0 || bottom < 0 || left < 0)
            {
                throw new ArgumentException(Messages.OptionMarginNegative);
            }

            if (left + right >= GetPageWidth().ToPoints() || top + bottom >= GetPageHeight().ToPoints())
            {
                throw new ArgumentException(Messages.OptionPrintableAreaEmpty);
            }
        }

        /// <summary>
        /// Checks the timeout of a conversion, also of the conversion to image
        /// </summary>
        /// <param name="timeout">Timeout of the conversion</param>
        /// <exception cref="ArgumentException">The timeout is not greater than zero and not infinite</exception>
        internal static void ValidateTimeout(TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero && timeout != System.Threading.Timeout.InfiniteTimeSpan)
            {
                throw new ArgumentException(Messages.OptionTimeoutNotPositive);
            }
        }

        /// <summary>
        /// Checks that an option is set, also of the conversion to image: the properties are not nullable, but a caller without nullable analysis can set null
        /// </summary>
        /// <param name="value">Value of the option</param>
        /// <param name="name">Name of the option, for the message</param>
        /// <exception cref="ArgumentException">The value is null</exception>
        internal static void CheckValueSet(object? value, string name)
        {
            if (value == null)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing, name));
            }
        }

        #endregion

        #region Page size

        /// <summary>
        /// Gets the width of the pages in portrait orientation: the custom width if both custom dimensions are set, otherwise
        /// the width of the standard size
        /// </summary>
        /// <returns>Width in portrait orientation</returns>
        private Length GetPortraitWidth()
            => PageWidth != null && PageHeight != null ? PageWidth : PaperSize.Width;

        /// <summary>
        /// Gets the height of the pages in portrait orientation: the custom height if both custom dimensions are set,
        /// otherwise the height of the standard size
        /// </summary>
        /// <returns>Height in portrait orientation</returns>
        private Length GetPortraitHeight()
            => PageWidth != null && PageHeight != null ? PageHeight : PaperSize.Height;

        #endregion

        #endregion
    }
}
