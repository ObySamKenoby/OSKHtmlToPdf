using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using PdfSharp.Pdf.IO;
using PuppeteerSharp;
using PuppeteerSharp.Media;

namespace OSKHtmlToPdf.Rendering
{
    /// <summary>
    /// Prints a loaded page to PDF with the page size, orientation, margins, background and zoom of the options, and warns when
    /// the PDF has no fonts although the page has visible text (typically a system without fonts)
    /// </summary>
    /// <remarks>
    /// Before the printing the page size and the margins of the object are added to the page as a rule
    /// <c>@page { size; margin }</c>, so the orientation of <c>@page { size }</c> and the rules <c>@page { margin }</c> of the
    /// page have no effect (script <c>PageSizeStyle.js</c>, embedded resource of the assembly).
    /// </remarks>
    internal static class ObjectRenderer
    {
        #region Constants

        /// <summary>
        /// Unit of the dimensions passed to PuppeteerSharp
        /// </summary>
        private const string INCHUNIT = "in";

        /// <summary>
        /// Format of the dimensions in inches: plain decimal notation, never exponential, which PuppeteerSharp would not read
        /// </summary>
        private const string INCHFORMAT = "0.##########";

        /// <summary>
        /// Value of the print timeout of PuppeteerSharp that disables it: the conversion has its own overall timeout
        /// </summary>
        private const int NOTIMEOUT = 0;

        /// <summary>
        /// Expression that tells whether the page has visible text: a text node that is not blank, whose element is rendered and
        /// not hidden (checkVisibility, Chromium 105 or later; without it the element counts as visible)
        /// </summary>
        /// <remarks>
        /// document.body.innerText cannot be used: it depends on the layout and is empty when no font is installed, which is
        /// exactly the case to detect.
        /// </remarks>
        private const string VISIBLETEXTEXPRESSION =
            "(() => {"
            + " if (document.body === null) { return false; }"
            + " const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);"
            + " let found = false;"
            + " let node = walker.nextNode();"
            + " while (!found && node !== null) {"
            + "  const element = node.parentElement;"
            + "  found = node.data.trim().length > 0 && element !== null && (typeof element.checkVisibility !== 'function'"
            + "   || element.checkVisibility({ visibilityProperty: true }));"
            + "  node = walker.nextNode();"
            + " }"
            + " return found;"
            + " })()";

        /// <summary>
        /// Name of the embedded resource of the script that applies the page size of the options to the page
        /// </summary>
        private const string PAGESIZESCRIPTRESOURCE = "OSKHtmlToPdf.Rendering.PageSizeStyle.js";

        /// <summary>
        /// Rule of the page size of the options and of the margins of the object, with width, height and margins (top, right,
        /// bottom, left) in points: important, see <c>PageSizeStyle.js</c>
        /// </summary>
        private const string PAGESIZERULE = "@page {{ size: {0}pt {1}pt !important; margin: {2}pt {3}pt {4}pt {5}pt !important; }}";

        /// <summary>
        /// Format of the dimensions in points of the rule of the page size: plain decimal notation, as CSS requires
        /// </summary>
        private const string POINTFORMAT = "0.####";

        /// <summary>
        /// Key of the type of a PDF dictionary
        /// </summary>
        private const string TYPEKEY = "/Type";

        /// <summary>
        /// Type of the PDF dictionaries of the fonts
        /// </summary>
        private const string FONTTYPE = "/Font";

        #endregion

        #region Properties

