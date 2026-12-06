using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Variables of headers and footers: names, numbering of the pages of the document and values for each page
    /// </summary>
    /// <remarks>
    /// The values are calculated after the printing of all the objects, when the number of pages of each object and the pages
    /// of its headings are known. The copies of the document have the same values, with and without collation.
    /// </remarks>
    internal static class PageVariables
    {
        #region Constants

        /// <summary>
        /// Position of the page in the document, from 1, plus the page offset
        /// </summary>
        public const string PAGE = "page";

        /// <summary>
        /// Number of the first page: 1 plus the page offset
        /// </summary>
        public const string FROMPAGE = "frompage";

        /// <summary>
        /// Number of the last page: number of pages of one copy of the document plus the page offset
        /// </summary>
        public const string TOPAGE = "topage";

        /// <summary>
        /// Position of the page in its object, from 1
        /// </summary>
        public const string SITEPAGE = "sitepage";

        /// <summary>
        /// Number of pages of the object
        /// </summary>
        public const string SITEPAGES = "sitepages";

        /// <summary>
        /// Title of the object
        /// </summary>
        public const string TITLE = "title";

        /// <summary>
        /// Title of the document
        /// </summary>
        public const string DOCTITLE = "doctitle";

        /// <summary>
        /// URL or file path of the object; empty for the HTML in memory
        /// </summary>
        public const string WEBPAGE = "webpage";

        /// <summary>
        /// Date of the conversion in the short format of the culture
        /// </summary>
        public const string DATE = "date";

        /// <summary>
        /// Time of the conversion in the short format of the culture
        /// </summary>
        public const string TIME = "time";

        /// <summary>
        /// Date of the conversion in the ISO 8601 format
        /// </summary>
        public const string ISODATE = "isodate";

        /// <summary>
        /// Section of the page: entry of the first level of the outline of the object shown on the page
        /// (<see cref="OutlineBuilder.CalculateSections"/>)
        /// </summary>
        public const string SECTION = "section";

        /// <summary>
        /// Subsection of the page: entry of the second level of the outline shown on the page, a child of the section
        /// </summary>
        public const string SUBSECTION = "subsection";

        /// <summary>
        /// Subsubsection of the page: entry of the third level of the outline shown on the page, a child of the subsection
        /// </summary>
        public const string SUBSUBSECTION = "subsubsection";

        /// <summary>
        /// Standard format of the short date
        /// </summary>
        private const string SHORTDATEFORMAT = "d";

        /// <summary>
        /// Standard format of the short time
        /// </summary>
        private const string SHORTTIMEFORMAT = "t";

        /// <summary>
        /// Custom format of the ISO 8601 date
        /// </summary>
        private const string ISODATEFORMAT = "yyyy-MM-dd";

        #endregion

        #region Properties

        /// <summary>
        /// Names of the variables, in lower case
        /// </summary>
        public static IReadOnlyList<string> Names        { get; }
        /// <summary>
        /// Names of the section variables, known only after the printing
        /// </summary>
        public static IReadOnlyList<string> SectionNames { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Initializes the lists of the names of the variables
        /// </summary>
        static PageVariables()
        {
            Names = new[]
            {
                PAGE, FROMPAGE, TOPAGE, SITEPAGE, SITEPAGES, TITLE, DOCTITLE, WEBPAGE, DATE, TIME, ISODATE, SECTION, SUBSECTION,
                SUBSUBSECTION,
            };
            SectionNames = new[] { SECTION, SUBSECTION, SUBSUBSECTION };
        }

        #endregion

        #region Methods

        /// <summary>
        /// Finds a variable by name, without distinction between upper and lower case
        /// </summary>
        /// <param name="name">Name to find, e.g. <c>toPage</c></param>
        /// <returns>Name of the variable in lower case, e.g. <c>topage</c>; null if no variable has that name</returns>
        public static string? FindName(string name)
            => Names.FirstOrDefault(variable => string.Equals(variable, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Calculates the values of the variables and of the replacements for each page of each printed object
        /// </summary>
        /// <param name="objects">Printed objects, in the order of the document, covers included and skipped objects
        /// excluded; at least one</param>
        /// <param name="sections">Sections of each page of each object, in the same order
        /// (<see cref="OutlineBuilder.CalculateSections"/>)</param>
        /// <param name="title">Title of the document options; null or empty for the title of the first object</param>
        /// <param name="pageOffset">Number added to the position of each page</param>
        /// <param name="now">Date and time of the conversion, the same on every page</param>
        /// <param name="culture">Culture of the formats of date and time</param>
        /// <returns>For each object, in order, the values of each of its pages, in order: name of the variable or of the
        /// replacement → value</returns>
        public static IReadOnlyList<IReadOnlyList<IReadOnlyDictionary<string, string>>> Calculate(
            IReadOnlyList<NumberedObject> objects, IReadOnlyList<IReadOnlyList<PageSections>> sections, string? title, int pageOffset,
            DateTime now, CultureInfo culture)
        {
            var result = new List<IReadOnlyList<IReadOnlyDictionary<string, string>>>(objects.Count);

            // Values shared by all the pages; the numbers are calculated as long, so an extreme offset cannot overflow
            var documentTitle    = PdfComposer.GetDocumentTitle(title, objects[0].Title);
            var totalPages       = objects.Sum(numberedObject => (long)numberedObject.PageCount);
            var fromPage         = FormatNumber(1L + pageOffset);
            var toPage           = FormatNumber(totalPages + pageOffset);
            var firstPageNumbers = CalculateFirstPageNumbers(objects, pageOffset);

            for (var objectIndex = 0; objectIndex < objects.Count; objectIndex++)
            {
                var numberedObject = objects[objectIndex];
                var pages          = new List<IReadOnlyDictionary<string, string>>(numberedObject.PageCount);
                var objectValues   = CalculateKnownValues(numberedObject.Options, numberedObject.Title, documentTitle, now, culture);

                for (var pageIndex = 0; pageIndex < numberedObject.PageCount; pageIndex++)
                {
                    // The validation of the options keeps the replacements of the known values distinct from the variables
                    var values = new Dictionary<string, string>(objectValues, StringComparer.OrdinalIgnoreCase)
                    {
                        [PAGE]          = FormatNumber(firstPageNumbers[objectIndex] + pageIndex),
                        [FROMPAGE]      = fromPage,
                        [TOPAGE]        = toPage,
                        [SITEPAGE]      = FormatNumber(pageIndex + 1L),
                        [SITEPAGES]     = FormatNumber(numberedObject.PageCount),
                    };

                    AddSections(values, sections[objectIndex][pageIndex]);
                    pages.Add(values);
                }

                result.Add(pages);
            }

            return result;
        }

        /// <summary>
        /// Calculates the number of the first page of each object with the numbering of <c>[page]</c>: position of the page
        /// in the document, from 1, plus the page offset; the pages of all the objects count, covers included. The only rule of
        /// the numbering, for the variables and for the outline
        /// </summary>
        /// <param name="objects">Printed objects, in the order of the document</param>
        /// <param name="pageOffset">Number added to the position of each page</param>
        /// <returns>Number of the first page of each object, in order; the number of a page of an object is the number of its
        /// first page plus the index of the page in the object</returns>
        public static IReadOnlyList<long> CalculateFirstPageNumbers(IReadOnlyList<NumberedObject> objects, int pageOffset)
        {
            var result      = new List<long>(objects.Count);
            var pagesBefore = 0L;

            // Calculated as long, so an extreme offset cannot overflow
            foreach (var numberedObject in objects)
            {
                result.Add(pagesBefore + 1 + pageOffset);
                pagesBefore += numberedObject.PageCount;
            }

            return result;
        }

        /// <summary>
        /// Calculates the values of an object that do not depend on its pages and are known before the printing: title, title of
        /// the document, origin, date and time of the conversion and replacements; the text headers and footers are measured
        /// with them
        /// </summary>
        /// <param name="pageObject">Options of the object</param>
        /// <param name="title">Title of the object; null if unknown, and then left out</param>
        /// <param name="documentTitle">Title of the document; null if unknown, and then left out</param>
        /// <param name="now">Date and time of the conversion</param>
        /// <param name="culture">Culture of the formats of date and time</param>
        /// <returns>Name of the variable or of the replacement → value, without distinction between upper and lower case</returns>
        public static Dictionary<string, string> CalculateKnownValues(PdfObjectOptions pageObject, string? title,
            string? documentTitle, DateTime now, CultureInfo culture)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [WEBPAGE] = GetWebPage(pageObject.Source),
                [DATE]    = now.ToString(SHORTDATEFORMAT, culture),
                [TIME]    = now.ToString(SHORTTIMEFORMAT, culture),
                [ISODATE] = now.ToString(ISODATEFORMAT, CultureInfo.InvariantCulture),
            };

            if (title != null)
            {
                result[TITLE] = title;
            }

            if (documentTitle != null)
            {
                result[DOCTITLE] = documentTitle;
            }

            // The validation of the options keeps the replacements distinct from the variables
            foreach (var replacement in pageObject.Replacements)
            {
                result[replacement.Key] = replacement.Value;
            }

            return result;
        }

        /// <summary>
        /// Writes the values of the section variables
        /// </summary>
        /// <param name="values">Values of a page, or values known before the printing, by name of the variable</param>
        /// <param name="sections">Sections of the page; for the measure of a text header, the longest titles of each level
        /// (<see cref="OutlineBuilder.GetLongestTitles(PdfObjectOptions, IReadOnlyList{OutlineHeading})"/>)</param>
        public static void AddSections(IDictionary<string, string> values, PageSections sections)
        {
            values[SECTION]       = sections.Section;
            values[SUBSECTION]    = sections.Subsection;
            values[SUBSUBSECTION] = sections.Subsubsection;
        }

        /// <summary>
        /// Gets the value of the variable <c>[webpage]</c> of an object
        /// </summary>
        /// <param name="source">Origin of the object; null for a table of contents</param>
        /// <returns>URL for a URL, full path for a file, empty for the HTML in memory and for a table of contents</returns>
        private static string GetWebPage(HtmlSource? source)
            => source?.Url?.ToString() ?? source?.FilePath ?? string.Empty;

        /// <summary>
        /// Formats a page number without separators, independently of the culture
        /// </summary>
        /// <param name="number">Number to format</param>
        /// <returns>Digits of the number, with the sign if negative</returns>
        private static string FormatNumber(long number)
            => number.ToString(CultureInfo.InvariantCulture);

        #endregion
    }
}
