using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;

namespace OSKHtmlToPdf.Tests.HeaderFooter
{
    /// <summary>
    /// Tests on the variables of headers and footers: names, numbering of the pages with covers and page offset, titles,
    /// origins, date and time, sections, replacements
    /// </summary>
    [TestClass]
    public class PageVariablesTests
    {
        #region Constants

        /// <summary>
        /// Title of the cover in the test documents
        /// </summary>
        private const string COVERTITLE = "Cover";

        /// <summary>
        /// Title of the first page in the test documents
        /// </summary>
        private const string FIRSTTITLE = "Chapter 1";

        /// <summary>
        /// Title of the second page in the test documents
        /// </summary>
        private const string SECONDTITLE = "Chapter 2";

        /// <summary>
        /// Culture with stable short formats of date and time
        /// </summary>
        private const string ITALIANCULTURE = "it-IT";

        #endregion

        #region Fields

        /// <summary>
        /// Date and time of the conversion in the tests: 4 March 2026, 15:07:09
        /// </summary>
        private static readonly DateTime _now;

        #endregion

        #region Constructors

        /// <summary>
        /// Initializes the date and time of the conversion in the tests
        /// </summary>
        static PageVariablesTests()
        {
            _now = new DateTime(2026, 3, 4, 15, 7, 9);
        }

        #endregion

        #region Methods

        #region Names

        /// <summary>
        /// The names of the variables are found without distinction between upper and lower case, and returned in lower case
        /// </summary>
        [TestMethod]
        [DataRow("page", "page")]
        [DataRow("toPage", "topage")]
        [DataRow("SITEPAGES", "sitepages")]
        [DataRow("DocTitle", "doctitle")]
        [DataRow("subsubsection", "subsubsection")]
        public void FindName_VariableInAnyCase_ReturnsLowerCaseName(string name, string expected)
        {
            // Act
            var result = PageVariables.FindName(name);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// A name that is not a variable is not found
        /// </summary>
        [TestMethod]
        [DataRow("pages")]
        [DataRow("author")]
        [DataRow("")]
        public void FindName_UnknownName_ReturnsNull(string name)
        {
            // Act
            var result = PageVariables.FindName(name);

            // Assert
            Assert.IsNull(result);
        }

        /// <summary>
        /// The names are the fourteen variables of wkhtmltopdf, in lower case
        /// </summary>
        [TestMethod]
        public void Names_All_AreTheVariablesInLowerCase()
        {
            // Arrange
            var expected = new[]
            {
                "page", "frompage", "topage", "sitepage", "sitepages", "title", "doctitle", "webpage", "date", "time", "isodate",
                "section", "subsection", "subsubsection",
            };

            // Act
            var names = PageVariables.Names;

            // Assert
            CollectionAssert.AreEquivalent(expected, names.ToList());
        }

        #endregion

        #region Numbering

        /// <summary>
        /// Without offset the pages are numbered from 1 across all the objects, the cover included
        /// </summary>
        [TestMethod]
        public void Calculate_NoOffset_NumbersPagesFromOneAcrossObjects()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = Calculate(objects, 0);

            // Assert
            CollectionAssert.AreEqual(new[] { "1", "2", "3", "4", "5", "6" }, GetAll(values, "page"));
            CollectionAssert.AreEqual(Enumerable.Repeat("1", 6).ToList(), GetAll(values, "frompage"));
            CollectionAssert.AreEqual(Enumerable.Repeat("6", 6).ToList(), GetAll(values, "topage"));
        }

        /// <summary>
        /// A positive offset is added to the position of every page, to the first and to the last page
        /// </summary>
        [TestMethod]
        public void Calculate_PositiveOffset_AddsOffsetToNumbers()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = Calculate(objects, 5);

            // Assert
            CollectionAssert.AreEqual(new[] { "6", "7", "8", "9", "10", "11" }, GetAll(values, "page"));
            Assert.AreEqual("6", values[0][0]["frompage"]);
            Assert.AreEqual("11", values[0][0]["topage"]);
        }

        /// <summary>
        /// With offset -1 a cover of one page has number 0 and the following page number 1
        /// </summary>
        [TestMethod]
        public void Calculate_OffsetMinusOne_CoverHasNumberZero()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = Calculate(objects, -1);