        /// <summary>
        /// Script that applies the page size of the options to the page: a function of the rule of the page size
        /// </summary>
        private static string PageSizeScript { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Reads the script of the page size from the resources of the assembly
        /// </summary>
        static ObjectRenderer()
        {
            PageSizeScript = ReadPageSizeScript();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Prints the page to PDF
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="document">Options of the document: page size and orientation</param>
        /// <param name="pageObject">Object of the page: origin and rendering options</param>
        /// <param name="margins">Margins of the object: the margins of the document, grown for its header and footer
        /// (<see cref="HeaderFooter.EffectiveMargins"/>)</param>
        /// <param name="report">Receives the messages of the printing</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>Content of the PDF</returns>
        /// <exception cref="ConversionException">The browser could not print the page (<see cref="ConversionError.PrintFailed"/>)</exception>
        /// <exception cref="OperationCanceledException">The printing was cancelled</exception>
        public static async Task<byte[]> PrintAsync(IPage page, PdfDocumentOptions document, PdfObjectOptions pageObject,
            Margins margins, Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            var source         = pageObject.Description;
            var hasVisibleText = await HasVisibleTextAsync(page, source, report, cancellationToken).ConfigureAwait(false);
            var result         = await PrintPdfAsync(page, document.GetPageWidth(), document.GetPageHeight(), margins,
                pageObject.Web, source, error => string.Format(CultureInfo.CurrentCulture, Messages.PrintFailed, source, error),
                report, cancellationToken).ConfigureAwait(false);

            if (hasVisibleText)
            {
                CheckFonts(result, source, report);
            }

            return result;
        }

        /// <summary>
        /// Prints the strips of a header or footer, one for each page, on pages as large as a strip and without margins
        /// </summary>
        /// <param name="page">Loaded document of the header or footer, with a copy of its content for each page</param>
        /// <param name="width">Width of the strips</param>
        /// <param name="height">Height of the strips, without the line</param>
        /// <param name="web">Rendering options of the document of the header or footer: zoom and background</param>
        /// <param name="source">Description of the header or footer, for the messages</param>
        /// <param name="formatError">Formats the message of an error of the printing from the error</param>
        /// <param name="report">Receives the messages of the printing</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>Content of the PDF</returns>
        /// <exception cref="ConversionException">The browser could not print the strips (<see cref="ConversionError.PrintFailed"/>)</exception>
        /// <exception cref="OperationCanceledException">The printing was cancelled</exception>
        public static Task<byte[]> PrintStripsAsync(IPage page, Length width, Length height, WebOptions web, string source,
            Func<string, string> formatError, Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            return PrintPdfAsync(page, width, height, new Margins(new Length(0, LengthUnit.Point)), web, source, formatError,
                report, cancellationToken);
        }

        /// <summary>
        /// Adds the rule of the page size and margins to the page and prints it to PDF
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="width">Width of the pages, orientation applied</param>
        /// <param name="height">Height of the pages, orientation applied</param>
        /// <param name="margins">Margins of the pages</param>
        /// <param name="web">Rendering options: zoom and background</param>
        /// <param name="source">Description of the origin, for the messages</param>
        /// <param name="formatError">Formats the message of an error of the printing from the error</param>
        /// <param name="report">Receives the messages of the printing</param>
        /// <param name="cancellationToken">Cancels the printing</param>
        /// <returns>Content of the PDF</returns>
        /// <exception cref="ConversionException">The browser could not print the page (<see cref="ConversionError.PrintFailed"/>)</exception>
        /// <exception cref="OperationCanceledException">The printing was cancelled</exception>
        private static async Task<byte[]> PrintPdfAsync(IPage page, Length width, Length height, Margins margins, WebOptions web,
            string source, Func<string, string> formatError, Action<MessageLevel, string> report,
            CancellationToken cancellationToken)
        {
            byte[] result;

            await AddPageStyleAsync(page, width, height, margins, source, report, cancellationToken).ConfigureAwait(false);

            try
            {
                result = await page.PdfDataAsync(CreatePdfOptions(width, height, margins, web))
                    .WithCancellationAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new ConversionException(ConversionError.PrintFailed, formatError(ex.Message), ex);
            }

            return result;
        }

        /// <summary>
        /// Converts the options into the print options of PuppeteerSharp
        /// </summary>
        /// <param name="width">Width of the pages, orientation applied</param>
        /// <param name="height">Height of the pages, orientation applied</param>
        /// <param name="margins">Margins of the pages</param>
        /// <param name="web">Rendering options: zoom and background</param>
        /// <returns>Print options</returns>
        internal static PdfOptions CreatePdfOptions(Length width, Length height, Margins margins, WebOptions web)
        {
            // The page dimensions already have the orientation applied, so Landscape stays false; the size of the options
            // prevails over @page { size } of the page, and Chromium adds no header or footer of its own. The PDF is not tagged
            // (true by default in PuppeteerSharp): the importation in the composed document would lose the structure tree
            return new PdfOptions
            {
                Width               = ToInchText(width),
                Height              = ToInchText(height),
                Landscape           = false,
                MarginOptions       = new MarginOptions
                {
                    Top    = ToInchText(margins.Top),
                    Right  = ToInchText(margins.Right),
                    Bottom = ToInchText(margins.Bottom),
                    Left   = ToInchText(margins.Left),
                },
                PrintBackground     = web.Background,
                Scale               = (decimal)web.Zoom,
                PreferCSSPageSize   = false,
                DisplayHeaderFooter = false,
                Tagged              = false,
                Timeout             = NOTIMEOUT,
            };
        }

        /// <summary>
        /// Adds to the page a rule <c>@page { size; margin }</c> with the page size of the options, orientation applied, and the
        /// margins of the object, before and after the style sheets of the page (<c>PageSizeStyle.js</c>)
        /// </summary>
        /// <param name="page">Loaded page, ready to be printed</param>
        /// <param name="width">Width of the pages, orientation applied</param>
        /// <param name="height">Height of the pages, orientation applied</param>
        /// <param name="margins">Margins of the pages</param>
        /// <param name="source">Description of the origin, for the messages</param>
        /// <param name="report">Receives the warning if the rule cannot be added, and a debug message if it cannot precede the
        /// style sheets of the page (Content Security Policy)</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Task completed when the rule is applied</returns>
        /// <exception cref="OperationCanceledException">The operation was cancelled</exception>
        /// <remarks>
        /// With <see cref="PdfOptions.PreferCSSPageSize"/> disabled Chromium prints on the size of the print options, but still
        /// takes the orientation from <c>@page { size }</c> of the page (e.g. "A3 landscape" prints A4 landscape) and swaps the
        /// dimensions. With the size of the options in the page the orientation is always the one of the options, as in
        /// wkhtmltopdf, which ignored <c>@page { size }</c>. A rule <c>@page { margin }</c> of the page, instead, prevails over
        /// the margins of the print options (V5 of the plan of phase 4): the margins of the object in the same rule keep the
        /// content where the headers and footers expect it. If the rule cannot be added the page is printed anyway.
        /// </remarks>
        internal static async Task AddPageStyleAsync(IPage page, Length width, Length height, Margins margins, string source,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            var rule = string.Format(CultureInfo.InvariantCulture, PAGESIZERULE, ToPointText(width), ToPointText(height),
                ToPointText(margins.Top), ToPointText(margins.Right), ToPointText(margins.Bottom), ToPointText(margins.Left));

            try
            {
                var placedFirst = await page.EvaluateFunctionAsync<bool>(PageSizeScript, rule)
                    .WithCancellationAsync(cancellationToken).ConfigureAwait(false);

                if (!placedFirst)
                {
                    report(MessageLevel.Debug, string.Format(CultureInfo.CurrentCulture, Messages.PrintPageSizeNotFirst, source));
                }
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.PrintPageSizeFailed, source, ex.Message));
            }
        }

