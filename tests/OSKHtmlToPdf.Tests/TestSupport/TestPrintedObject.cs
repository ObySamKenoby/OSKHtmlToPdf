using System;
using System.Collections.Generic;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Rendering;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Creates printed objects for the tests of the composition, with the summary read from their PDF as the conversion does
    /// </summary>
    internal static class TestPrintedObject
    {
        #region Methods

        /// <summary>
        /// Creates a printed object
        /// </summary>
        /// <param name="pdf">PDF of the object</param>
        /// <param name="objectIndex">Index of the object in the document, written in the URIs of its markers</param>
        /// <param name="options">Options of the object</param>
        /// <param name="margins">Margins with which the object was printed</param>
        /// <param name="links">Links of the object</param>
        /// <param name="resolutions">Result of the search of each destination of the object</param>
        /// <param name="headings">Headings of the object with their markers; null for none</param>
        /// <returns>Printed object without strips</returns>
        public static PrintedObject Create(byte[] pdf, int objectIndex, PdfObjectOptions options, Margins margins, ObjectLinks links,
            IReadOnlyList<FragmentResolution> resolutions, IReadOnlyList<OutlineHeading>? headings = null)
            => new(pdf, PdfComposer.ReadPrinted(pdf, objectIndex), options, margins, links,
                new MarkerInsertion(resolutions, headings ?? Array.Empty<OutlineHeading>()));

        #endregion
    }
}
