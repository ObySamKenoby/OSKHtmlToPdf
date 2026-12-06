using System.Collections.Generic;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Object printed by the browser, ready for the composition: the printed PDF with its summary, the options of the object,
    /// the margins with which it was printed, its links to the objects of the document, its headings, the positions of the
    /// entries of a table of contents and the strips of its header and footer
    /// </summary>
    internal sealed class PrintedObject
    {
        #region Properties

        /// <summary>
        /// PDF printed by the browser for the object
        /// </summary>
        public byte[]                                   Pdf            { get; }
        /// <summary>
        /// Number of pages, title and positions of the markers, read from <see cref="Pdf"/>
        /// </summary>
        public PrintedSummary                           Summary        { get; }
        /// <summary>
        /// Options of the object: origin, link and outline options
        /// </summary>
        public PdfObjectOptions                         Options        { get; }
        /// <summary>
        /// Margins with which the object was printed: the margins of the document, grown for its header and footer
        /// </summary>
        public Margins                                  Margins        { get; }
        /// <summary>
        /// Links of the object to the objects of the document, and destinations in the object
        /// </summary>
        public ObjectLinks                              Links          { get; }
        /// <summary>
        /// Result of the search of each destination of <see cref="ObjectLinks.Destinations"/> in the page, in the same order
        /// </summary>
        public IReadOnlyList<FragmentResolution>        Resolutions    { get; }
        /// <summary>
        /// Headings of the object for the outline, with the indexes of their markers; empty if the object is not included in
        /// the outline
        /// </summary>
        public IReadOnlyList<OutlineHeading>            Headings       { get; }
        /// <summary>
        /// Position of the entries of the outline in a printed table of contents, by identifier of the entry: the markers of
        /// the elements whose id is the <c>backLink</c> of an entry, destinations of the links back from the headings; empty
        /// for the other objects and when no heading has a link back
        /// </summary>
        public IReadOnlyDictionary<int, MarkerPosition> EntryPositions { get; set; }
        /// <summary>
        /// Strips of the header, drawn over the pages of the object; null if the object has no header
        /// </summary>
        public PrintedStrip?                            Header         { get; set; }
        /// <summary>
        /// Strips of the footer, drawn over the pages of the object; null if the object has no footer
        /// </summary>
        public PrintedStrip?                            Footer         { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a printed object without header and footer
        /// </summary>
        /// <param name="pdf">PDF printed by the browser for the object</param>
        /// <param name="summary">Summary read from the PDF (<see cref="PdfComposer.ReadPrinted"/>)</param>
        /// <param name="options">Options of the object</param>
        /// <param name="margins">Margins with which the object was printed</param>
        /// <param name="links">Links of the object to the objects of the document</param>
        /// <param name="markers">Result of the search of each destination in the object, and headings of the object</param>
        public PrintedObject(byte[] pdf, PrintedSummary summary, PdfObjectOptions options, Margins margins, ObjectLinks links,
            MarkerInsertion markers)
        {
            Pdf            = pdf;
            Summary        = summary;
            Options        = options;
            Margins        = margins;
            Links          = links;
            Resolutions    = markers.Resolutions;
            Headings       = markers.Headings;
            EntryPositions = new Dictionary<int, MarkerPosition>();
            Header         = null;
            Footer         = null;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Gets the object as seen by the numbering of the pages and by the outline
        /// </summary>
        /// <returns>Numbered object with options, number of pages, title, headings and positions of the markers</returns>
        public NumberedObject ToNumberedObject()
            => new(Options, Summary.PageCount, Summary.Title, Headings, Summary.Markers);

        #endregion
    }
}
