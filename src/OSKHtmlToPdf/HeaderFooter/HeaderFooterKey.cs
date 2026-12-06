using System;
using System.Collections.Generic;
using System.Linq;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Document of a header or footer to load, with the options derived from its object: two objects whose keys are equal load
    /// the same document in the same way, so they can share it
    /// </summary>
    /// <remarks>
    /// The equality compares every field that changes the loaded document: position, source, load, rendering and request
    /// options. The spacing and the line of the header or footer are not part of the key, because they do not change the loaded
    /// document but only its strips on the pages of each object. The viewport and the network options of the context are the
    /// same for every object of the conversion.
    /// </remarks>
    internal sealed class HeaderFooterKey : IEquatable<HeaderFooterKey>
    {
        #region Constants

        /// <summary>
        /// Multiplier of the combination of the hash codes
        /// </summary>
        private const int HASHMULTIPLIER = 31;

        #endregion

        #region Properties

        /// <summary>
        /// Header or footer: side of alignment of the copies in the replication
        /// </summary>
        public HeaderFooterPosition Position { get; }

        /// <summary>
        /// True for the HTML document generated from the text model, false for an HTML document of the object
        /// </summary>
        public bool IsTemplate { get; }

        /// <summary>
        /// Source of the document: the HTML document of the object, or the HTML generated from the text model
        /// </summary>
        public HtmlSource Source { get; }

        /// <summary>
        /// Load options of the document, derived from the object
        /// </summary>
        public LoadOptions Load { get; }

        /// <summary>
        /// Rendering options of the document, derived from the object
        /// </summary>
        public WebOptions Web { get; }

        /// <summary>
        /// Request options of the document, derived from the object
        /// </summary>
        public RequestOptions Requests { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the key of a document; the options become part of the key and must not change afterwards
        /// </summary>
        /// <param name="position">Header or footer</param>
        /// <param name="isTemplate">True for the HTML document generated from the text model</param>
        /// <param name="source">Source of the document</param>
        /// <param name="load">Load options of the document</param>
        /// <param name="web">Rendering options of the document</param>
        /// <param name="requests">Request options of the document</param>
        public HeaderFooterKey(HeaderFooterPosition position, bool isTemplate, HtmlSource source, LoadOptions load, WebOptions web,
            RequestOptions requests)
        {
            Position   = position;
            IsTemplate = isTemplate;
            Source     = source;
            Load       = load;
            Web        = web;
            Requests   = requests;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Tells whether another key denotes the same document, loaded in the same way
        /// </summary>
        /// <param name="other">Other key</param>
        /// <returns>True if the two keys are equal</returns>
        public bool Equals(HeaderFooterKey? other)
            => other != null
               && (ReferenceEquals(this, other)
                   || (Position == other.Position
                       && IsTemplate == other.IsTemplate
                       && SourceEquals(Source, other.Source)
                       && LoadEquals(Load, other.Load)
                       && WebEquals(Web, other.Web)
                       && RequestsEqual(Requests, other.Requests)));

        /// <inheritdoc/>
        public override bool Equals(object? obj)
            => Equals(obj as HeaderFooterKey);

        /// <summary>
        /// Calculates the hash code of the key from the fields that most often tell two documents apart
        /// </summary>
        /// <returns>Hash code</returns>
        public override int GetHashCode()
        {
            var result = (int)Position;

            unchecked
            {
                result = result * HASHMULTIPLIER + IsTemplate.GetHashCode();
                result = result * HASHMULTIPLIER + (int)Source.Kind;
                result = result * HASHMULTIPLIER + StringComparer.Ordinal.GetHashCode(GetSourceText(Source));
                result = result * HASHMULTIPLIER + Load.JavaScriptDelay.GetHashCode();
                result = result * HASHMULTIPLIER + Web.Zoom.GetHashCode();
            }

            return result;
        }

        /// <summary>
        /// Compares two sources of documents field by field; the URLs are compared with user information and fragment
        /// </summary>
        /// <param name="first">First source</param>
        /// <param name="second">Second source</param>
        /// <returns>True if the sources load the same document</returns>
        private static bool SourceEquals(HtmlSource first, HtmlSource second)
            => first.Kind == second.Kind
               && string.Equals(first.FilePath, second.FilePath, StringComparison.Ordinal)
               && string.Equals(first.Url?.AbsoluteUri, second.Url?.AbsoluteUri, StringComparison.Ordinal)
               && string.Equals(first.Html, second.Html, StringComparison.Ordinal)
               && Equals(first.Encoding, second.Encoding)
               && string.Equals(first.BaseUri?.AbsoluteUri, second.BaseUri?.AbsoluteUri, StringComparison.Ordinal);

        /// <summary>
        /// Compares two load options field by field
        /// </summary>
        /// <param name="first">First options</param>
        /// <param name="second">Second options</param>
        /// <returns>True if the options are equal</returns>
        private static bool LoadEquals(LoadOptions first, LoadOptions second)
            => first.JavaScriptDelay == second.JavaScriptDelay
               && string.Equals(first.WindowStatus, second.WindowStatus, StringComparison.Ordinal)
               && first.RunScripts.SequenceEqual(second.RunScripts, StringComparer.Ordinal)
               && first.DebugJavaScript == second.DebugJavaScript
               && first.ErrorHandling == second.ErrorHandling
               && first.ResourceErrorHandling == second.ResourceErrorHandling;

        /// <summary>
        /// Compares two rendering options field by field
        /// </summary>
        /// <param name="first">First options</param>
        /// <param name="second">Second options</param>
        /// <returns>True if the options are equal</returns>
        private static bool WebEquals(WebOptions first, WebOptions second)
            => first.EnableJavaScript == second.EnableJavaScript
               && first.Background == second.Background
               && first.MediaType == second.MediaType
               && first.Zoom.Equals(second.Zoom)
               && string.Equals(first.UserStyleSheet, second.UserStyleSheet, StringComparison.Ordinal);

        /// <summary>
        /// Compares two request options field by field: the HTTP headers by name without regard to case and by value, in any
        /// order; the allowed paths as sets; the POST fields, which are sent only with the main request of an object, are not
        /// compared
        /// </summary>
        /// <param name="first">First options</param>
        /// <param name="second">Second options</param>
        /// <returns>True if the options are equal</returns>
        private static bool RequestsEqual(RequestOptions first, RequestOptions second)
            => HeadersEqual(first.Headers, second.Headers)
               && first.PropagateHeaders == second.PropagateHeaders
               && string.Equals(first.UserName, second.UserName, StringComparison.Ordinal)
               && string.Equals(first.Password, second.Password, StringComparison.Ordinal)
               && first.LocalFileAccess == second.LocalFileAccess
               && new HashSet<string>(first.AllowedPaths, StringComparer.Ordinal).SetEquals(second.AllowedPaths)
               && first.LoadImages == second.LoadImages;

        /// <summary>
        /// Compares two sets of HTTP headers: same names without regard to case, same values
        /// </summary>
        /// <param name="first">First headers</param>
        /// <param name="second">Second headers, whose names are compared without regard to case, as in
        /// <see cref="RequestOptions.Headers"/></param>
        /// <returns>True if the headers are equal</returns>
        private static bool HeadersEqual(IDictionary<string, string> first, IDictionary<string, string> second)
            => first.Count == second.Count
               && first.All(header => second.TryGetValue(header.Key, out var value)
                                      && string.Equals(header.Value, value, StringComparison.Ordinal));

        /// <summary>
        /// Gets the text that identifies a source for the hash code: path, URL or HTML
        /// </summary>
        /// <param name="source">Source</param>
        /// <returns>Identifying text, empty if the source has none</returns>
        private static string GetSourceText(HtmlSource source)
            => source.FilePath ?? source.Url?.AbsoluteUri ?? source.Html ?? string.Empty;

        #endregion
    }
}