            // Assert
            CollectionAssert.AreEqual(new[] { "0", "1", "2", "3", "4", "5" }, GetAll(values, "page"));
            Assert.AreEqual("0", values[1][0]["frompage"]);
            Assert.AreEqual("5", values[1][0]["topage"]);
        }

        /// <summary>
        /// An extreme offset does not overflow: the numbers are calculated beyond the range of int
        /// </summary>
        [TestMethod]
        public void Calculate_MaximumOffset_DoesNotOverflow()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = Calculate(objects, int.MaxValue);

            // Assert
            Assert.AreEqual("2147483648", values[0][0]["page"]);
            Assert.AreEqual("2147483653", values[2][1]["topage"]);
        }

        /// <summary>
        /// The position of a page in its object and the number of pages of the object restart with each object
        /// </summary>
        [TestMethod]
        public void Calculate_MoreObjects_NumbersPagesInEachObject()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = Calculate(objects, 5);

            // Assert
            CollectionAssert.AreEqual(new[] { "1", "1", "2", "3", "1", "2" }, GetAll(values, "sitepage"));
            CollectionAssert.AreEqual(new[] { "1", "3", "3", "3", "2", "2" }, GetAll(values, "sitepages"));
        }

        /// <summary>
        /// There is one list of values for each object, with one entry for each of its pages
        /// </summary>
        [TestMethod]
        public void Calculate_MoreObjects_ReturnsValuesForEachPageOfEachObject()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = Calculate(objects, 0);

            // Assert
            Assert.HasCount(3, values);
            Assert.HasCount(1, values[0]);
            Assert.HasCount(3, values[1]);
            Assert.HasCount(2, values[2]);
        }

        /// <summary>
        /// The numbers have no thousands separator, whatever the culture
        /// </summary>
        [TestMethod]
        public void Calculate_LargeNumbers_HaveNoSeparators()
        {
            // Arrange
            var objects = new[] { CreateObject(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>A</p>")), 2, FIRSTTITLE) };

            // Act
            var values = PageVariables.Calculate(objects, CalculateSections(objects), null, 12344, _now, new CultureInfo(ITALIANCULTURE));

            // Assert
            Assert.AreEqual("12345", values[0][0]["page"]);
            Assert.AreEqual("12346", values[0][0]["topage"]);
        }

        /// <summary>
        /// The first page of each object has the number of the variable [page] on that page, the pages of the cover included
        /// </summary>
        [TestMethod]
        [DataRow(0, new long[] { 1, 2, 5 })]
        [DataRow(5, new long[] { 6, 7, 10 })]
        [DataRow(-1, new long[] { 0, 1, 4 })]
        public void CalculateFirstPageNumbers_Offset_ReturnsNumberOfFirstPageOfEachObject(int pageOffset, long[] expected)
        {
            // Arrange
            var objects = CreateObjects();
            var values  = Calculate(objects, pageOffset);

            // Act
            var result = PageVariables.CalculateFirstPageNumbers(objects, pageOffset);

            // Assert
            CollectionAssert.AreEqual(expected, result.ToList());
            CollectionAssert.AreEqual(
                expected.Select(number => number.ToString(CultureInfo.InvariantCulture)).ToList(),
                values.Select(pages => pages[0]["page"]).ToList());
        }

        #endregion

        #region Titles and origins

        /// <summary>
        /// Each object has its own title; the document title is the title of the first object if the options have none
        /// </summary>
        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        public void Calculate_NoDocumentTitle_UsesTitleOfFirstObject(string? title)
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = PageVariables.Calculate(objects, CalculateSections(objects), title, 0, _now, CultureInfo.InvariantCulture);

            // Assert
            CollectionAssert.AreEqual(
                new[] { COVERTITLE, FIRSTTITLE, FIRSTTITLE, FIRSTTITLE, SECONDTITLE, SECONDTITLE }, GetAll(values, "title"));
            CollectionAssert.AreEqual(Enumerable.Repeat(COVERTITLE, 6).ToList(), GetAll(values, "doctitle"));
        }

        /// <summary>
        /// The title of the options is the document title on every page
        /// </summary>
        [TestMethod]
        public void Calculate_DocumentTitle_UsesTitleOfOptions()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = PageVariables.Calculate(objects, CalculateSections(objects), "Book", 0, _now, CultureInfo.InvariantCulture);

            // Assert
            CollectionAssert.AreEqual(Enumerable.Repeat("Book", 6).ToList(), GetAll(values, "doctitle"));
            Assert.AreEqual(FIRSTTITLE, values[1][0]["title"]);
        }

        /// <summary>
        /// The web page is the URL for a URL, the full path for a file and empty for the HTML in memory
        /// </summary>
        [TestMethod]
        public void Calculate_SourceKinds_WritesWebPageOfEachKind()
        {
            // Arrange
            var path    = Path.Combine(Path.GetTempPath(), "chapter.html");
            var objects = new[]
            {
                CreateObject(PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com/chapter.html")), 1, FIRSTTITLE),
                CreateObject(PdfObjectOptions.Page(HtmlSource.FromFile(path)), 1, FIRSTTITLE),
                CreateObject(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>A</p>", Path.GetTempPath())), 1, FIRSTTITLE),
            };

            // Act
            var values = Calculate(objects, 0);

            // Assert
            Assert.AreEqual("https://example.com/chapter.html", values[0][0]["webpage"]);
            Assert.AreEqual(Path.GetFullPath(path), values[1][0]["webpage"]);
            Assert.AreEqual(string.Empty, values[2][0]["webpage"]);
        }

        #endregion

        #region Date, time and sections

        /// <summary>
        /// Date and time use the short formats of the culture given; the ISO date does not depend on the culture
        /// </summary>
        [TestMethod]
        public void Calculate_ItalianCulture_FormatsDateAndTimeOfCulture()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = PageVariables.Calculate(objects, CalculateSections(objects), null, 0, _now, new CultureInfo(ITALIANCULTURE));

            // Assert
            Assert.AreEqual("04/03/2026", values[0][0]["date"]);
            Assert.AreEqual("15:07", values[0][0]["time"]);
            Assert.AreEqual("2026-03-04", values[0][0]["isodate"]);
        }

        /// <summary>
        /// Date and time are the same on every page
        /// </summary>
        [TestMethod]
        public void Calculate_MorePages_SameDateAndTimeOnEveryPage()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = PageVariables.Calculate(objects, CalculateSections(objects), null, 0, _now, CultureInfo.InvariantCulture);

            // Assert
            CollectionAssert.AreEqual(Enumerable.Repeat("03/04/2026", 6).ToList(), GetAll(values, "date"));
            CollectionAssert.AreEqual(Enumerable.Repeat("15:07", 6).ToList(), GetAll(values, "time"));
            CollectionAssert.AreEqual(Enumerable.Repeat("2026-03-04", 6).ToList(), GetAll(values, "isodate"));
        }

        #endregion

        #region Sections

        /// <summary>
        /// The names of the section variables are section, subsection and subsubsection, among the names of the variables
        /// </summary>
        [TestMethod]
        public void SectionNames_All_AreTheSectionVariables()
        {
            // Act
            var names = PageVariables.SectionNames;

            // Assert
            CollectionAssert.AreEqual(new[] { "section", "subsection", "subsubsection" }, names.ToList());
            CollectionAssert.IsSubsetOf(names.ToList(), PageVariables.Names.ToList());
        }

        /// <summary>
        /// Objects without headings have empty sections on every page
        /// </summary>
        [TestMethod]
        [DataRow("section")]
        [DataRow("subsection")]
        [DataRow("subsubsection")]
        public void Calculate_NoHeadings_SectionsAreEmpty(string name)
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = Calculate(objects, 0);

            // Assert
            CollectionAssert.AreEqual(Enumerable.Repeat(string.Empty, 6).ToList(), GetAll(values, name));
        }

        /// <summary>
        /// Each page has the sections calculated for it, in the order of the objects and of their pages
        /// </summary>
        [TestMethod]
        public void Calculate_Sections_WritesSectionsOfEachPage()
        {
            // Arrange
            var objects  = CreateObjects();
            var sections = objects
                .Select((numberedObject, objectIndex) => (IReadOnlyList<PageSections>)Enumerable.Range(0, numberedObject.PageCount)
                    .Select(pageIndex => new PageSections($"S{objectIndex}.{pageIndex}", $"U{objectIndex}.{pageIndex}",
                        $"V{objectIndex}.{pageIndex}"))
                    .ToList())
                .ToList();

            // Act
            var values = PageVariables.Calculate(objects, sections, null, 0, _now, CultureInfo.InvariantCulture);

            // Assert
            CollectionAssert.AreEqual(new[] { "S0.0", "S1.0", "S1.1", "S1.2", "S2.0", "S2.1" }, GetAll(values, "section"));
            CollectionAssert.AreEqual(new[] { "U0.0", "U1.0", "U1.1", "U1.2", "U2.0", "U2.1" }, GetAll(values, "SubSection"));
            CollectionAssert.AreEqual(new[] { "V0.0", "V1.0", "V1.1", "V1.2", "V2.0", "V2.1" }, GetAll(values, "subsubsection"));
        }

        /// <summary>
        /// The sections are written in the values, also in the values known before the printing, and found in any case
        /// </summary>
        [TestMethod]
        public void AddSections_KnownValues_WritesSectionVariables()
        {
            // Arrange
            var options = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Page</p>"));
            var values  = PageVariables.CalculateKnownValues(options, FIRSTTITLE, COVERTITLE, _now, CultureInfo.InvariantCulture);

            // Act
            PageVariables.AddSections(values, new PageSections("Chapter", "Paragraph", string.Empty));

            // Assert
            Assert.AreEqual("Chapter", values["Section"]);
            Assert.AreEqual("Paragraph", values["subsection"]);
            Assert.AreEqual(string.Empty, values["SUBSUBSECTION"]);
            Assert.AreEqual(FIRSTTITLE, values["title"]);
        }

        #endregion

        #region Replacements

        /// <summary>
        /// The replacements of an object are among the values of its pages only, and are found in any case
        /// </summary>
        [TestMethod]
        public void Calculate_Replacements_AddsReplacementsOfEachObject()
        {
            // Arrange
            var objects = CreateObjects();
            objects[1].Options.Replacements["Author"] = "Ada";
            objects[2].Options.Replacements["edition"] = "Second";

            // Act
            var values = Calculate(objects, 0);

            // Assert
            Assert.AreEqual("Ada", values[1][2]["author"]);
            Assert.IsFalse(values[1][0].ContainsKey("edition"));
            Assert.AreEqual("Second", values[2][1]["EDITION"]);
            Assert.IsFalse(values[2][0].ContainsKey("Author"));
            Assert.IsFalse(values[0][0].ContainsKey("Author"));
        }

        /// <summary>
        /// The pages contain all the variables, also without replacements
        /// </summary>
        [TestMethod]
        public void Calculate_NoReplacements_ContainsAllVariables()
        {
            // Arrange
            var objects = CreateObjects();

            // Act
            var values = Calculate(objects, 0);

            // Assert
            CollectionAssert.AreEquivalent(PageVariables.Names.ToList(), values[1][1].Keys.ToList());
        }

        #endregion

        #region Known values

        /// <summary>
        /// The values known before the printing are titles, origin, date, time and replacements, found in any case; the page
        /// numbers and the sections are left out
        /// </summary>
        [TestMethod]
        public void CalculateKnownValues_KnownTitles_ReturnsValuesWithoutNumbersAndSections()
        {
            // Arrange
            var options = PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com/1.html"));
            options.Replacements["Author"] = "Ada";

            // Act
            var values = PageVariables.CalculateKnownValues(options, FIRSTTITLE, COVERTITLE, _now, new CultureInfo(ITALIANCULTURE));

            // Assert
            CollectionAssert.AreEquivalent(new[] { "webpage", "date", "time", "isodate", "title", "doctitle", "Author" },
                values.Keys.ToList());
            Assert.AreEqual("https://example.com/1.html", values["WebPage"]);
            Assert.AreEqual("04/03/2026", values["date"]);
            Assert.AreEqual(FIRSTTITLE, values["title"]);
            Assert.AreEqual(COVERTITLE, values["doctitle"]);
            Assert.AreEqual("Ada", values["author"]);
        }

        /// <summary>
        /// The titles that could not be read are left out, so the text model keeps their names
        /// </summary>
        [TestMethod]
        public void CalculateKnownValues_UnknownTitles_LeavesThemOut()
        {
            // Arrange
            var options = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Page</p>"));

            // Act
            var values = PageVariables.CalculateKnownValues(options, null, null, _now, CultureInfo.InvariantCulture);

            // Assert
            Assert.IsFalse(values.ContainsKey("title"));
            Assert.IsFalse(values.ContainsKey("doctitle"));
            Assert.AreEqual(string.Empty, values["webpage"]);
        }

        /// <summary>
        /// A table of contents has no origin: its page is empty, its title is the title of the table of contents
        /// </summary>
        [TestMethod]
        public void CalculateKnownValues_TableOfContents_HasEmptyWebPage()
        {
            // Arrange
            var options = PdfObjectOptions.TableOfContents();

            // Act
            var values = PageVariables.CalculateKnownValues(options, "Contents", FIRSTTITLE, _now, CultureInfo.InvariantCulture);

            // Assert
            Assert.AreEqual(string.Empty, values["webpage"]);
            Assert.AreEqual("Contents", values["title"]);
        }

        /// <summary>
        /// Every page has the values known before the printing of its object, so the text model is measured with the printed
        /// texts
        /// </summary>
        [TestMethod]
        public void Calculate_KnownValues_AreValuesOfEveryPage()
        {
            // Arrange
            var objects = CreateObjects();
            objects[1].Options.Replacements["Author"] = "Ada";

            // Act
            var values = Calculate(objects, 0);

            // Assert
            for (var objectIndex = 0; objectIndex < objects.Length; objectIndex++)
            {
                var known = PageVariables.CalculateKnownValues(objects[objectIndex].Options, objects[objectIndex].Title, COVERTITLE, _now,
                    CultureInfo.InvariantCulture);

                foreach (var pageValues in values[objectIndex])
                {
                    foreach (var value in known)
                    {
                        Assert.AreEqual(value.Value, pageValues[value.Key], value.Key);
                    }
                }
            }
        }

        #endregion

        #region Support

        /// <summary>
        /// Creates the objects of a document with a cover of one page and two pages of three and two pages
        /// </summary>
        /// <returns>Numbered objects: cover, first page, second page</returns>
        private static NumberedObject[] CreateObjects()
            => new[]
            {
                CreateObject(PdfObjectOptions.Cover(HtmlSource.FromHtml("<p>Cover</p>")), 1, COVERTITLE),
                CreateObject(PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com/1.html")), 3, FIRSTTITLE),
                CreateObject(PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com/2.html")), 2, SECONDTITLE),
            };

        /// <summary>
        /// Creates a numbered object
        /// </summary>
        /// <param name="options">Options of the object</param>
        /// <param name="pageCount">Number of pages</param>
        /// <param name="title">Title of the object</param>
        /// <returns>Numbered object</returns>
        private static NumberedObject CreateObject(PdfObjectOptions options, int pageCount, string title)
            => new(options, pageCount, title);

        /// <summary>
        /// Calculates the values without document title, with the invariant culture
        /// </summary>
        /// <param name="objects">Numbered objects</param>
        /// <param name="pageOffset">Page offset</param>
        /// <returns>Values of each page of each object</returns>
        private static IReadOnlyList<IReadOnlyList<IReadOnlyDictionary<string, string>>> Calculate(NumberedObject[] objects, int pageOffset)
            => PageVariables.Calculate(objects, CalculateSections(objects), null, pageOffset, _now, CultureInfo.InvariantCulture);

        /// <summary>
        /// Calculates the sections of each page of the objects from their outline
        /// </summary>
        /// <param name="objects">Numbered objects</param>
        /// <returns>Sections of each page of each object</returns>
        private static IReadOnlyList<IReadOnlyList<PageSections>> CalculateSections(NumberedObject[] objects)
            => OutlineBuilder.CalculateSections(OutlineBuilder.Build(objects), objects);

        /// <summary>
        /// Gets the value of a variable on every page of the document, in order
        /// </summary>
        /// <param name="values">Values of each page of each object</param>
        /// <param name="name">Name of the variable</param>
        /// <returns>Values of the variable, one for each page</returns>
        private static List<string> GetAll(IReadOnlyList<IReadOnlyList<IReadOnlyDictionary<string, string>>> values, string name)
            => values.SelectMany(pages => pages).Select(page => page[name]).ToList();

        #endregion

        #endregion
    }
}