        /// <summary>
        /// Tells whether a PDF contains at least one font
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>True if the PDF has a font dictionary</returns>
        /// <remarks>
        /// Only the indirect objects are examined: Chromium always writes the fonts as indirect objects.
        /// </remarks>
        internal static bool ContainsFonts(byte[] pdf)
        {
            bool result;

            using (var stream = new MemoryStream(pdf, false))
            using (var reader = PdfReader.Open(stream, PdfDocumentOpenMode.Import))
            {
                result = reader.Internals.GetAllObjects()
                    .OfType<PdfSharp.Pdf.PdfDictionary>()
                    .Any(dictionary => dictionary.Elements.GetName(TYPEKEY) == FONTTYPE);
            }

            return result;
        }

        /// <summary>
        /// Tells whether the page has visible text; if the check fails the result is false, so no warning on the fonts is given
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="source">Description of the origin, for the messages</param>
        /// <param name="report">Receives the messages</param>
        /// <param name="cancellationToken">Cancels the check</param>
        /// <returns>True if the page has visible text</returns>
        /// <exception cref="OperationCanceledException">The check was cancelled</exception>
        internal static async Task<bool> HasVisibleTextAsync(IPage page, string source, Action<MessageLevel, string> report,
            CancellationToken cancellationToken)
        {
            var result = false;

            try
            {
                result = await page.EvaluateExpressionAsync<bool>(VISIBLETEXTEXPRESSION)
                    .WithCancellationAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                report(MessageLevel.Debug, string.Format(CultureInfo.CurrentCulture, Messages.PrintFontCheckFailed, source, ex.Message));
            }

            return result;
        }

        /// <summary>
        /// Warns when the PDF of a page with visible text contains no fonts: Chromium prints nothing for the text when no font
        /// is installed (typically a minimal Linux system)
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <param name="source">Description of the origin, for the messages</param>
        /// <param name="report">Receives the messages</param>
        private static void CheckFonts(byte[] pdf, string source, Action<MessageLevel, string> report)
        {
            var    containsFonts = false;
            string? error        = null;

            try
            {
                containsFonts = ContainsFonts(pdf);
            }
            catch (Exception ex)
            {
                // A PDF that PDFsharp cannot read is still a valid result of the conversion: only the check is lost
                error = ex.Message;
            }

            if (error != null)
            {
                report(MessageLevel.Debug, string.Format(CultureInfo.CurrentCulture, Messages.PrintFontCheckFailed, source, error));
            }
            else if (!containsFonts)
            {
                report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.PrintNoFonts, source));
            }
        }

        /// <summary>
        /// Converts a length into the text in inches read by PuppeteerSharp, e.g. "0.3937007874in"
        /// </summary>
        /// <param name="length">Length to convert</param>
        /// <returns>Length in inches with the unit</returns>
        private static string ToInchText(Length length)
            => length.ToInches().ToString(INCHFORMAT, CultureInfo.InvariantCulture) + INCHUNIT;

        /// <summary>
        /// Converts a length into the number of points written in the style sheet of the page size, e.g. "595.2756"
        /// </summary>
        /// <param name="length">Length to convert</param>
        /// <returns>Length in points, without the unit</returns>
        internal static string ToPointText(Length length)
            => length.ToPoints().ToString(POINTFORMAT, CultureInfo.InvariantCulture);

        /// <summary>
        /// Reads the script of the page size from the resources of the assembly
        /// </summary>
        /// <returns>Text of the script</returns>
        private static string ReadPageSizeScript()
        {
            string result;

            using (var stream = typeof(ObjectRenderer).Assembly.GetManifestResourceStream(PAGESIZESCRIPTRESOURCE)!)
            using (var reader = new StreamReader(stream))
            {
                result = reader.ReadToEnd();
            }

            return result;
        }

        #endregion
    }
}
