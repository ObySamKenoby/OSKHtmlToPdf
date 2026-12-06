using System;
using System.Collections.Generic;

namespace OSKHtmlToPdf.Links
{
    /// <summary>
    /// URLs and links of a loaded object, or of a document of its header or footer, found by <see cref="LinkScanner"/>
    /// </summary>
    internal sealed class ScannedObject
    {
        #region Properties

        /// <summary>
        /// URLs of the document of the object: the URL after the loading and the requested URL, if different
        /// </summary>
        public IReadOnlyList<string>        DocumentUrls   { get; }
        /// <summary>
        /// Absolute URLs of the links of the main document, in document order, as the browser resolves them
        /// </summary>
        public IReadOnlyList<string>        Links          { get; }
        /// <summary>
        /// URLs and links of the documents of the header and footer of the object: their links are printed on the pages of
        /// the object, but the documents are not destinations of the links of the document; empty if the object has none
        /// </summary>
        public IReadOnlyList<ScannedObject> HeadersFooters { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the result of the scan of an object without documents of header and footer, or of one of these documents
        /// </summary>
        /// <param name="documentUrls">URLs of the document</param>
        /// <param name="links">Absolute URLs of the links of the main document</param>
        public ScannedObject(IReadOnlyList<string> documentUrls, IReadOnlyList<string> links)
            : this(documentUrls, links, Array.Empty<ScannedObject>())
        {
        }

        /// <summary>
        /// Creates the result of the scan of an object with the documents of its header and footer
        /// </summary>
        /// <param name="documentUrls">URLs of the document of the object</param>
        /// <param name="links">Absolute URLs of the links of the main document</param>
        /// <param name="headersFooters">URLs and links of the documents of the header and footer of the object</param>
        public ScannedObject(IReadOnlyList<string> documentUrls, IReadOnlyList<string> links,
            IReadOnlyList<ScannedObject> headersFooters)
        {
            DocumentUrls   = documentUrls;
            Links          = links;
            HeadersFooters = headersFooters;
        }

        #endregion
    }
}
