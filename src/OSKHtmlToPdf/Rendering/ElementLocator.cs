using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Outline;
using OSKHtmlToPdf.Resources;
using PdfSharp.Pdf;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Rendering
{
    /// <summary>
    /// Finds where elements of a page are printed with position markers: before the printing a script inserts in each element
    /// a transparent link to a placeholder URI; the browser writes an annotation for it on the page where the element is
    /// printed, and the composition reads page and ordinate of the annotation and removes it
    /// </summary>
    /// <remarks>
    /// <para>
    /// The script, <c>ElementLocator.js</c>, is an embedded resource of the assembly. The marker of an element with text is a
    /// link 1 px wide at the start of its first printed text, wrapped up to the end of its text node in a span with relative
    /// position (variant F, which does not change the layout, kerning and ligatures included); the marker of an element
    /// without text is a 1×1 px link at its static position (variant D); the marker of a table row goes in its first cell.
    /// Inline declarations with <c>!important</c> and a style sheet in a cascade layer protect the markers from the styles of
    /// the page. The script passes no callback to the DOM, so it works also with the JavaScript of the page disabled.
    /// </para>
    /// <para>
    /// The browser clips the links to the printable area: for a text at the top of a page that rises above it (line height
    /// smaller than the font) the top edge of the annotation is the top of the printable area.
    /// </para>
    /// <para>
    /// The URI of a marker is <c>https://marker.oskhtmltopdf.invalid/&lt;object&gt;/&lt;marker&gt;</c>, with the index of
    /// the object in the document and the index of the marker in the object. A hidden element (<c>display: none</c>,
    /// <c>visibility: hidden</c>, closed <c>details</c>) produces no annotation, so its position is unknown.
    /// </para>
    /// <para>
    /// The same call of the script marks the destinations of the links and, on request, the headings <c>h1</c>-<c>h6</c> of
    /// the outline: an element that is both has a single position, shared by its markers. Another operation of the script
    /// reads the headings without markers, for the measure of the text headers before the printing.
    /// </para>
    /// </remarks>
    internal static class ElementLocator
    {
        #region Constants

        /// <summary>
        /// Host of the URIs of the markers: the top-level domain <c>invalid</c> is reserved and never resolved
        /// </summary>
        internal const string MARKERHOST = "marker.oskhtmltopdf.invalid";

        /// <summary>
        /// Start of the URIs of all the markers
        /// </summary>
        private const string MARKERPREFIX = "https://" + MARKERHOST + "/";

        /// <summary>
        /// Separator between the index of the object and the index of the marker in the URI
        /// </summary>
        private const string SEGMENTSEPARATOR = "/";

        /// <summary>
        /// Name of the embedded resource of the script
        /// </summary>
        private const string SCRIPTRESOURCE = "OSKHtmlToPdf.Rendering.ElementLocator.js";

        /// <summary>
        /// Operation of the script that inserts the markers of the destinations and of the headings
        /// </summary>
        private const string MARKOPERATION = "mark";

        /// <summary>
        /// Operation of the script that reads the headings without inserting markers
        /// </summary>
        private const string HEADINGSOPERATION = "headings";

        /// <summary>
        /// Keys of the annotations of a page, of the action and the rectangle of an annotation and of the URI of an action
        /// </summary>
        private const string ANNOTSKEY = "/Annots";
        private const string ACTIONKEY = "/A";
        private const string RECTKEY   = "/Rect";
        private const string URIKEY    = "/URI";

        /// <summary>
        /// Number of coordinates of a rectangle: left, bottom, right, top
        /// </summary>
        private const int RECTANGLECOORDINATES = 4;

        #endregion

        #region Properties

        /// <summary>
        /// Script of the markers: a function of the name of the operation, of the prefix of the URIs, of the fragments and of the
        /// request of the headings
        /// </summary>
        private static string Script { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Reads the script from the resources of the assembly
        /// </summary>
        static ElementLocator()
        {
            Script = ReadScript();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Inserts a marker in the element indicated by each fragment, as a browser finds it when following a link: the first
        /// element with that id, otherwise the first <c>a</c> element with that name, with the fragment as written and then
        /// percent-decoded; an empty fragment and "top" indicate the top of the document. On request, inserts also a marker in
        /// each heading <c>h1</c>-<c>h6</c> of the main document and returns its level and rendered text
        /// </summary>
        /// <param name="page">Loaded page, ready to be printed</param>
        /// <param name="objectIndex">Index of the object of the page in the document, written in the URIs of the markers</param>
        /// <param name="fragments">Fragments of the URLs of the destinations, without "#" and as written in the URLs; the
        /// marker of <c>fragments[i]</c> has the URI <see cref="GetMarkerUri"/>(<paramref name="objectIndex"/>, i)</param>
        /// <param name="markHeadings">True to mark the headings: the marker of the heading j has the index
        /// <c>fragments.Count + j</c></param>
        /// <param name="source">Description of the origin of the page, for the messages</param>
        /// <param name="report">Receives the warning if the markers cannot be inserted</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Result for each fragment, in order, and headings with their markers; if the script failed, all the
        /// fragments are <see cref="FragmentResolution.Missing"/> and there are no headings</returns>
        /// <exception cref="OperationCanceledException">The operation was cancelled</exception>
        public static async Task<MarkerInsertion> InsertMarkersAsync(IPage page, int objectIndex, IReadOnlyList<string> fragments,
            bool markHeadings, string source, Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            var result = new MarkerInsertion(Array.Empty<FragmentResolution>(), Array.Empty<OutlineHeading>());

            if (fragments.Count > 0 || markHeadings)
            {
                try
                {
                    var marked = await page.EvaluateFunctionAsync<ScriptResult>(Script, MARKOPERATION, GetMarkerPrefix(objectIndex),
                        fragments.ToArray(), markHeadings).WithCancellationAsync(cancellationToken).ConfigureAwait(false);

                    result = new MarkerInsertion(
                        marked.Fragments.Select(code => (FragmentResolution)code).ToList(),
                        marked.Headings.Select(heading => new OutlineHeading(heading.Level, heading.Text, heading.Marker)).ToList());
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    // Without markers the links lead to the start of the object and the object has no headings in the outline:
                    // the document is still printed
                    report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.MarkersFailed, source, ex.Message));
                    result = new MarkerInsertion(fragments.Select(fragment => FragmentResolution.Missing).ToList(),
                        Array.Empty<OutlineHeading>());
                }
            }

            return result;
        }

        /// <summary>
        /// Reads the headings <c>h1</c>-<c>h6</c> of the main document of a loaded page with their level and rendered text,
        /// without inserting markers and without changing the page
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Headings in the order of the document, without markers, with the rules of the texts of
        /// <see cref="InsertMarkersAsync"/>; a heading without printed text (hidden) has empty text, as it would have no
        /// annotation in the printed PDF; null if the script failed</returns>
        /// <exception cref="OperationCanceledException">The operation was cancelled</exception>
        public static async Task<IReadOnlyList<OutlineHeading>?> ReadHeadingsAsync(IPage page, CancellationToken cancellationToken)
        {
            IReadOnlyList<OutlineHeading>? result = null;

            try
            {
                var headings = await page.EvaluateFunctionAsync<ScriptHeading[]>(Script, HEADINGSOPERATION)
                    .WithCancellationAsync(cancellationToken).ConfigureAwait(false);

                result = headings.Select(heading => new OutlineHeading(heading.Level, heading.Text, null)).ToList();
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                // The headings stay unknown: the caller goes on without them
            }

            return result;
        }

        /// <summary>
        /// Gets the URI of a marker
        /// </summary>
        /// <param name="objectIndex">Index of the object in the document</param>
        /// <param name="markerIndex">Index of the marker in the object</param>
        /// <returns>URI of the marker, e.g. <c>https://marker.oskhtmltopdf.invalid/2/0</c></returns>
        public static string GetMarkerUri(int objectIndex, int markerIndex)
            => GetMarkerPrefix(objectIndex) + markerIndex.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Tells whether a URI is the URI of a marker, of any object
        /// </summary>
        /// <param name="uri">URI of a link; null for none</param>
        /// <returns>True for the URI of a marker</returns>
        public static bool IsMarkerUri(string? uri)
            => uri != null && uri.StartsWith(MARKERPREFIX, StringComparison.Ordinal);

        /// <summary>
        /// Reads the positions of the markers of an object from the annotations of its printed PDF
        /// </summary>
        /// <param name="printed">PDF printed for the object, opened with PDFsharp</param>
        /// <param name="objectIndex">Index of the object in the document: the markers of other objects are ignored</param>
        /// <returns>For each marker with an annotation, the index of its page in the PDF and the rectangle of the annotation, in
        /// points from the bottom of the page; with more annotations for the same marker, the first in the order of the
        /// pages</returns>
        public static Dictionary<int, MarkerPosition> ReadMarkers(PdfDocument printed, int objectIndex)
        {
            var result = new Dictionary<int, MarkerPosition>();
            var prefix = GetMarkerPrefix(objectIndex);

            for (var pageIndex = 0; pageIndex < printed.PageCount; pageIndex++)
            {
                var annotations = printed.Pages[pageIndex].Elements.GetArray(ANNOTSKEY);

                if (annotations != null)
                {
                    for (var index = 0; index < annotations.Elements.Count; index++)
                    {
                        var annotation = annotations.Elements.GetDictionary(index);

                        if (annotation != null && TryReadMarker(annotation, prefix, pageIndex, out var markerIndex, out var position)
                            && !result.ContainsKey(markerIndex))
                        {
                            result[markerIndex] = position;
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Reads the index and the position of a marker annotation of an object
        /// </summary>
        /// <param name="annotation">Annotation of a page</param>
        /// <param name="prefix">Start of the URIs of the markers of the object</param>
        /// <param name="pageIndex">Index of the page of the annotation</param>
        /// <param name="markerIndex">Index of the marker; 0 if the annotation is not a marker of the object</param>
        /// <param name="position">Page and rectangle of the annotation, in points from the bottom of the page; null if the
        /// annotation is not a marker of the object</param>
        /// <returns>True if the annotation is a marker of the object with a valid rectangle</returns>
        private static bool TryReadMarker(PdfDictionary annotation, string prefix, int pageIndex, out int markerIndex,
            [NotNullWhen(true)] out MarkerPosition? position)
        {
            var result    = false;
            var uri       = annotation.Elements.GetDictionary(ACTIONKEY)?.Elements.GetString(URIKEY);
            var rectangle = annotation.Elements.GetArray(RECTKEY);

            markerIndex = 0;
            position    = null;

            if (uri != null && uri.StartsWith(prefix, StringComparison.Ordinal)
                && rectangle != null && rectangle.Elements.Count == RECTANGLECOORDINATES
                && int.TryParse(uri.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var index))
            {
                // The rectangle may be written with the corners in any order
                var x1 = rectangle.Elements.GetReal(0);
                var y1 = rectangle.Elements.GetReal(1);
                var x2 = rectangle.Elements.GetReal(2);
                var y2 = rectangle.Elements.GetReal(3);

                markerIndex = index;
                position    = new MarkerPosition(pageIndex, Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));
                result      = true;
            }

            return result;
        }

        /// <summary>
        /// Gets the start of the URIs of the markers of an object
        /// </summary>
        /// <param name="objectIndex">Index of the object in the document</param>
        /// <returns>Start of the URIs, e.g. <c>https://marker.oskhtmltopdf.invalid/2/</c></returns>
        private static string GetMarkerPrefix(int objectIndex)
            => MARKERPREFIX + objectIndex.ToString(CultureInfo.InvariantCulture) + SEGMENTSEPARATOR;

        /// <summary>
        /// Reads the script from the resources of the assembly
        /// </summary>
        /// <returns>Text of the script</returns>
        private static string ReadScript()
        {
            string result;

            using (var stream = typeof(ElementLocator).Assembly.GetManifestResourceStream(SCRIPTRESOURCE)!)
            using (var reader = new StreamReader(stream))
            {
                result = reader.ReadToEnd();
            }

            return result;
        }

        #endregion

        #region Script result

        /// <summary>
        /// Object returned by the script, deserialized by PuppeteerSharp
        /// </summary>
        private sealed class ScriptResult
        {
            /// <summary>
            /// Result code of each fragment: 0 missing, 1 marked, 2 top of the document
            /// </summary>
            public int[]           Fragments { get; set; }
            /// <summary>
            /// Headings of the page with their markers, in the order of the document
            /// </summary>
            public ScriptHeading[] Headings  { get; set; }

            /// <summary>
            /// Creates an empty result
            /// </summary>
            public ScriptResult()
            {
                Fragments = Array.Empty<int>();
                Headings  = Array.Empty<ScriptHeading>();
            }
        }

        /// <summary>
        /// Heading returned by the script, deserialized by PuppeteerSharp
        /// </summary>
        private sealed class ScriptHeading
        {
            /// <summary>
            /// Number of the tag of the heading
            /// </summary>
            public int    Level  { get; set; }
            /// <summary>
            /// Rendered text of the heading, reduced and trimmed
            /// </summary>
            public string Text   { get; set; }
            /// <summary>
            /// Index of the marker of the heading; 0 for the headings read without markers
            /// </summary>
            public int    Marker { get; set; }

            /// <summary>
            /// Creates an empty heading
            /// </summary>
            public ScriptHeading()
            {
                Text = string.Empty;
            }
        }

        #endregion
    }
}
