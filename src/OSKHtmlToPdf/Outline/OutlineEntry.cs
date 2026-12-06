using System.Collections.Generic;
using OSKHtmlToPdf.Rendering;

namespace OSKHtmlToPdf.Outline
{
    /// <summary>
    /// Entry of the outline tree built by <see cref="OutlineBuilder"/>: the entry of a printed object (first level, not a
    /// bookmark) or a heading, with its position in the printed object and its identifier
    /// </summary>
    /// <remarks>
    /// The page numbers are not part of the tree: they depend on the number of pages of the tables of contents and are
    /// calculated when the public outline is created (<see cref="OutlineBuilder.CreateOutline"/>).
    /// </remarks>
    internal sealed class OutlineEntry
    {
        #region Properties

        /// <summary>
        /// Identifier of the entry in the outline, from 0 in depth-first order: the number of its <c>link</c> and
        /// <c>backLink</c> in the XML (<see cref="OutlineXml"/>)
        /// </summary>
        public int                Id          { get; }
        /// <summary>
        /// Title of the entry: title of the object for the entry of an object, text of the heading otherwise
        /// </summary>
        public string             Title       { get; }
        /// <summary>
        /// Index of the printed object of the entry, in the order of the document
        /// </summary>
        public int                ObjectIndex { get; }
        /// <summary>
        /// Position of the marker of the heading in the PDF of the object; null for an entry at the start of the object
        /// </summary>
        public MarkerPosition?    Marker      { get; }
        /// <summary>
        /// Index of the page of the entry in the PDF of the object, from 0: the page of the marker, or the first page
        /// </summary>
        public int                PageIndex   => Marker?.PageIndex ?? 0;
        /// <summary>
        /// Entries nested in this one, in the order of the document
        /// </summary>
        public List<OutlineEntry> Children    { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates an entry without children
        /// </summary>
        /// <param name="id">Identifier of the entry in the outline</param>
        /// <param name="title">Title of the entry</param>
        /// <param name="objectIndex">Index of the printed object of the entry</param>
        /// <param name="marker">Position of the marker of the heading; null for an entry at the start of the object</param>
        public OutlineEntry(int id, string title, int objectIndex, MarkerPosition? marker)
        {
            Id          = id;
            Title       = title;
            ObjectIndex = objectIndex;
            Marker      = marker;
            Children    = new List<OutlineEntry>();
        }

        #endregion
    }
}
