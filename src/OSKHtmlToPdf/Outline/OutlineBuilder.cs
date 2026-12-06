using System;
using System.Collections.Generic;
using System.Linq;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Rendering;

namespace OSKHtmlToPdf.Outline
{
    /// <summary>
    /// Builds the outline of a document from the headings of its printed objects and from the positions of their markers, and
    /// derives from it the public outline with the page numbers, the bookmarks up to a depth and the values of the section
    /// variables of each page
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each printed object has an entry of the first level, covers and objects excluded from the outline included, with the
    /// title of the object and the position at its start. The headings of an object included in the outline and not a cover
    /// are nested under its entry with a stack of levels, reset for each object: for a heading of level L the stack is
    /// unwound while its top has a level greater than or equal to L, then the heading becomes the last child of the top. So
    /// <c>h1</c> followed by <c>h3</c> nests the <c>h3</c> under the <c>h1</c>, and <c>h3</c> followed by <c>h1</c> puts both
    /// on the first level of the object. The headings without text, or whose marker has no annotation in the printed PDF
    /// (hidden headings), are discarded and do not change the stack.
    /// </para>
    /// <para>
    /// The identifiers of the entries are assigned in depth-first order over the whole document, from 0: the order of the
    /// objects and of their headings.
    /// </para>
    /// </remarks>
    internal static class OutlineBuilder
    {
        #region Constants

        /// <summary>
        /// Level of the entry of an object in the stack of the levels: lower than every heading
        /// </summary>
        private const int OBJECTLEVEL = 0;

        /// <summary>
        /// Number of levels of the section variables: section, subsection and subsubsection
        /// </summary>
        private const int SECTIONLEVELS = 3;

        /// <summary>
        /// Level of the heading of the title of a table of contents: the first level of its object
        /// </summary>
        private const int TABLEOFCONTENTSLEVEL = 1;

        #endregion

        #region Methods

        /// <summary>
        /// Builds the outline tree of a document
        /// </summary>
        /// <param name="objects">Printed objects, in the order of the document, with their headings and the positions of
        /// their markers</param>
        /// <returns>Entry of each object, in the same order, with its headings nested</returns>
        public static IReadOnlyList<OutlineEntry> Build(IReadOnlyList<NumberedObject> objects)
        {
            var result = new List<OutlineEntry>(objects.Count);
            var nextId = 0;

            for (var objectIndex = 0; objectIndex < objects.Count; objectIndex++)
            {
                var numberedObject = objects[objectIndex];
                var objectEntry    = new OutlineEntry(nextId++, numberedObject.Title, objectIndex, null);

                if (HasHeadings(numberedObject.Options))
                {
                    nextId = AddHeadings(objectEntry, numberedObject, nextId);
                }

                result.Add(objectEntry);
            }

            return result;
        }

        /// <summary>
        /// Creates the public outline, with the page numbers of the numbering of <c>[page]</c>
        /// </summary>
        /// <param name="objectEntries">Entries of the objects (<see cref="Build"/>)</param>
        /// <param name="objects">Printed objects, in the same order, with their current number of pages</param>
        /// <param name="pageOffset">Number added to the position of each page</param>
        /// <returns>Outline of the document with all the levels</returns>
        public static DocumentOutline CreateOutline(IReadOnlyList<OutlineEntry> objectEntries, IReadOnlyList<NumberedObject> objects,
            int pageOffset)
        {
            var firstPageNumbers = PageVariables.CalculateFirstPageNumbers(objects, pageOffset);

            return new DocumentOutline(objectEntries.Select(entry => CreateItem(entry, firstPageNumbers)).ToList());
        }

        /// <summary>
        /// Gets the bookmarks of the document: the entries under the entries of the objects, in depth-first order, up to a
        /// depth; the entries of the objects are not bookmarks
        /// </summary>
        /// <param name="objectEntries">Entries of the objects (<see cref="Build"/>)</param>
        /// <param name="depth">Number of levels of the bookmarks; 0 or less for none</param>
        /// <returns>Entry and level of each bookmark, from 1 for the first level, in order: a bookmark is a child of the last
        /// previous bookmark of the level above</returns>
        public static List<(OutlineEntry Entry, int Level)> GetBookmarks(IReadOnlyList<OutlineEntry> objectEntries, int depth)
        {
            var result = new List<(OutlineEntry Entry, int Level)>();

            foreach (var objectEntry in objectEntries)
            {
                AddBookmarks(result, objectEntry.Children, 1, depth);
            }

            return result;
        }

