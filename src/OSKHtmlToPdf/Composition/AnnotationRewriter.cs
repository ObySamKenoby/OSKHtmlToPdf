using System;
using System.Collections.Generic;
using System.Linq;
using OSKHtmlToPdf.Links;
using OSKHtmlToPdf.Rendering;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Rewrites the link annotations of the pages imported into the composed document
    /// </summary>
    /// <remarks>
    /// The browser writes the links to an element of the same page (internal links) as named destinations: the annotation has
    /// <c>/Dest /name</c> and the name is resolved by the <c>/Dests</c> dictionary of the catalog of the printed PDF. The
    /// catalog is not imported with the pages, so every named destination becomes an explicit destination
    /// <c>[page /XYZ left top zoom]</c> to the imported page of the same object.
    /// <para>
    /// Every destination shows its element a top margin below the top of the window. The browser writes the ordinate of its
    /// destinations as the distance of the element from the top of the page in the layout of the page, without top margin and
    /// without zoom: with zoom 1 the window starts a top margin above the element, with another zoom the distance must be
    /// scaled (<see cref="ScaleView"/>). The links between objects follow the same rule.
    /// </para>
    /// <para>
    /// With copies the same page is imported more than once, but PDFsharp imports every object of a source only once: the
    /// copies of a page would share the same annotation objects. <see cref="DetachSharedAnnotations"/> gives every further
    /// copy its own annotations, so that the links of each copy point to the pages of the same copy.
    /// </para>
    /// <para>
    /// The browser writes the links to the other objects of the document as links to their URL: <see cref="RewriteObjectLinks"/>
    /// turns them into explicit destinations to the pages of the same copy, at the position marker of the destination
    /// (<see cref="ElementLocator"/>) or at the start of the object. The annotations of the position markers are removed by
    /// <see cref="RemoveMarkers"/>, and <see cref="FilterLinks"/> removes the internal or external links of an object when its
    /// options disable them.
    /// </para>
    /// <para>
    /// The links of the strips of headers and footers are read from their PDF with <see cref="ReadUriLinks"/> and added to
    /// the pages with <see cref="AddUriLink"/> (<see cref="StripOverlay"/>), before the links are rewritten.
    /// </para>
    /// <para>
    /// The links of the tables of contents to the placeholder URLs of the outline are rewritten with
    /// <see cref="RewriteUriLinks"/>, and the links back from the headings are added with <see cref="AddDestinationLink"/>
    /// (<see cref="OutlineLinks"/>), before the filters.
    /// </para>
    /// </remarks>
    internal static class AnnotationRewriter
    {
        #region Constants

        /// <summary>
        /// Key of the dictionary of the named destinations in the catalog
        /// </summary>
        private const string DESTSKEY = "/Dests";

        /// <summary>
        /// Key of the page that owns an annotation
        /// </summary>
        private const string PAGEKEY = "/P";

        /// <summary>
        /// Keys of the action of a link annotation and of the URI of the action
        /// </summary>
        private const string ACTIONKEY = "/A";
        private const string URIKEY    = "/URI";

        /// <summary>
        /// Key of the destination of a link annotation
        /// </summary>
        private const string DESTKEY = "/Dest";

        /// <summary>
        /// Key of the annotations of a page
        /// </summary>
        private const string ANNOTSKEY = "/Annots";

        /// <summary>
        /// Keys of the subtype of an annotation and of the type of an action
        /// </summary>
        private const string SUBTYPEKEY    = "/Subtype";
        private const string ACTIONTYPEKEY = "/S";

        /// <summary>
        /// Keys of the type of a dictionary, of the rectangle of an annotation and of its border
        /// </summary>
        private const string TYPEKEY   = "/Type";
        private const string RECTKEY   = "/Rect";
        private const string BORDERKEY = "/Border";

        /// <summary>
        /// Types of the dictionaries of the annotations and of the actions
        /// </summary>
        private const string ANNOTATIONTYPE = "/Annot";
        private const string ACTIONTYPE     = "/Action";

        /// <summary>
        /// Width of the border of the links added: no border, as the browser writes its links
        /// </summary>
        private const int NOBORDER = 0;

        /// <summary>
        /// Subtype of the link annotations
        /// </summary>
        private const string LINKSUBTYPE = "/Link";

        /// <summary>
        /// Types of the actions that go to a destination of the same document and that open a URI
        /// </summary>
        private const string GOTOACTION = "/GoTo";
        private const string URIACTION  = "/URI";

        /// <summary>
        /// Kind of view of the explicit destinations to a position: the page with the given top at the top of the window, with
        /// left and zoom unchanged (value 0), as the browser writes its destinations
        /// </summary>
        private const string XYZVIEW       = "/XYZ";
        private const int    UNCHANGEDVIEW = 0;

        /// <summary>
        /// Index of the top in the items of an <c>/XYZ</c> view after the page: <c>/XYZ left top zoom</c>
        /// </summary>
        private const int XYZTOPINDEX = 2;

        /// <summary>
        /// Zoom of an object printed at its size: the ordinates of the browser need no correction
        /// </summary>
        private const double NOZOOM = 1;

        /// <summary>
        /// Key of the destination array in a destination dictionary (<c>&lt;&lt; /D [...] &gt;&gt;</c>), a form allowed by
        /// the PDF specification for the values of <c>/Dests</c>
        /// </summary>
        private const string DESTINATIONARRAYKEY = "/D";

        #endregion

        #region Methods

        /// <summary>
        /// Gives a page just imported its own annotation objects: an annotation already imported with another page (a former
        /// copy of the same page) is replaced on this page with a clone
        /// </summary>
        /// <remarks>
        /// To call right after the import of every page, before rewriting the destinations: the clones keep the named
        /// destinations of the original. PDFsharp sets <c>/P</c> of the imported annotations to the last page imported, so
        /// the original gets back its own page and the clone gets this page. An indirect <c>/Annots</c> array, which the
        /// copies would share too, is replaced with a direct array.
        /// </remarks>
        /// <param name="composed">Composed document that owns the page</param>
        /// <param name="page">Page just imported</param>
        /// <param name="annotationPages">Annotations already met in the composition and the page that owns each; updated with
        /// the annotations of <paramref name="page"/></param>
        /// <returns>Number of annotations cloned</returns>
        public static int DetachSharedAnnotations(PdfDocument composed, PdfPage page, IDictionary<PdfReference, PdfPage> annotationPages)
        {
            var result      = 0;
            var annotations = GetOwnAnnotationArray(composed, page);

            if (annotations != null)
            {
                for (var index = 0; index < annotations.Elements.Count; index++)
                {
                    if (annotations.Elements[index] is PdfReference reference && reference.Value is PdfDictionary annotation)
                    {
                        if (annotationPages.TryGetValue(reference, out var ownerPage))
                        {
                            // Clone copies the direct values (rectangle, action, ...) and keeps the references to shared
                            // objects, such as the appearance streams, which are never changed
                            var clone = (PdfDictionary)annotation.Clone();

                            composed.Internals.AddObject(clone);
                            SetOwnerPage(clone, page);
                            SetOwnerPage(annotation, ownerPage);
                            annotations.Elements[index]       = clone.Reference!;
                            annotationPages[clone.Reference!] = page;
                            result++;
                        }
                        else
                        {
                            annotationPages[reference] = page;
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Removes from a page the annotations of the position markers (<see cref="ElementLocator"/>), which served only to
        /// find the position of elements; a page left without annotations loses its array of annotations
        /// </summary>
        /// <remarks>
        /// To call after <see cref="DetachSharedAnnotations"/>, so that the removal does not touch the other copies.
        /// </remarks>
        /// <param name="page">Imported page</param>
        /// <returns>Number of markers removed</returns>
        public static int RemoveMarkers(PdfPage page)
        {
            var result = 0;

            // The pages without annotations are skipped: PdfPage.Annotations would add an empty /Annots array to them
            if (page.Elements.ContainsKey(ANNOTSKEY))
            {
                var annotations = page.Annotations;

                // Backwards, because the markers are removed from the collection
                for (var index = annotations.Count - 1; index >= 0; index--)
                {
                    var annotation = annotations[index];

                    if (ElementLocator.IsMarkerUri(GetUri(annotation)))
                    {
                        annotations.Remove(annotation);
                        result++;
                    }
                }

                if (annotations.Count == 0)
                {
                    page.Elements.Remove(ANNOTSKEY);
                }
            }

            return result;
        }

        /// <summary>
        /// Rewrites the named destinations of the link annotations on the pages imported from a printed object as explicit
        /// destinations to the imported pages, with the ordinate of the view corrected for the zoom of the object
        /// (<see cref="ScaleView"/>); a link whose name is not defined in the object, or whose page was not imported, is
        /// removed
        /// </summary>
        /// <param name="composed">Composed document that owns the imported pages</param>
        /// <param name="source">Printed PDF of the object, opened in import mode</param>
        /// <param name="importedPages">Pages imported from <paramref name="source"/>, in the order of its pages</param>
        /// <param name="zoom">Zoom with which the object was printed</param>
        /// <returns>Number of destinations rewritten</returns>
        public static int RewriteNamedDestinations(PdfDocument composed, PdfDocument source, IReadOnlyList<PdfPage> importedPages,
            double zoom)
        {
            var result       = 0;
            var destinations = ReadNamedDestinations(source);

            // The pages without annotations are skipped: PdfPage.Annotations would add an empty /Annots array to them
            foreach (var page in importedPages.Where(page => page.Elements.ContainsKey(ANNOTSKEY)))
            {
                var annotations = page.Annotations;

                // Backwards, because the links without destination are removed from the collection
                for (var index = annotations.Count - 1; index >= 0; index--)
                {
                    var annotation = annotations[index];
                    var name       = GetDestinationName(annotation.Elements.GetValue(DESTKEY));

                    if (name != null)
                    {
                        if (destinations.TryGetValue(name, out var destination) && destination.PageIndex < importedPages.Count)
                        {
                            var targetPage = importedPages[destination.PageIndex];
                            var view       = ScaleView(destination.View, zoom, GetPageTop(targetPage));

                            annotation.Elements[DESTKEY] = CreateExplicitDestination(composed, targetPage, view);
                            result++;
                        }
                        else
                        {
                            annotations.Remove(annotation);
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Rewrites the links of an object to the objects of the document, which the browser writes as links to their URL, as
        /// explicit destinations to the pages of the same copy: at the position of the destination, or at the top of the first
        /// page of the object without fragment or without a printed marker
        /// </summary>
        /// <remarks>
        /// To call after <see cref="DetachSharedAnnotations"/>, so that every copy gets its own destinations.
        /// </remarks>
        /// <param name="composed">Composed document that owns the pages</param>
        /// <param name="objectPages">Pages of the object of the links in the copy</param>
        /// <param name="links">Links of the object to the objects of the document</param>
        /// <param name="copyPages">Pages of each object in the same copy, in the order of the objects</param>
        /// <param name="destinations">For each object, the position of each of its destinations
        /// (<see cref="ObjectLinks.Destinations"/>): index of the page in the object and ordinate shown at the top of the
        /// window; null for the start of the object</param>
        /// <returns>Number of links rewritten</returns>
        public static int RewriteObjectLinks(PdfDocument composed, IReadOnlyList<PdfPage> objectPages, ObjectLinks links,
            IReadOnlyList<IReadOnlyList<PdfPage>> copyPages, IReadOnlyList<IReadOnlyList<(int PageIndex, double Top)?>> destinations)
        {
            var result = 0;

            // The pages without annotations are skipped: PdfPage.Annotations would add an empty /Annots array to them
            foreach (var page in objectPages.Where(page => page.Elements.ContainsKey(ANNOTSKEY)))
            {
                var annotations = page.Annotations;

                // Backwards, because the links to an object without pages are removed from the collection
                for (var index = annotations.Count - 1; index >= 0; index--)
                {
                    var annotation = annotations[index];

                    if (links.TryGetTarget(GetUri(annotation), out var target))
                    {
                        var targetPages = copyPages[target.ObjectIndex];
                        var position    = target.MarkerIndex.HasValue
                            ? destinations[target.ObjectIndex][target.MarkerIndex.Value]
                            : null;

                        if (position.HasValue && position.Value.PageIndex < targetPages.Count)
                        {
                            SetExplicitDestination(composed, annotation, targetPages[position.Value.PageIndex], position.Value.Top);
                            result++;
                        }
                        else if (targetPages.Count > 0)
                        {
                            SetExplicitDestination(composed, annotation, targetPages[0], GetPageTop(targetPages[0]));
                            result++;
                        }
                        else
                        {
                            annotations.Remove(annotation);
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Removes from the pages of an object the internal links (destinations in the document, after the rewriting) or the
        /// external links (to a URI) when the options of the object disable them; a page left without annotations loses its
        /// array of annotations
        /// </summary>
        /// <remarks>
        /// To call after the rewriting of the named destinations and of the links between objects, which become internal
        /// links.
        /// </remarks>
        /// <param name="objectPages">Pages of the object</param>
        /// <param name="internalLinks">True to keep the internal links</param>
        /// <param name="externalLinks">True to keep the external links</param>
        /// <returns>Number of links removed</returns>
        public static int FilterLinks(IReadOnlyList<PdfPage> objectPages, bool internalLinks, bool externalLinks)
        {
            var result = 0;

            if (!internalLinks || !externalLinks)
            {
                // The pages without annotations are skipped: PdfPage.Annotations would add an empty /Annots array to them
                foreach (var page in objectPages.Where(page => page.Elements.ContainsKey(ANNOTSKEY)))
                {
                    var annotations = page.Annotations;

                    // Backwards, because the links are removed from the collection
                    for (var index = annotations.Count - 1; index >= 0; index--)
                    {
                        var annotation = annotations[index];
                        var isLink     = annotation.Elements.GetName(SUBTYPEKEY) == LINKSUBTYPE;

                        if (isLink && ((!internalLinks && IsInternalLink(annotation)) || (!externalLinks && IsExternalLink(annotation))))
                        {
                            annotations.Remove(annotation);
                            result++;
                        }
                    }

                    if (annotations.Count == 0)
                    {
                        page.Elements.Remove(ANNOTSKEY);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Adds to a page a link annotation that opens a URI, without border, as the browser writes its links
        /// </summary>
        /// <remarks>
        /// The annotation is written as a dictionary with its action, so the rewriting of the links between objects and the
        /// filters find its URI; <c>PdfLinkAnnotation.CreateWebLink</c> of PDFsharp writes the action only when the document
        /// is saved.
        /// </remarks>
        /// <param name="composed">Composed document that owns the page</param>
        /// <param name="page">Page of the composed document</param>
        /// <param name="rectangle">Area of the link, in points from the bottom left corner of the page</param>
        /// <param name="uri">URI opened by the link</param>
        public static void AddUriLink(PdfDocument composed, PdfPage page, PdfRectangle rectangle, string uri)
        {
            var annotation = CreateLinkAnnotation(composed, rectangle);
            var action     = new PdfDictionary(composed);

            action.Elements[TYPEKEY]       = new PdfName(ACTIONTYPE);
            action.Elements[ACTIONTYPEKEY] = new PdfName(URIACTION);
            action.Elements[URIKEY]        = new PdfString(uri);
            annotation.Elements[ACTIONKEY] = action;
            AddAnnotation(composed, page, annotation);
        }

        /// <summary>
        /// Adds to a page a link annotation to an explicit destination of the document, <c>[page /XYZ 0 top 0]</c>, without
        /// border, as the browser writes its links
        /// </summary>
        /// <remarks>
        /// The annotation is written as a dictionary, like <see cref="AddUriLink"/>, so the filters find its destination.
        /// </remarks>
        /// <param name="composed">Composed document that owns the pages</param>
        /// <param name="page">Page of the composed document that receives the link</param>
        /// <param name="rectangle">Area of the link, in points from the bottom left corner of the page</param>
        /// <param name="targetPage">Page of the destination, in the composed document</param>
        /// <param name="top">Ordinate shown at the top of the window, in points from the bottom of the page</param>
        public static void AddDestinationLink(PdfDocument composed, PdfPage page, PdfRectangle rectangle, PdfPage targetPage,
            double top)
        {
            var annotation = CreateLinkAnnotation(composed, rectangle);

            SetExplicitDestination(composed, annotation, targetPage, top);
            AddAnnotation(composed, page, annotation);
        }

        /// <summary>
        /// Rewrites the links that open a URI accepted by a function as explicit destinations <c>[page /XYZ 0 top 0]</c>; an
        /// accepted link without destination is removed, the other links stay unchanged
        /// </summary>
        /// <remarks>
        /// To call after <see cref="DetachSharedAnnotations"/>, so that every copy gets its own destinations.
        /// </remarks>
        /// <param name="composed">Composed document that owns the pages</param>
        /// <param name="pages">Pages whose links are rewritten</param>
        /// <param name="accepts">Tells whether the URI of a link is one of the links to rewrite</param>
        /// <param name="getDestination">Gets the destination of an accepted URI: page of the composed document and ordinate
        /// shown at the top of the window; null if the URI has no destination</param>
        /// <returns>Number of links rewritten</returns>
        public static int RewriteUriLinks(PdfDocument composed, IReadOnlyList<PdfPage> pages, Func<string, bool> accepts,
            Func<string, (PdfPage Page, double Top)?> getDestination)
        {
            var result = 0;

            // The pages without annotations are skipped: PdfPage.Annotations would add an empty /Annots array to them
            foreach (var page in pages.Where(page => page.Elements.ContainsKey(ANNOTSKEY)))
            {
                var annotations = page.Annotations;

                // Backwards, because the links without destination are removed from the collection
                for (var index = annotations.Count - 1; index >= 0; index--)
                {
                    var annotation = annotations[index];
                    var uri        = GetUri(annotation);

                    if (uri != null && accepts(uri))
                    {
                        var destination = getDestination(uri);

                        if (destination.HasValue)
                        {
                            SetExplicitDestination(composed, annotation, destination.Value.Page, destination.Value.Top);
                            result++;
                        }
                        else
                        {
                            annotations.Remove(annotation);
                        }
                    }
                }

                if (annotations.Count == 0)
                {
                    page.Elements.Remove(ANNOTSKEY);
                }
            }

            return result;
        }

        /// <summary>
        /// Reads the link annotations of a page that open a URI
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>Area of each link, in points from the bottom left corner of the page, and its URI, in the order of the
        /// annotations; the links to a destination (internal links) are left out</returns>
        public static List<(PdfRectangle Rectangle, string Uri)> ReadUriLinks(PdfPage page)
        {
            var result      = new List<(PdfRectangle Rectangle, string Uri)>();
            var annotations = page.Elements.GetArray(ANNOTSKEY);

            if (annotations != null)
            {
                for (var index = 0; index < annotations.Elements.Count; index++)
                {
                    var annotation = annotations.Elements.GetDictionary(index);
                    var uri        = annotation != null && annotation.Elements.GetName(SUBTYPEKEY) == LINKSUBTYPE
                        ? GetUri(annotation)
                        : null;

                    if (uri != null && annotation!.Elements.ContainsKey(RECTKEY))
                    {
                        result.Add((annotation.Elements.GetRectangle(RECTKEY), uri));
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Creates a link annotation without border and without target
        /// </summary>
        /// <param name="composed">Composed document</param>
        /// <param name="rectangle">Area of the link, in points from the bottom left corner of the page</param>
        /// <returns>Annotation dictionary, not yet added to the document</returns>
        private static PdfDictionary CreateLinkAnnotation(PdfDocument composed, PdfRectangle rectangle)
        {
            var result = new PdfDictionary(composed);

            result.Elements[TYPEKEY]    = new PdfName(ANNOTATIONTYPE);
            result.Elements[SUBTYPEKEY] = new PdfName(LINKSUBTYPE);
            result.Elements[RECTKEY]    = rectangle;
            result.Elements[BORDERKEY]  = new PdfArray(composed, new PdfInteger(NOBORDER), new PdfInteger(NOBORDER),
                new PdfInteger(NOBORDER));

            return result;
        }

        /// <summary>
        /// Adds an annotation to the document and to the annotations of a page
        /// </summary>
        /// <remarks>
        /// PDFsharp keeps the collection of the annotations of a page once it is read: if the page lost its empty annotation
        /// array (<see cref="RemoveMarkers"/>, <see cref="FilterLinks"/>), the collection is put back into the page, so page
        /// and collection share the same array again.
        /// </remarks>
        /// <param name="composed">Composed document that owns the page</param>
        /// <param name="page">Page of the composed document</param>
        /// <param name="annotation">Annotation dictionary</param>
        private static void AddAnnotation(PdfDocument composed, PdfPage page, PdfDictionary annotation)
        {
            var annotations = page.Annotations;

            composed.Internals.AddObject(annotation);

            if (!page.Elements.ContainsKey(ANNOTSKEY))
            {
                page.Elements[ANNOTSKEY] = annotations;
            }

            annotations.Elements.Add(annotation.Reference!);
        }

        /// <summary>
        /// Gets the annotation array of a page, making it direct if it is an indirect object, which the copies of the page
        /// would share
        /// </summary>
        /// <param name="composed">Composed document that owns the page</param>
        /// <param name="page">Imported page</param>
        /// <returns>Annotation array owned by the page; null if the page has no annotations</returns>
        private static PdfArray? GetOwnAnnotationArray(PdfDocument composed, PdfPage page)
        {
            var result = page.Elements.GetArray(ANNOTSKEY);

            if (result != null && page.Elements[ANNOTSKEY] is PdfReference)
            {
                result                   = new PdfArray(composed, result.Elements.ToArray());
                page.Elements[ANNOTSKEY] = result;
            }

            return result;
        }

        /// <summary>
        /// Sets the page that owns an annotation, if the annotation has the key <c>/P</c> (optional for link annotations)
        /// </summary>
        /// <param name="annotation">Annotation</param>
        /// <param name="page">Page that owns the annotation</param>
        private static void SetOwnerPage(PdfDictionary annotation, PdfPage page)
        {
            if (annotation.Elements.ContainsKey(PAGEKEY))
            {
                annotation.Elements[PAGEKEY] = page.Reference;
            }
        }

        /// <summary>
        /// Reads the named destinations of the catalog of a printed PDF
        /// </summary>
        /// <param name="source">Printed PDF, opened in import mode</param>
        /// <returns>For each name, the index of the page in the PDF and the items of the view after the page (e.g.
        /// <c>/XYZ 0 691.92 0</c>); the destinations to a page that is not in the PDF are left out</returns>
        private static Dictionary<string, (int PageIndex, PdfItem[] View)> ReadNamedDestinations(PdfDocument source)
        {
            var result      = new Dictionary<string, (int PageIndex, PdfItem[] View)>();
            var dests       = source.Internals.Catalog.Elements.GetDictionary(DESTSKEY);
            var pageIndexes = new Dictionary<PdfReference, int>();

            // The references of the destinations are the same instances as those of the pages: PDFsharp keeps one reference
            // for each object of the file
            for (var index = 0; index < source.PageCount; index++)
            {
                pageIndexes[source.Pages[index].Reference!] = index;
            }

            if (dests != null)
            {
                foreach (var name in dests.Elements.Keys)
                {
                    var array = GetDestinationArray(dests.Elements.GetObject(name));

                    if (array != null && array.Elements.Count > 0 && array.Elements[0] is PdfReference reference
                        && pageIndexes.TryGetValue(reference, out var pageIndex))
                    {
                        result[name] = (pageIndex, array.Elements.Skip(1).ToArray());
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the array of a destination, written directly or in a destination dictionary
        /// </summary>
        /// <param name="value">Value of a named destination, with the references resolved</param>
        /// <returns>Destination array; null for another value</returns>
        private static PdfArray? GetDestinationArray(PdfObject? value)
            => value as PdfArray ?? (value as PdfDictionary)?.Elements.GetObject(DESTINATIONARRAYKEY) as PdfArray;

        /// <summary>
        /// Gets the name of a named destination of a link annotation
        /// </summary>
        /// <param name="destination">Value of <c>/Dest</c> of the annotation, with the references resolved</param>
        /// <returns>Name with the leading slash, as the keys of <c>/Dests</c>; null for an explicit destination or none</returns>
        private static string? GetDestinationName(PdfItem? destination)
            => (destination as PdfName)?.Value;

        /// <summary>
        /// Gets the URI of a link annotation that opens a URI
        /// </summary>
        /// <param name="annotation">Annotation</param>
        /// <returns>URI of the action; null if the annotation does not open a URI</returns>
        private static string? GetUri(PdfDictionary annotation)
            => annotation.Elements.GetDictionary(ACTIONKEY)?.Elements.GetString(URIKEY);

        /// <summary>
        /// Tells whether a link annotation goes to a destination of the document: with a destination, or with a go-to action
        /// </summary>
        /// <param name="annotation">Link annotation</param>
        /// <returns>True for an internal link</returns>
        private static bool IsInternalLink(PdfDictionary annotation)
            => annotation.Elements.ContainsKey(DESTKEY)
                || annotation.Elements.GetDictionary(ACTIONKEY)?.Elements.GetName(ACTIONTYPEKEY) == GOTOACTION;

        /// <summary>
        /// Tells whether a link annotation opens a URI
        /// </summary>
        /// <param name="annotation">Link annotation</param>
        /// <returns>True for an external link</returns>
        private static bool IsExternalLink(PdfDictionary annotation)
            => annotation.Elements.GetDictionary(ACTIONKEY)?.Elements.GetName(ACTIONTYPEKEY) == URIACTION;

        /// <summary>
        /// Replaces the action of a link annotation with an explicit destination to a position of a page:
        /// <c>[page /XYZ 0 top 0]</c>, with left and zoom unchanged
        /// </summary>
        /// <param name="composed">Composed document</param>
        /// <param name="annotation">Link annotation</param>
        /// <param name="page">Page of the destination, in the composed document</param>
        /// <param name="top">Ordinate shown at the top of the window, in points from the bottom of the page</param>
        private static void SetExplicitDestination(PdfDocument composed, PdfDictionary annotation, PdfPage page, double top)
        {
            var view = new PdfItem[]
            {
                new PdfName(XYZVIEW), new PdfInteger(UNCHANGEDVIEW), new PdfReal(top), new PdfInteger(UNCHANGEDVIEW),
            };

            annotation.Elements.Remove(ACTIONKEY);
            annotation.Elements[DESTKEY] = CreateExplicitDestination(composed, page, view);
        }

        /// <summary>
        /// Corrects the ordinate of an <c>/XYZ</c> view written by the browser for an object printed with a zoom: the browser
        /// writes the distance of the element from the top of the page without zoom, and the distance on the printed page is
        /// that distance multiplied by the zoom
        /// </summary>
        /// <param name="view">Items of the view after the page, e.g. <c>/XYZ 0 691.92 0</c></param>
        /// <param name="zoom">Zoom with which the object was printed</param>
        /// <param name="pageTop">Ordinate of the top edge of the page of the destination</param>
        /// <returns>Items of the view with the corrected ordinate; the same items with zoom 1, for another kind of view or
        /// without a numeric ordinate</returns>
        internal static PdfItem[] ScaleView(PdfItem[] view, double zoom, double pageTop)
        {
            var result = view;

            if (zoom != NOZOOM && view.Length > XYZTOPINDEX && (view[0] as PdfName)?.Value == XYZVIEW
                && TryGetNumber(view[XYZTOPINDEX], out var top))
            {
                result              = (PdfItem[])view.Clone();
                result[XYZTOPINDEX] = new PdfReal(pageTop - (pageTop - top) * zoom);
            }

            return result;
        }

        /// <summary>
        /// Reads the value of a numeric item
        /// </summary>
        /// <param name="item">Item of a PDF array</param>
        /// <param name="value">Value of the number; 0 if the item is not a number</param>
        /// <returns>True if the item is an integer or a real number</returns>
        private static bool TryGetNumber(PdfItem item, out double value)
        {
            var result = true;

            if (item is PdfReal real)
            {
                value = real.Value;
            }
            else if (item is PdfInteger integer)
            {
                value = integer.Value;
            }
            else
            {
                value  = 0;
                result = false;
            }

            return result;
        }

        /// <summary>
        /// Gets the ordinate of the top edge of a page
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>Top edge of the media box, in points from the bottom</returns>
        internal static double GetPageTop(PdfPage page)
            => Math.Max(page.MediaBox.Y1, page.MediaBox.Y2);

        /// <summary>
        /// Gets the ordinate shown at the top of the window by a destination at a marker: the top of the marker raised by the
        /// top margin of its object, up to the top of the page, so the window shows the element a top margin below its top,
        /// like the internal links of the browser. The only rule of the view, for the links between objects and the bookmarks
        /// </summary>
        /// <param name="markerTop">Ordinate of the top edge of the marker, in points from the bottom of the page</param>
        /// <param name="topMargin">Top margin with which the object was printed, in points</param>
        /// <param name="pageTop">Ordinate of the top edge of the page</param>
        /// <returns>Ordinate shown at the top of the window</returns>
        internal static double GetViewTop(double markerTop, double topMargin, double pageTop)
            => Math.Min(markerTop + topMargin, pageTop);

        /// <summary>
        /// Creates an explicit destination to a page of the composed document
        /// </summary>
        /// <param name="composed">Composed document</param>
        /// <param name="page">Page of the composed document</param>
        /// <param name="view">Items of the view after the page, taken from the printed PDF: names and numbers, which belong
        /// to no document</param>
        /// <returns>Destination array <c>[page view...]</c></returns>
        private static PdfArray CreateExplicitDestination(PdfDocument composed, PdfPage page, PdfItem[] view)
        {
            var items = new List<PdfItem> { page.Reference! };

            items.AddRange(view);

            return new PdfArray(composed, items.ToArray());
        }

        #endregion
    }
}
