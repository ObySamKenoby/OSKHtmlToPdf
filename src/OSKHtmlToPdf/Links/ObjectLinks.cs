using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.RegularExpressions;
using OSKHtmlToPdf.Rendering;

namespace OSKHtmlToPdf.Links
{
    /// <summary>
    /// Links of a loaded object to the objects of the document, and destinations of the links of the document that point
    /// into the object
    /// </summary>
    /// <remarks>
    /// <para>
    /// A link points to an object when its URL without fragment is the URL of that object: the object of the link itself
    /// first, otherwise the first other object with that URL. The URLs are compared after decoding the percent-encoded
    /// characters, because the URL requested by the converter and the URLs written by the browser may encode them in
    /// different ways, and with the drive letter of the local files in upper case, as the browser writes it (the URL
    /// requested for a path with a lower case drive letter keeps it).
    /// </para>
    /// <para>
    /// The links of an object to its own elements (with a fragment) are left to the browser, which prints them as internal
    /// links; the links of an object to itself without fragment lead to its start. The links to an object that was not
    /// loaded (skipped because of a load error) stay links to its URL.
    /// </para>
    /// <para>
    /// The documents of the headers and footers are sources of links, not destinations: their links join the links of their
    /// object, because the composition draws them on its pages, and a link of theirs to an element of their own object needs
    /// a position marker (<see cref="AddHeaderFooterLinks"/>).
    /// </para>
    /// </remarks>
    internal sealed class ObjectLinks
    {
        #region Constants

        /// <summary>
        /// Character that starts the fragment of a URL
        /// </summary>
        private const char FRAGMENTSEPARATOR = '#';

        /// <summary>
        /// Start of the URLs of the local files, followed by the path
        /// </summary>
        private const string FILEURLPREFIX = "file:///";

        /// <summary>
        /// Start of the URL of a local file with a lower case drive letter, e.g. "file:///c:"; the group is the drive letter
        /// </summary>
        private const string DRIVEURLPATTERN = "^" + FILEURLPREFIX + "([a-z]):";

        /// <summary>
        /// Separator of the drive letter in a path
        /// </summary>
        private const string DRIVESEPARATOR = ":";

        #endregion

        #region Fields

        /// <summary>
        /// Finds the drive letter in the URL of a local file (<see cref="DRIVEURLPATTERN"/>)
        /// </summary>
        private static readonly Regex _driveUrl;

        /// <summary>
        /// Destinations of the links of the object to the objects of the document, by key of their URL
        /// (<see cref="GetLinkKey"/>)
        /// </summary>
        private readonly Dictionary<string, LinkTarget> _links;

        /// <summary>
        /// Fragments of the destinations in the object, in the order of their markers
        /// </summary>
        private readonly List<string> _destinations;

        #endregion

        #region Properties

        /// <summary>
        /// Fragments of the destinations of the links that point into the object, as written in the URLs (not decoded): the
        /// destination <c>i</c> is located by the position marker <c>i</c> of the object (<see cref="ElementLocator"/>)
        /// </summary>
        public IReadOnlyList<string> Destinations => _destinations;

        /// <summary>
        /// Number of links of the object to the objects of the document
        /// </summary>
        public int                   LinkCount    => _links.Count;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the expression of the drive letter
        /// </summary>
        static ObjectLinks()
        {
            _driveUrl = new Regex(DRIVEURLPATTERN, RegexOptions.CultureInvariant);
        }