        /// <summary>
        /// Calculates the values of the section variables for each page of each object: the levels of the tree under the
        /// entry of the object, not the tags of the headings
        /// </summary>
        /// <remarks>
        /// On a page the section is the first entry of the first level of the object that starts on the page, otherwise the
        /// last one started on the previous pages of the object; the subsection is chosen in the same way among the children of
        /// the section shown, and the subsubsection among the children of the subsection shown. The values are reset for each
        /// object: the pages before the first heading, the covers and the objects excluded from the outline have empty
        /// sections.
        /// </remarks>
        /// <param name="objectEntries">Entries of the objects (<see cref="Build"/>)</param>
        /// <param name="objects">Printed objects, in the same order, with their number of pages</param>
        /// <returns>For each object, in order, the sections of each of its pages, in order</returns>
        public static IReadOnlyList<IReadOnlyList<PageSections>> CalculateSections(IReadOnlyList<OutlineEntry> objectEntries,
            IReadOnlyList<NumberedObject> objects)
        {
            var result = new List<IReadOnlyList<PageSections>>(objects.Count);

            for (var objectIndex = 0; objectIndex < objects.Count; objectIndex++)
            {
                var objectEntry = objectEntries[objectIndex];
                var pageCount   = objects[objectIndex].PageCount;
                var pages       = new List<PageSections>(pageCount);

                for (var pageIndex = 0; pageIndex < pageCount; pageIndex++)
                {
                    var section       = FindShownEntry(objectEntry.Children, pageIndex);
                    var subsection    = section != null ? FindShownEntry(section.Children, pageIndex) : null;
                    var subsubsection = subsection != null ? FindShownEntry(subsection.Children, pageIndex) : null;

                    pages.Add(new PageSections(
                        section?.Title ?? string.Empty, subsection?.Title ?? string.Empty, subsubsection?.Title ?? string.Empty));
                }

                result.Add(pages);
            }

            return result;
        }

        /// <summary>
        /// Gets the longest title of each level of the sections of an object, by number of characters: the value with which a
        /// section variable of a text header is measured before the printing, when the pages of the headings are not known yet
        /// </summary>
        /// <remarks>
        /// The longest title is the one most likely to need the most lines in a column of the text header; a value that needs
        /// more lines is clipped with the warning of the printing of the strips.
        /// </remarks>
        /// <param name="objectEntry">Entry of the object, with its headings</param>
        /// <returns>Longest title of the first, second and third level under the entry of the object; empty for a level
        /// without entries</returns>
        public static PageSections GetLongestTitles(OutlineEntry objectEntry)
        {
            var longest = Enumerable.Repeat(string.Empty, SECTIONLEVELS).ToArray();

            CollectLongestTitles(objectEntry.Children, 0, longest);

            return new PageSections(longest[0], longest[1], longest[2]);
        }

        /// <summary>
        /// Gets the longest title of each level of the sections of an object from its headings read before the printing,
        /// without markers: the tree is built with the rules of <see cref="Build"/>, without positions
        /// </summary>
        /// <param name="options">Options of the object: an object that is a cover or is excluded from the outline has no
        /// sections</param>
        /// <param name="headings">Headings of the object, in the order of the document, without markers; the hidden headings
        /// have empty text</param>
        /// <returns>Longest title of the first, second and third level of the object; empty for a level without entries</returns>
        public static PageSections GetLongestTitles(PdfObjectOptions options, IReadOnlyList<OutlineHeading> headings)
        {
            var numberedObject = new NumberedObject(options, 0, string.Empty, headings, new Dictionary<int, MarkerPosition>());

            return GetLongestTitles(Build(new[] { numberedObject })[0]);
        }

