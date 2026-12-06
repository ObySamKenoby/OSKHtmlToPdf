using System.Collections.Generic;
using OSKHtmlToPdf.Outline;

namespace OSKHtmlToPdf.Rendering
{
    /// <summary>
    /// Result of the insertion of the position markers in a loaded page (<see cref="ElementLocator.InsertMarkersAsync"/>): the
    /// search of the destinations of the links and the headings of the outline, each with its marker
    /// </summary>
    internal sealed class MarkerInsertion
    {
        #region Properties

        /// <summary>
        /// Result of the search of each fragment of a destination, in the order of the fragments
        /// </summary>
        public IReadOnlyList<FragmentResolution> Resolutions { get; }
        /// <summary>
        /// Headings <c>h1</c>-<c>h6</c> of the page, in the order of the document, with the index of their markers; empty if
        /// they were not requested or the markers could not be inserted
        /// </summary>
        public IReadOnlyList<OutlineHeading>     Headings    { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the result of an insertion
        /// </summary>
        /// <param name="resolutions">Result of the search of each fragment, in order</param>
        /// <param name="headings">Headings of the page with their markers, in order</param>
        public MarkerInsertion(IReadOnlyList<FragmentResolution> resolutions, IReadOnlyList<OutlineHeading> headings)
        {
            Resolutions = resolutions;
            Headings    = headings;
        }

        #endregion
    }
}