        /// <summary>
        /// Creates the links of an object, without links and destinations
        /// </summary>
        public ObjectLinks()
        {
            _links        = new Dictionary<string, LinkTarget>(StringComparer.Ordinal);
            _destinations = new List<string>();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Finds the links between the loaded objects and the destinations that need a position marker
        /// </summary>
        /// <param name="objects">URLs and links of the loaded objects and of the documents of their headers and footers, in the
        /// order of the document</param>
        /// <returns>Links of each object, in the same order</returns>
        public static IReadOnlyList<ObjectLinks> Resolve(IReadOnlyList<ScannedObject> objects)
        {
            var result       = objects.Select(scanned => new ObjectLinks()).ToList();
            var documentKeys = objects
                .Select(scanned => new HashSet<string>(scanned.DocumentUrls.Select(GetDocumentKey), StringComparer.Ordinal))
                .ToList();

            for (var sourceIndex = 0; sourceIndex < objects.Count; sourceIndex++)
            {
                foreach (var link in objects[sourceIndex].Links)
                {
                    var targetIndex = FindTargetObject(documentKeys, sourceIndex, GetDocumentKey(link));

                    if (targetIndex >= 0)
                    {
                        result[sourceIndex].AddLink(link, targetIndex, targetIndex == sourceIndex, result[targetIndex]);
                    }
                }

                // The links of the header and footer join the links of their object, after those of the page
                foreach (var headerFooter in objects[sourceIndex].HeadersFooters)
                {
                    AddHeaderFooterLinks(headerFooter, sourceIndex, documentKeys, result);
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the destination of a link of the object written by the browser in the printed PDF
        /// </summary>
        /// <param name="uri">URI of the link annotation; null for none</param>
        /// <param name="target">Destination of the link; null if the link does not point to an object of the document</param>
        /// <returns>True if the link points to an object of the document</returns>
        public bool TryGetTarget(string? uri, [NotNullWhen(true)] out LinkTarget? target)
        {
            target = null;

            return uri != null && _links.TryGetValue(GetLinkKey(uri), out target);
        }

        /// <summary>
        /// Updates the links after the removal of an object of the document that is not a destination of the links (a table of
        /// contents skipped because of a load error): the destinations in the objects after it move back by one position
        /// </summary>
        /// <param name="objectIndex">Index of the removed object</param>
        public void RemoveObject(int objectIndex)
        {
            foreach (var key in _links.Keys.ToList())
            {
                var target = _links[key];

                if (target.ObjectIndex > objectIndex)
                {
                    _links[key] = new LinkTarget(target.ObjectIndex - 1, target.MarkerIndex);
                }
            }
        }

        /// <summary>
        /// Gets the key with which the URL of a document is compared: the absolute URL without fragment, with the
        /// percent-encoded characters decoded and the drive letter of a local file in upper case
        /// </summary>
        /// <param name="url">URL, with or without fragment</param>
        /// <returns>Key of the document; the URL without fragment as it is, if it is not an absolute URL</returns>
        internal static string GetDocumentKey(string url)
        {
            string result;
            var    fragmentStart = url.IndexOf(FRAGMENTSEPARATOR);
            var    documentUrl   = fragmentStart >= 0 ? url.Substring(0, fragmentStart) : url;

            if (Uri.TryCreate(documentUrl, UriKind.Absolute, out var uri))
            {
                result = _driveUrl.Replace(Uri.UnescapeDataString(uri.AbsoluteUri),
                    match => FILEURLPREFIX + match.Groups[1].Value.ToUpperInvariant() + DRIVESEPARATOR);
            }
            else
            {
                result = documentUrl;
            }

            return result;
        }

        /// <summary>
        /// Gets the key with which the URL of a link is compared: the key of the document (<see cref="GetDocumentKey"/>) and
        /// the decoded fragment; an empty fragment is the same as no fragment
        /// </summary>
        /// <param name="url">URL of the link</param>
        /// <returns>Key of the link</returns>
        internal static string GetLinkKey(string url)
        {
            var fragment = GetFragment(url);

            return string.IsNullOrEmpty(fragment)
                ? GetDocumentKey(url)
                : GetDocumentKey(url) + FRAGMENTSEPARATOR + Uri.UnescapeDataString(fragment);
        }

        /// <summary>
        /// Gets the fragment of a URL as written, without the leading "#"
        /// </summary>
        /// <param name="url">URL</param>
        /// <returns>Fragment, possibly empty; null if the URL has no fragment</returns>
        private static string? GetFragment(string url)
        {
            var fragmentStart = url.IndexOf(FRAGMENTSEPARATOR);

            return fragmentStart >= 0 ? url.Substring(fragmentStart + 1) : null;
        }

        /// <summary>
        /// Finds the object to which a link points: the object of the link, otherwise the first other object with the URL
        /// </summary>
        /// <param name="documentKeys">Keys of the URLs of each object</param>
        /// <param name="sourceIndex">Index of the object of the link</param>
        /// <param name="linkDocumentKey">Key of the URL of the link without fragment</param>
        /// <returns>Index of the object; -1 if the link does not point to an object of the document</returns>
        private static int FindTargetObject(IReadOnlyList<HashSet<string>> documentKeys, int sourceIndex, string linkDocumentKey)
        {
            var result = -1;

            if (documentKeys[sourceIndex].Contains(linkDocumentKey))
            {
                result = sourceIndex;
            }
            else
            {
                for (var index = 0; result < 0 && index < documentKeys.Count; index++)
                {
                    if (documentKeys[index].Contains(linkDocumentKey))
                    {
                        result = index;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Adds to the links of an object the links of the document of its header or footer that point to the objects of the
        /// document
        /// </summary>
        /// <remarks>
        /// The document of a header is not the document of its object: a link to an element of the object is printed by the
        /// browser as a link to its URL, so it needs a position marker like a link between objects. The links to an element of
        /// the document of the header itself are printed as internal links of the strips, which have no destination in the
        /// composed document: they are left out here and removed by the composition.
        /// </remarks>
        /// <param name="headerFooter">URLs and links of the document of the header or footer</param>
        /// <param name="objectIndex">Index of the object of the header or footer</param>
        /// <param name="documentKeys">Keys of the URLs of each object</param>
        /// <param name="objectLinks">Links of each object, which receive the links and the destinations</param>
        private static void AddHeaderFooterLinks(ScannedObject headerFooter, int objectIndex,
            IReadOnlyList<HashSet<string>> documentKeys, IReadOnlyList<ObjectLinks> objectLinks)
        {
            var ownKeys = new HashSet<string>(headerFooter.DocumentUrls.Select(GetDocumentKey), StringComparer.Ordinal);

            foreach (var link in headerFooter.Links)
            {
                var documentKey = GetDocumentKey(link);

                if (string.IsNullOrEmpty(GetFragment(link)) || !ownKeys.Contains(documentKey))
                {
                    var targetIndex = FindTargetObject(documentKeys, objectIndex, documentKey);

                    if (targetIndex >= 0)
                    {
                        objectLinks[objectIndex].AddLink(link, targetIndex, false, objectLinks[targetIndex]);
                    }
                }
            }
        }

        /// <summary>
        /// Adds a link of the object to an object of the document; the first link with the same key prevails, and a link to an
        /// element of the object itself is left to the browser
        /// </summary>
        /// <param name="link">Absolute URL of the link</param>
        /// <param name="targetIndex">Index of the object of the destination</param>
        /// <param name="toItself">True if the destination is the object itself</param>
        /// <param name="target">Links of the object of the destination, which receive the fragment of the destination</param>
        private void AddLink(string link, int targetIndex, bool toItself, ObjectLinks target)
        {
            var fragment = GetFragment(link);
            var key      = GetLinkKey(link);

            // The browser prints the links to an element of the same document as internal links, not as links to the URL
            if ((!toItself || string.IsNullOrEmpty(fragment)) && !_links.ContainsKey(key))
            {
                var markerIndex = string.IsNullOrEmpty(fragment) ? (int?)null : target.AddDestination(fragment!);

                _links[key] = new LinkTarget(targetIndex, markerIndex);
            }
        }

        /// <summary>
        /// Adds the fragment of a destination in the object, once
        /// </summary>
        /// <param name="fragment">Fragment as written in the URL</param>
        /// <returns>Index of the destination, which is also the index of its position marker</returns>
        private int AddDestination(string fragment)
        {
            var result = _destinations.IndexOf(fragment);

            if (result < 0)
            {
                result = _destinations.Count;
                _destinations.Add(fragment);
            }

            return result;
        }

        #endregion
    }
}
