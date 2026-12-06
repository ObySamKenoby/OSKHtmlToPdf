using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;

namespace OSKHtmlToPdf.Tests.Outline
{
    /// <summary>
    /// Tests on the outline tree: stack of the levels, discarded headings, covers and excluded objects, identifiers, page
    /// numbers, bookmarks up to a depth and section variables
    /// </summary>
    [TestClass]
    public class OutlineBuilderTests
    {
        #region Constants

        /// <summary>
        /// Ordinate of the top of the first marker of an object, in points
        /// </summary>
        private const double PAGETOP = 800;

        /// <summary>
        /// Height of a marker and distance between the markers of an object, in points
        /// </summary>
        private const double LINEHEIGHT = 20;

        /// <summary>
        /// Abscissas of the left and right edges of the markers, in points
        /// </summary>
        private const double LEFT  = 72;
        private const double RIGHT = 73;

        /// <summary>
        /// Title of the entry of a table of contents, a heading without marker
        /// </summary>
        private const string CONTENTSTITLE = "Contents";

        #endregion

        #region Methods

        #region Stack of the levels

        /// <summary>
        /// A heading of a lower level than the previous one is nested under it, also when it skips levels
        /// </summary>
        [TestMethod]
        public void Build_H1ThenH3_NestsH3UnderH1()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (1, "A", 0), (3, "B", 0)) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Page[A[B]]", Describe(result));
        }

        /// <summary>
        /// A heading of a higher level than the first one of the object is not nested under it: both are on the first level
        /// </summary>
        [TestMethod]
        public void Build_H3ThenH1_PutsBothOnFirstLevel()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (3, "A", 0), (1, "B", 0)) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Page[A,B]", Describe(result));
        }

        /// <summary>
        /// Headings of increasing levels that skip levels are nested one under the other: the depth follows the nesting
        /// </summary>
        [TestMethod]
        public void Build_H1H3H5_NestsEachUnderPrevious()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (1, "A", 0), (3, "B", 0), (5, "C", 0)) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Page[A[B[C]]]", Describe(result));
        }

        /// <summary>
        /// A heading of a higher level closes the nested entries of lower levels and becomes a sibling of the entry of its
        /// level
        /// </summary>
        [TestMethod]
        public void Build_ReturnToHigherLevel_ClosesNestedEntries()
        {
            // Arrange
            var objects = new[]
            {
                CreatePage(1, "Page", (1, "A", 0), (2, "B", 0), (3, "C", 0), (2, "D", 0), (1, "E", 0), (2, "F", 0)),
            };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Page[A[B[C],D],E[F]]", Describe(result));
        }

        /// <summary>
        /// A heading of a level between two open entries closes only the deeper one
        /// </summary>
        [TestMethod]
        public void Build_IntermediateLevel_NestsUnderNearestLowerLevel()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (2, "A", 0), (4, "B", 0), (3, "C", 0), (1, "D", 0), (3, "E", 0)) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Page[A[B,C],D[E]]", Describe(result));
        }

        /// <summary>
        /// The headings without text are discarded and do not change the stack: the next heading is nested as if they did not
        /// exist
        /// </summary>
        [TestMethod]
        public void Build_HeadingsWithoutText_AreDiscardedWithoutChangingStack()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (1, "A", 0), (2, "", 0), (2, " ", 0), (3, "B", 0), (1, "", 0), (2, "C", 0)) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Page[A[B,C]]", Describe(result));
        }

        /// <summary>
        /// The headings whose marker has no annotation (hidden headings) are discarded and do not change the stack
        /// </summary>
        [TestMethod]
        public void Build_HiddenHeading_IsDiscardedWithoutChangingStack()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (1, "A", 0), (2, "Hidden", null), (3, "B", 0)) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Page[A[B]]", Describe(result));
        }

        /// <summary>
        /// The stack is reset for each object: the trees do not continue from an object to the next one
        /// </summary>
        [TestMethod]
        public void Build_TwoObjects_ResetsStackForEachObject()
        {
            // Arrange
            var objects = new[]
            {
                CreatePage(1, "One", (1, "A", 0), (2, "B", 0)),
                CreatePage(1, "Two", (3, "C", 0)),
            };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("One[A[B]]|Two[C]", Describe(result));
        }

        #endregion

        #region Objects

        /// <summary>
        /// Covers and objects excluded from the outline have their entry, with the title of the object, but no headings
        /// </summary>
        [TestMethod]
        public void Build_CoverAndExcludedObject_HaveEntryWithoutHeadings()
        {
            // Arrange
            var excluded = PdfObjectOptions.Page(HtmlSource.FromHtml("<h1>A</h1>"));
            excluded.IncludeInOutline = false;
            var objects  = new[]
            {
                CreateObject(PdfObjectOptions.Cover(HtmlSource.FromHtml("<h1>A</h1>")), 1, "Cover", (1, "A", 0)),
                CreateObject(excluded, 1, "Excluded", (1, "B", 0)),
                CreatePage(1, "Page", (1, "C", 0)),
            };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Cover|Excluded|Page[C]", Describe(result));
        }

        /// <summary>
        /// A cover remains without headings also when it is explicitly included in the outline
        /// </summary>
        [TestMethod]
        public void Build_CoverIncludedInOutline_HasNoHeadings()
        {
            // Arrange
            var cover = PdfObjectOptions.Cover(HtmlSource.FromHtml("<h1>A</h1>"));
            cover.IncludeInOutline = true;
            var objects = new[] { CreateObject(cover, 1, "Cover", (1, "A", 0)) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Cover", Describe(result));
        }

        /// <summary>
        /// The entry of an object is at the start of the object, with its title (empty if the page has none)
        /// </summary>
        [TestMethod]
        public void Build_ObjectEntry_IsAtStartOfObjectWithItsTitle()
        {
            // Arrange
            var objects = new[] { CreatePage(2, "Page", (1, "A", 1)), CreatePage(1, string.Empty) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Page", result[0].Title);
            Assert.AreEqual(string.Empty, result[1].Title);
            Assert.AreEqual(1, result[1].ObjectIndex);
            Assert.IsNull(result[1].Marker);
            Assert.AreEqual(0, result[1].PageIndex);
        }

        /// <summary>
        /// A heading has the object, the page and the position of its marker
        /// </summary>
        [TestMethod]
        public void Build_Heading_HasPositionOfItsMarker()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "First"), CreatePage(3, "Second", (1, "A", 0), (2, "B", 2)) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            var heading = result[1].Children[0].Children[0];
            Assert.AreEqual("B", heading.Title);
            Assert.AreEqual(1, heading.ObjectIndex);
            Assert.AreEqual(2, heading.PageIndex);
            Assert.AreSame(objects[1].Markers[1], heading.Marker);
        }

        /// <summary>
        /// A heading without marker, such as the entry of a table of contents, is kept at the start of the object
        /// </summary>
        [TestMethod]
        public void Build_HeadingWithoutMarker_IsAtStartOfObject()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page"), CreateTableOfContents(2) };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            Assert.AreEqual("Page|" + CONTENTSTITLE + "[" + CONTENTSTITLE + "]", Describe(result));
            Assert.IsNull(result[1].Children[0].Marker);
            Assert.AreEqual(0, result[1].Children[0].PageIndex);
        }

        /// <summary>
        /// The table of contents excluded from the outline has no entry under its own entry
        /// </summary>
        [TestMethod]
        public void Build_TableOfContentsExcluded_HasNoHeading()
        {
            // Arrange
            var contents = CreateTableOfContents(1);
            contents.Options.IncludeInOutline = false;

            // Act
            var result = OutlineBuilder.Build(new[] { contents });

            // Assert
            Assert.AreEqual(CONTENTSTITLE, Describe(result));
        }

        /// <summary>
        /// The only heading of a table of contents is its title, of the first level and without marker, so its entry is at the
        /// start of the table of contents
        /// </summary>
        [TestMethod]
        public void GetTableOfContentsHeadings_Included_ReturnsTitleWithoutMarker()
        {
            // Arrange
            var options = PdfObjectOptions.TableOfContents();

            // Act
            var result = OutlineBuilder.GetTableOfContentsHeadings(options, CONTENTSTITLE);

            // Assert
            var heading = result.Single();
            Assert.AreEqual(1, heading.Level);
            Assert.AreEqual(CONTENTSTITLE, heading.Text);
            Assert.IsNull(heading.MarkerIndex);
        }

        /// <summary>
        /// A table of contents excluded from the outline has no heading
        /// </summary>
        [TestMethod]
        public void GetTableOfContentsHeadings_Excluded_ReturnsNoHeading()
        {
            // Arrange
            var options = PdfObjectOptions.TableOfContents();
            options.IncludeInOutline = false;

            // Act
            var result = OutlineBuilder.GetTableOfContentsHeadings(options, CONTENTSTITLE);

            // Assert
            Assert.IsEmpty(result);
        }

        /// <summary>
        /// The identifiers are assigned in depth-first order over the whole document, entries of the objects included
        /// </summary>
        [TestMethod]
        public void Build_MoreObjects_AssignsIdentifiersInDepthFirstOrder()
        {
            // Arrange
            var objects = new[]
            {
                CreateObject(PdfObjectOptions.Cover(HtmlSource.FromHtml("<p>Cover</p>")), 1, "Cover"),
                CreatePage(1, "One", (1, "A", 0), (2, "B", 0), (1, "C", 0)),
                CreatePage(1, "Two", (1, "D", 0)),
            };

            // Act
            var result = OutlineBuilder.Build(objects);

            // Assert
            var entries = Flatten(result).ToList();
            CollectionAssert.AreEqual(new[] { "Cover", "One", "A", "B", "C", "Two", "D" }, entries.Select(entry => entry.Title).ToList());
            CollectionAssert.AreEqual(Enumerable.Range(0, 7).ToList(), entries.Select(entry => entry.Id).ToList());
        }

        #endregion

        #region Links

        /// <summary>
        /// Only the pages included in the outline have links back with the option; covers and tables of contents never
        /// </summary>
        /// <param name="kind">Kind of the object</param>
        /// <param name="includeInOutline">Inclusion in the outline</param>
        /// <param name="backLinks">Option of the links back</param>
        /// <param name="expected">Result expected</param>
        [TestMethod]
        [DataRow(PdfObjectKind.Page, true, true, true)]
        [DataRow(PdfObjectKind.Page, true, false, false)]
        [DataRow(PdfObjectKind.Page, false, true, false)]
        [DataRow(PdfObjectKind.Cover, true, true, false)]
        [DataRow(PdfObjectKind.TableOfContents, true, true, false)]
        public void HasBackLinks_Options_OnlyPagesIncludedWithOption(PdfObjectKind kind, bool includeInOutline, bool backLinks,
            bool expected)
        {
            // Arrange
            var source  = HtmlSource.FromHtml("<p>Page</p>");
            var options = kind switch
            {
                PdfObjectKind.Cover           => PdfObjectOptions.Cover(source),
                PdfObjectKind.TableOfContents => PdfObjectOptions.TableOfContents(),
                _                             => PdfObjectOptions.Page(source),
            };
            options.IncludeInOutline         = includeInOutline;
            options.TableOfContentsBackLinks = backLinks;

            // Act
            var result = OutlineBuilder.HasBackLinks(options);

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The entries with links back are all the headings of the objects with the option, in depth-first order; the entries
        /// of the objects and the headings of the other objects are left out
        /// </summary>
        [TestMethod]
        public void GetBackLinkEntries_ObjectsWithAndWithoutOption_ReturnsHeadingsOfObjectsWithOption()
        {
            // Arrange
            var objects = new[]
            {
                CreatePage(1, "One", (1, "A", 0), (2, "B", 0)),
                CreateTableOfContents(1),
                CreatePage(1, "Two", (1, "C", 0), (2, "D", 0), (3, "E", 0), (1, "F", 0)),
            };
            objects[0].Options.TableOfContentsBackLinks = false;
            objects[2].Options.TableOfContentsBackLinks = true;
            var entries = OutlineBuilder.Build(objects);

            // Act
            var result = OutlineBuilder.GetBackLinkEntries(entries, objects);

            // Assert
            CollectionAssert.AreEqual(new[] { "C", "D", "E", "F" }, result.Select(entry => entry.Title).ToList());
        }

        /// <summary>
        /// The headings of an object are all the entries under its entry, in depth-first order
        /// </summary>
        [TestMethod]
        public void GetHeadingEntries_NestedHeadings_ReturnsAllLevelsInOrder()
        {
            // Arrange
            var entries = OutlineBuilder.Build(new[] { CreatePage(1, "One", (1, "A", 0), (2, "B", 0), (3, "C", 0), (1, "D", 0)) });

            // Act
            var result = OutlineBuilder.GetHeadingEntries(entries[0]);

            // Assert
            CollectionAssert.AreEqual(new[] { "A", "B", "C", "D" }, result.Select(entry => entry.Title).ToList());
        }

        /// <summary>
        /// All the entries, those of the objects included, are indexed by identifier
        /// </summary>
        [TestMethod]
        public void IndexEntries_MoreObjects_IndexesAllEntriesByIdentifier()
        {
            // Arrange
            var entries = OutlineBuilder.Build(new[]
            {
                CreatePage(1, "One", (1, "A", 0), (2, "B", 0)), CreateTableOfContents(1), CreatePage(1, "Two", (1, "C", 0)),
            });

            // Act
            var result = OutlineBuilder.IndexEntries(entries);

            // Assert
            CollectionAssert.AreEqual(Enumerable.Range(0, 7).ToList(), result.Keys.OrderBy(id => id).ToList());
            CollectionAssert.AreEqual(Flatten(entries).Select(entry => entry.Title).ToList(),
                result.OrderBy(pair => pair.Key).Select(pair => pair.Value.Title).ToList());
            Assert.AreSame(entries[2], result[5]);
        }

        #endregion

        #region Page numbers

        /// <summary>
        /// The page numbers of the public outline are the numbers of the variable [page]: the pages of the covers and of the
        /// excluded objects count, and the entry of an object is on its first page
        /// </summary>
        [TestMethod]
        [DataRow(0)]
        [DataRow(3)]
        [DataRow(-1)]
        public void CreateOutline_PageOffset_UsesNumberingOfPageVariable(int pageOffset)
        {
            // Arrange
            var excluded = PdfObjectOptions.Page(HtmlSource.FromHtml("<h1>X</h1>"));
            excluded.IncludeInOutline = false;
            var objects  = new[]
            {
                CreateObject(PdfObjectOptions.Cover(HtmlSource.FromHtml("<p>Cover</p>")), 2, "Cover"),
                CreatePage(3, "Book", (1, "A", 0), (2, "B", 2)),
                CreateObject(excluded, 2, "Excluded", (1, "X", 0)),
                CreatePage(1, "Last", (1, "C", 0)),
            };
            var entries  = OutlineBuilder.Build(objects);

            // Act
            var result = OutlineBuilder.CreateOutline(entries, objects, pageOffset);

            // Assert
            var expected = string.Format(CultureInfo.InvariantCulture,
                "Cover:{0}|Book:{1}[A:{1}[B:{2}]]|Excluded:{3}|Last:{4}[C:{4}]",
                1 + pageOffset, 3 + pageOffset, 5 + pageOffset, 6 + pageOffset, 8 + pageOffset);
            Assert.AreEqual(expected, Describe(result.Items));
        }

        /// <summary>
        /// The public outline keeps all the levels and the identifiers of the entries
        /// </summary>
        [TestMethod]
        public void CreateOutline_DeepTree_KeepsAllLevelsAndIdentifiers()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (1, "A", 0), (2, "B", 0), (3, "C", 0), (4, "D", 0), (5, "E", 0), (6, "F", 0)) };
            var entries = OutlineBuilder.Build(objects);

            // Act
            var result = OutlineBuilder.CreateOutline(entries, objects, 0);

            // Assert
            Assert.AreEqual("Page:1[A:1[B:1[C:1[D:1[E:1[F:1]]]]]]", Describe(result.Items));
            CollectionAssert.AreEqual(Enumerable.Range(0, 7).ToList(), FlattenItems(result.Items).Select(item => item.Id).ToList());
        }

        /// <summary>
        /// The page numbers follow the current number of pages of the objects, e.g. of a table of contents printed again
        /// </summary>
        [TestMethod]
        public void CreateOutline_ChangedPageCount_UpdatesFollowingNumbers()
        {
            // Arrange
            var objects = new[] { CreateTableOfContents(1), CreatePage(2, "Page", (1, "A", 1)) };
            var entries = OutlineBuilder.Build(objects);
            var grown   = new[] { CreateTableOfContents(3), objects[1] };

            // Act
            var first  = OutlineBuilder.CreateOutline(entries, objects, 0);
            var second = OutlineBuilder.CreateOutline(entries, grown, 0);

            // Assert
            Assert.AreEqual("Contents:1[Contents:1]|Page:2[A:3]", Describe(first.Items));
            Assert.AreEqual("Contents:1[Contents:1]|Page:4[A:5]", Describe(second.Items));
        }

        #endregion

        #region Bookmarks

        /// <summary>
        /// The bookmarks are the entries under the entries of the objects, in depth-first order, up to the depth
        /// </summary>
        [TestMethod]
        [DataRow(4, "A1,B2,C3,D4,F1,G2")]
        [DataRow(2, "A1,B2,F1,G2")]
        [DataRow(1, "A1,F1")]
        [DataRow(6, "A1,B2,C3,D4,E5,F1,G2")]
        public void GetBookmarks_Depth_ReturnsEntriesUpToDepth(int depth, string expected)
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (1, "A", 0), (2, "B", 0), (4, "C", 0), (5, "D", 0), (6, "E", 0), (1, "F", 0), (3, "G", 0)) };
            var entries = OutlineBuilder.Build(objects);

            // Act
            var result = OutlineBuilder.GetBookmarks(entries, depth);

            // Assert
            Assert.AreEqual(expected, string.Join(",", result.Select(bookmark => bookmark.Entry.Title + bookmark.Level)));
        }

        /// <summary>
        /// With depth 0 there are no bookmarks
        /// </summary>
        [TestMethod]
        public void GetBookmarks_DepthZero_ReturnsNoBookmarks()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (1, "A", 0)) };
            var entries = OutlineBuilder.Build(objects);

            // Act
            var result = OutlineBuilder.GetBookmarks(entries, 0);

            // Assert
            Assert.IsEmpty(result);
        }

        /// <summary>
        /// The first levels of all the objects follow one another; the entries of the objects are not bookmarks
        /// </summary>
        [TestMethod]
        public void GetBookmarks_MoreObjects_ConcatenatesFirstLevels()
        {
            // Arrange
            var objects = new[]
            {
                CreateObject(PdfObjectOptions.Cover(HtmlSource.FromHtml("<p>Cover</p>")), 1, "Cover"),
                CreateTableOfContents(1),
                CreatePage(1, "One", (1, "A", 0)),
                CreatePage(1, "Two", (2, "B", 0), (3, "C", 0)),
            };
            var entries = OutlineBuilder.Build(objects);

            // Act
            var result = OutlineBuilder.GetBookmarks(entries, 4);

            // Assert
            Assert.AreEqual(CONTENTSTITLE + "1,A1,B1,C2", string.Join(",", result.Select(bookmark => bookmark.Entry.Title + bookmark.Level)));
        }

        #endregion

        #region Sections

        /// <summary>
        /// The section of a page is the first entry of the first level that starts on the page, otherwise the last one started
        /// on the previous pages; the pages before the first heading have no section
        /// </summary>
        [TestMethod]
        public void CalculateSections_FirstLevel_FirstOfPageOrLastBefore()
        {
            // Arrange
            var objects = new[] { CreatePage(5, "Page", (1, "A", 1), (1, "B", 1), (1, "C", 3)) };

            // Act
            var result = CalculateSections(objects);

            // Assert
            CollectionAssert.AreEqual(new[] { "", "A", "B", "C", "C" }, result[0].Select(page => page.Section).ToList());
        }

        /// <summary>
        /// The subsection is chosen only among the children of the section shown: a subsection of a previous section is not
        /// shown with the following one
        /// </summary>
        [TestMethod]
        public void CalculateSections_Subsection_ChosenAmongChildrenOfShownSection()
        {
            // Arrange
            var objects = new[] { CreatePage(5, "Page", (1, "A", 0), (2, "A1", 0), (2, "A2", 1), (1, "B", 2), (2, "B1", 3)) };

            // Act
            var result = CalculateSections(objects);

            // Assert
            CollectionAssert.AreEqual(new[] { "A", "A", "B", "B", "B" }, result[0].Select(page => page.Section).ToList());
            CollectionAssert.AreEqual(new[] { "A1", "A2", "", "B1", "B1" }, result[0].Select(page => page.Subsection).ToList());
        }

        /// <summary>
        /// The subsubsection is chosen among the children of the subsection shown
        /// </summary>
        [TestMethod]
        public void CalculateSections_Subsubsection_ChosenAmongChildrenOfShownSubsection()
        {
            // Arrange
            var objects = new[] { CreatePage(3, "Page", (1, "A", 0), (2, "A1", 0), (3, "A1a", 1), (2, "A2", 2), (4, "Deep", 2)) };

            // Act
            var result = CalculateSections(objects);

            // Assert
            CollectionAssert.AreEqual(new[] { "A1", "A1", "A2" }, result[0].Select(page => page.Subsection).ToList());
            CollectionAssert.AreEqual(new[] { "", "A1a", "Deep" }, result[0].Select(page => page.Subsubsection).ToList());
        }

        /// <summary>
        /// The sections are the levels of the tree, not the tags: an object that starts with h2 and h4 has them as section
        /// and subsection
        /// </summary>
        [TestMethod]
        public void CalculateSections_SkippedLevels_UsesLevelsOfTree()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page", (2, "X", 0), (4, "Y", 0)) };

            // Act
            var result = CalculateSections(objects);

            // Assert
            Assert.AreEqual("X", result[0][0].Section);
            Assert.AreEqual("Y", result[0][0].Subsection);
            Assert.AreEqual("", result[0][0].Subsubsection);
        }

        /// <summary>
        /// The sections are reset for each object: covers, excluded objects and objects without headings have empty sections
        /// </summary>
        [TestMethod]
        public void CalculateSections_MoreObjects_ResetsForEachObject()
        {
            // Arrange
            var excluded = PdfObjectOptions.Page(HtmlSource.FromHtml("<h1>X</h1>"));
            excluded.IncludeInOutline = false;
            var objects  = new[]
            {
                CreateObject(PdfObjectOptions.Cover(HtmlSource.FromHtml("<h1>X</h1>")), 1, "Cover", (1, "X", 0)),
                CreatePage(2, "One", (1, "A", 0), (2, "A1", 0)),
                CreatePage(2, "Two"),
                CreateObject(excluded, 1, "Excluded", (1, "X", 0)),
            };

            // Act
            var result = CalculateSections(objects);

            // Assert
            CollectionAssert.AreEqual(new[] { 1, 2, 2, 1 }, result.Select(pages => pages.Count).ToList());
            CollectionAssert.AreEqual(new[] { "", "A", "A", "", "", "" }, result.SelectMany(pages => pages).Select(page => page.Section).ToList());
            CollectionAssert.AreEqual(new[] { "", "A1", "A1", "", "", "" }, result.SelectMany(pages => pages).Select(page => page.Subsection).ToList());
        }

        /// <summary>
        /// On the pages of a table of contents the section is its title
        /// </summary>
        [TestMethod]
        public void CalculateSections_TableOfContents_SectionIsItsTitle()
        {
            // Arrange
            var objects = new[] { CreateTableOfContents(3) };

            // Act
            var result = CalculateSections(objects);

            // Assert
            CollectionAssert.AreEqual(Enumerable.Repeat(CONTENTSTITLE, 3).ToList(), result[0].Select(page => page.Section).ToList());
        }

        /// <summary>
        /// The longest title of each level of the sections measures the section variables; deeper levels are ignored
        /// </summary>
        [TestMethod]
        public void GetLongestTitles_Headings_ReturnsLongestOfEachLevel()
        {
            // Arrange
            var objects = new[]
            {
                CreatePage(2, "A page title longer than all", (1, "Short", 0), (2, "Medium one", 0), (1, "The longest section", 1),
                    (2, "x", 1), (3, "Deep", 1), (4, "Deeper and longer", 1)),
            };
            var entries = OutlineBuilder.Build(objects);

            // Act
            var result = OutlineBuilder.GetLongestTitles(entries[0]);

            // Assert
            Assert.AreEqual("The longest section", result.Section);
            Assert.AreEqual("Medium one", result.Subsection);
            Assert.AreEqual("Deep", result.Subsubsection);
        }

        /// <summary>
        /// An object without headings has empty longest titles; a table of contents has its title as section
        /// </summary>
        [TestMethod]
        public void GetLongestTitles_NoHeadings_ReturnsEmptyTitles()
        {
            // Arrange
            var objects = new[] { CreatePage(1, "Page"), CreateTableOfContents(1) };
            var entries = OutlineBuilder.Build(objects);

            // Act
            var page     = OutlineBuilder.GetLongestTitles(entries[0]);
            var contents = OutlineBuilder.GetLongestTitles(entries[1]);

            // Assert
            Assert.AreEqual("||", page.Section + "|" + page.Subsection + "|" + page.Subsubsection);
            Assert.AreEqual(CONTENTSTITLE + "||", contents.Section + "|" + contents.Subsection + "|" + contents.Subsubsection);
        }

        /// <summary>
        /// The headings read without markers are nested with the stack of the levels: the levels of the sections follow the
        /// tree, not the tags, and the headings with empty text (hidden) do not change the stack
        /// </summary>
        [TestMethod]
        public void GetLongestTitles_HeadingsWithoutMarkers_UsesLevelsOfTree()
        {
            // Arrange
            var options  = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Page</p>"));
            var headings = new[]
            {
                new OutlineHeading(3, "Nested under nothing", null), new OutlineHeading(2, string.Empty, null),
                new OutlineHeading(4, "Child of the h3", null), new OutlineHeading(1, "Short", null),
                new OutlineHeading(5, "Second level under h1", null),
            };

            // Act
            var result = OutlineBuilder.GetLongestTitles(options, headings);

            // Assert
            Assert.AreEqual("Nested under nothing", result.Section);
            Assert.AreEqual("Second level under h1", result.Subsection);
            Assert.AreEqual(string.Empty, result.Subsubsection);
        }

        /// <summary>
        /// The headings of a cover and of an object excluded from the outline give no sections
        /// </summary>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void GetLongestTitles_CoverOrExcludedObject_ReturnsEmptyTitles(bool cover)
        {
            // Arrange
            var source   = HtmlSource.FromHtml("<p>Page</p>");
            var options  = cover ? PdfObjectOptions.Cover(source) : PdfObjectOptions.Page(source);
            var headings = new[] { new OutlineHeading(1, "Heading", null) };
            options.IncludeInOutline = cover;

            // Act
            var result = OutlineBuilder.GetLongestTitles(options, headings);

            // Assert
            Assert.AreEqual("||", result.Section + "|" + result.Subsection + "|" + result.Subsubsection);
        }

        #endregion

        #region Support

        /// <summary>
        /// Creates a page with headings
        /// </summary>
        /// <param name="pageCount">Number of pages</param>
        /// <param name="title">Title of the page</param>
        /// <param name="headings">Level, text and index of the page of the marker of each heading; null for a heading
        /// without annotation (hidden)</param>
        /// <returns>Numbered object</returns>
        private static NumberedObject CreatePage(int pageCount, string title, params (int Level, string Text, int? PageIndex)[] headings)
            => CreateObject(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Page</p>")), pageCount, title, headings);

        /// <summary>
        /// Creates an object with headings: the marker of each heading has the index of the heading, and the markers follow
        /// one another from the top of the page
        /// </summary>
        /// <param name="options">Options of the object</param>
        /// <param name="pageCount">Number of pages</param>
        /// <param name="title">Title of the object</param>
        /// <param name="headings">Level, text and index of the page of the marker of each heading; null for a heading
        /// without annotation (hidden)</param>
        /// <returns>Numbered object</returns>
        private static NumberedObject CreateObject(PdfObjectOptions options, int pageCount, string title,
            params (int Level, string Text, int? PageIndex)[] headings)
        {
            var outlineHeadings = new List<OutlineHeading>();
            var markers         = new Dictionary<int, MarkerPosition>();

            for (var index = 0; index < headings.Length; index++)
            {
                outlineHeadings.Add(new OutlineHeading(headings[index].Level, headings[index].Text, index));

                if (headings[index].PageIndex is int pageIndex)
                {
                    var top = PAGETOP - (index * LINEHEIGHT);

                    markers[index] = new MarkerPosition(pageIndex, LEFT, top - LINEHEIGHT, RIGHT, top);
                }
            }

            return new NumberedObject(options, pageCount, title, outlineHeadings, markers);
        }

        /// <summary>
        /// Creates a table of contents as the conversion describes it: its title as title of the object and a heading of the
        /// first level without marker
        /// </summary>
        /// <param name="pageCount">Number of pages</param>
        /// <returns>Numbered object</returns>
        private static NumberedObject CreateTableOfContents(int pageCount)
            => new(PdfObjectOptions.TableOfContents(), pageCount, CONTENTSTITLE,
                new[] { new OutlineHeading(1, CONTENTSTITLE, null) }, new Dictionary<int, MarkerPosition>());

        /// <summary>
        /// Builds the outline and calculates the sections of each page
        /// </summary>
        /// <param name="objects">Numbered objects</param>
        /// <returns>Sections of each page of each object</returns>
        private static IReadOnlyList<IReadOnlyList<PageSections>> CalculateSections(NumberedObject[] objects)
            => OutlineBuilder.CalculateSections(OutlineBuilder.Build(objects), objects);

        /// <summary>
        /// Describes the tree of the entries of the objects in a compact form: the objects separated by "|", the children of an
        /// entry in square brackets separated by commas, e.g. <c>Page[A[B],C]|Other</c>
        /// </summary>
        /// <param name="entries">Entries of the objects</param>
        /// <returns>Description of the tree</returns>
        private static string Describe(IReadOnlyList<OutlineEntry> entries)
            => string.Join("|", entries.Select(DescribeEntry));

        /// <summary>
        /// Describes an entry and its children
        /// </summary>
        /// <param name="entry">Entry of the outline</param>
        /// <returns>Title, followed by the children in square brackets if there are any</returns>
        private static string DescribeEntry(OutlineEntry entry)
            => entry.Title + (entry.Children.Count > 0 ? "[" + string.Join(",", entry.Children.Select(DescribeEntry)) + "]" : string.Empty);

        /// <summary>
        /// Describes the items of a public outline in a compact form, with the page numbers, e.g. <c>Page:1[A:1]</c>
        /// </summary>
        /// <param name="items">Items of the objects</param>
        /// <returns>Description of the outline</returns>
        private static string Describe(IReadOnlyList<OutlineItem> items)
            => string.Join("|", items.Select(DescribeItem));

        /// <summary>
        /// Describes an item and its children
        /// </summary>
        /// <param name="item">Item of the outline</param>
        /// <returns>Title and page number, followed by the children in square brackets if there are any</returns>
        private static string DescribeItem(OutlineItem item)
            => item.Title + ":" + item.PageNumber.ToString(CultureInfo.InvariantCulture)
                + (item.Children.Count > 0 ? "[" + string.Join(",", item.Children.Select(DescribeItem)) + "]" : string.Empty);

        /// <summary>
        /// Lists the entries in depth-first order
        /// </summary>
        /// <param name="entries">Entries of a level</param>
        /// <returns>Entries and their descendants</returns>
        private static IEnumerable<OutlineEntry> Flatten(IEnumerable<OutlineEntry> entries)
            => entries.SelectMany(entry => new[] { entry }.Concat(Flatten(entry.Children)));

        /// <summary>
        /// Lists the items in depth-first order
        /// </summary>
        /// <param name="items">Items of a level</param>
        /// <returns>Items and their descendants</returns>
        private static IEnumerable<OutlineItem> FlattenItems(IEnumerable<OutlineItem> items)
            => items.SelectMany(item => new[] { item }.Concat(FlattenItems(item.Children)));

        #endregion

        #endregion
    }
}