        /// <summary>
        /// Gets the headings of a table of contents: its title as a single heading of the first level, without marker, so its
        /// entry is at the start of the table of contents; the headings of its HTML are not part of the outline
        /// </summary>
        /// <param name="options">Options of the table of contents: inclusion in the outline</param>
        /// <param name="title">Title of the table of contents</param>
        /// <returns>The heading of the title; empty if the table of contents is excluded from the outline</returns>
        public static IReadOnlyList<OutlineHeading> GetTableOfContentsHeadings(PdfObjectOptions options, string title)
            => HasHeadings(options) ? new[] { new OutlineHeading(TABLEOFCONTENTSLEVEL, title, null) } : Array.Empty<OutlineHeading>();

        /// <summary>
        /// Tells whether the headings of an object are part of the outline: the conversion marks them only in these objects
        /// </summary>
        /// <param name="options">Options of the object</param>
        /// <returns>True for an object included in the outline that is not a cover</returns>
        public static bool HasHeadings(PdfObjectOptions options)
            => options.Kind != PdfObjectKind.Cover && options.IncludeInOutline;

        /// <summary>
        /// Tells whether the headings of an object have links back to the table of contents
        /// </summary>
        /// <param name="options">Options of the object</param>
        /// <returns>True for a page included in the outline with <see cref="PdfObjectOptions.TableOfContentsBackLinks"/>; the
        /// covers and the tables of contents have no headings of their own</returns>
        public static bool HasBackLinks(PdfObjectOptions options)
            => options.Kind == PdfObjectKind.Page && options.IncludeInOutline && options.TableOfContentsBackLinks;

        /// <summary>
        /// Gets the headings of an object, all the levels, in depth-first order: the entries under the entry of the object
        /// </summary>
        /// <param name="objectEntry">Entry of the object (<see cref="Build"/>)</param>
        /// <returns>Entries of the headings, in the order of the document</returns>
        public static List<OutlineEntry> GetHeadingEntries(OutlineEntry objectEntry)
        {
            var result = new List<OutlineEntry>();

            CollectEntries(result, objectEntry.Children);

            return result;
        }

        /// <summary>
        /// Gets the headings that have a link back to the table of contents: the headings of the objects with back links
        /// (<see cref="HasBackLinks"/>), all the levels, in depth-first order
        /// </summary>
        /// <param name="objectEntries">Entries of the objects (<see cref="Build"/>)</param>
        /// <param name="objects">Objects, in the same order, with their options</param>
        /// <returns>Entries of the headings, in the order of the document; empty if no object has back links</returns>
        public static List<OutlineEntry> GetBackLinkEntries(IReadOnlyList<OutlineEntry> objectEntries, IReadOnlyList<NumberedObject> objects)
        {
            var result = new List<OutlineEntry>();

            for (var objectIndex = 0; objectIndex < objectEntries.Count; objectIndex++)
            {
                if (HasBackLinks(objects[objectIndex].Options))
                {
                    result.AddRange(GetHeadingEntries(objectEntries[objectIndex]));
                }
            }

            return result;
        }

        /// <summary>
        /// Indexes all the entries of the outline, entries of the objects included, by identifier: the identifiers of the
        /// placeholder URLs of the links of the table of contents
        /// </summary>
        /// <param name="objectEntries">Entries of the objects (<see cref="Build"/>)</param>
        /// <returns>Entry of each identifier</returns>
        public static Dictionary<int, OutlineEntry> IndexEntries(IReadOnlyList<OutlineEntry> objectEntries)
        {
            var entries = new List<OutlineEntry>();

            CollectEntries(entries, objectEntries);

            return entries.ToDictionary(entry => entry.Id);
        }

        /// <summary>
        /// Nests the headings of an object under its entry with the stack of the levels
        /// </summary>
        /// <param name="objectEntry">Entry of the object, which receives the headings</param>
        /// <param name="numberedObject">Printed object, with its headings and the positions of their markers</param>
        /// <param name="firstId">Identifier of the first heading added</param>
        /// <returns>Identifier of the entry after the last heading added</returns>
        private static int AddHeadings(OutlineEntry objectEntry, NumberedObject numberedObject, int firstId)
        {
            var nextId = firstId;

            // Entries still open, with their levels: the entry of the object is always at the bottom
            var openEntries = new Stack<(int Level, OutlineEntry Entry)>();
            openEntries.Push((OBJECTLEVEL, objectEntry));

            foreach (var heading in numberedObject.Headings)
            {
                MarkerPosition? marker  = null;
                var             printed = true;

                if (heading.MarkerIndex.HasValue)
                {
                    printed = numberedObject.Markers.TryGetValue(heading.MarkerIndex.Value, out var position);
                    marker  = position;
                }

                if (printed && !string.IsNullOrWhiteSpace(heading.Text))
                {
                    while (openEntries.Count > 1 && openEntries.Peek().Level >= heading.Level)
                    {
                        openEntries.Pop();
                    }

                    var entry = new OutlineEntry(nextId++, heading.Text, objectEntry.ObjectIndex, marker);

                    openEntries.Peek().Entry.Children.Add(entry);
                    openEntries.Push((heading.Level, entry));
                }
            }

            return nextId;
        }

        /// <summary>
        /// Creates the public item of an entry and of its children
        /// </summary>
        /// <param name="entry">Entry of the outline</param>
        /// <param name="firstPageNumbers">Number of the first page of each object</param>
        /// <returns>Item with the page number</returns>
        private static OutlineItem CreateItem(OutlineEntry entry, IReadOnlyList<long> firstPageNumbers)
            => new(entry.Id, entry.Title, firstPageNumbers[entry.ObjectIndex] + entry.PageIndex,
                entry.Children.Select(child => CreateItem(child, firstPageNumbers)).ToList());

        /// <summary>
        /// Adds entries and their children to the bookmarks, up to a depth
        /// </summary>
        /// <param name="bookmarks">Bookmarks, which receive the entries</param>
        /// <param name="entries">Entries to add, in order</param>
        /// <param name="level">Level of the entries, from 1</param>
        /// <param name="depth">Number of levels of the bookmarks</param>
        private static void AddBookmarks(List<(OutlineEntry Entry, int Level)> bookmarks, IReadOnlyList<OutlineEntry> entries,
            int level, int depth)
        {
            if (level <= depth)
            {
                foreach (var entry in entries)
                {
                    bookmarks.Add((entry, level));
                    AddBookmarks(bookmarks, entry.Children, level + 1, depth);
                }
            }
        }

        /// <summary>
        /// Adds entries and all their descendants to a list, in depth-first order
        /// </summary>
        /// <param name="list">List that receives the entries</param>
        /// <param name="entries">Entries to add, in order</param>
        private static void CollectEntries(List<OutlineEntry> list, IReadOnlyList<OutlineEntry> entries)
        {
            foreach (var entry in entries)
            {
                list.Add(entry);
                CollectEntries(list, entry.Children);
            }
        }

        /// <summary>
        /// Finds the entry shown on a page among entries of the same level: the first that starts on the page, otherwise the
        /// last started on the previous pages
        /// </summary>
        /// <param name="entries">Entries of the same level, in the order of the document</param>
        /// <param name="pageIndex">Index of the page in the object</param>
        /// <returns>Entry shown; null if no entry starts on the page or before</returns>
        private static OutlineEntry? FindShownEntry(IReadOnlyList<OutlineEntry> entries, int pageIndex)
            => entries.FirstOrDefault(entry => entry.PageIndex == pageIndex)
                ?? entries.LastOrDefault(entry => entry.PageIndex < pageIndex);

        /// <summary>
        /// Collects the longest title of each level of the sections
        /// </summary>
        /// <param name="entries">Entries of a level, in order</param>
        /// <param name="levelIndex">Index of the level, from 0 for the sections</param>
        /// <param name="longest">Longest title of each level, updated</param>
        private static void CollectLongestTitles(IReadOnlyList<OutlineEntry> entries, int levelIndex, string[] longest)
        {
            if (levelIndex < longest.Length)
            {
                foreach (var entry in entries)
                {
                    if (entry.Title.Length > longest[levelIndex].Length)
                    {
                        longest[levelIndex] = entry.Title;
                    }

                    CollectLongestTitles(entry.Children, levelIndex + 1, longest);
                }
            }
        }

        #endregion
    }
}
