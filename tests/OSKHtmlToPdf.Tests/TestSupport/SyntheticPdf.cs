using System;
using System.IO;
using System.Linq;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Pdf.IO;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Synthetic PDFs created with PDFsharp for the tests of the composition, without browser: one page for each token, with
    /// the token written in Helvetica (a standard font, so no font file and no font resolver are needed), and links with named
    /// destinations written as the browser writes them
    /// </summary>
    internal static class SyntheticPdf
    {
        #region Constants

        /// <summary>
        /// Name of the font in the resources of the pages
        /// </summary>
        private const string FONTRESOURCE = "/F1";

        /// <summary>
        /// Content stream that writes a token, with the token as placeholder
        /// </summary>
        private const string CONTENTFORMAT = "BT " + FONTRESOURCE + " 24 Tf 72 720 Td ({0}) Tj ET";

        /// <summary>
        /// Content stream of a strip: a token in 10 points at <see cref="STRIPTEXTLEFT"/>, <see cref="STRIPTEXTBOTTOM"/> from
        /// the bottom left corner, with the token as placeholder
        /// </summary>
        private const string STRIPCONTENTFORMAT = "BT " + FONTRESOURCE + " 10 Tf 2 3 Td ({0}) Tj ET";

        /// <summary>
        /// Position of the token of a strip from the bottom left corner of its page, in points
        /// </summary>
        public const double STRIPTEXTLEFT   = 2;
        public const double STRIPTEXTBOTTOM = 3;

        /// <summary>
        /// Key of the content streams of a page
        /// </summary>
        private const string CONTENTSKEY = "/Contents";

        /// <summary>
        /// Key of the filter of a PDF stream
        /// </summary>
        public const string FILTERKEY = "/Filter";

        /// <summary>
        /// Name of the Flate filter
        /// </summary>
        public const string FLATEDECODE = "/FlateDecode";

        /// <summary>
        /// Key of the destination of a link annotation
        /// </summary>
        public const string DESTKEY = "/Dest";

        /// <summary>
        /// Key of the named destinations in the catalog
        /// </summary>
        private const string DESTSKEY = "/Dests";

        /// <summary>
        /// Type of view of the destinations: left, top and zoom
        /// </summary>
        public const string XYZVIEW = "/XYZ";

        /// <summary>
        /// Rectangle of the links, in points from the bottom left corner of the page
        /// </summary>
        private const double LINKLEFT   = 72;
        private const double LINKBOTTOM = 700;
        private const double LINKRIGHT  = 200;
        public const double  LINKTOP    = 720;

        #endregion

        #region Methods

        /// <summary>
        /// Creates a PDF with one page for each token and uncompressed content streams
        /// </summary>
        /// <param name="title">Title of the document; null for none</param>
        /// <param name="tokens">Text of each page, letters and digits only</param>
        /// <returns>Content of the PDF</returns>
        public static byte[] Create(string? title, params string[] tokens)
        {
            byte[] result;

            using (var document = CreateDocument(title, tokens))
            {
                result = Save(document);
            }

            return result;
        }

        /// <summary>
        /// Creates the PDF of the strips of a header or footer: one page of the given size for each token, which is written in
        /// 10 points near the bottom left corner
        /// </summary>
        /// <param name="width">Width of the pages in points</param>
        /// <param name="height">Height of the pages in points</param>
        /// <param name="tokens">Text of each strip, letters and digits only</param>
        /// <returns>Content of the PDF</returns>
        public static byte[] CreateStrips(double width, double height, params string[] tokens)
        {
            byte[] result;

            using (var document = CreateStripDocument(width, height, tokens))
            {
                result = Save(document);
            }

            return result;
        }

        /// <summary>
        /// Creates in memory the document of the strips of a header or footer (<see cref="CreateStrips"/>), to add links to
        /// its pages before saving it
        /// </summary>
        /// <param name="width">Width of the pages in points</param>
        /// <param name="height">Height of the pages in points</param>
        /// <param name="tokens">Text of each strip, letters and digits only</param>
        /// <returns>Document to dispose</returns>
        public static PdfDocument CreateStripDocument(double width, double height, params string[] tokens)
        {
            var result = CreateDocument(null);
            var font   = CreateFont(result);

            foreach (var token in tokens)
            {
                var page = AddPage(result, font, string.Format(STRIPCONTENTFORMAT, token));
                page.Width  = XUnit.FromPoint(width);
                page.Height = XUnit.FromPoint(height);
            }

            return result;
        }

        /// <summary>
        /// Saves a document in memory
        /// </summary>
        /// <param name="document">Document</param>
        /// <returns>Content of the PDF</returns>
        public static byte[] Save(PdfDocument document)
        {
            byte[] result;

            using (var output = new MemoryStream())
            {
                document.Save(output, false);
                result = output.ToArray();
            }

            return result;
        }

        /// <summary>
        /// Adds to the catalog a named destination to a page, as the browser writes it: <c>[page /XYZ 0 top 0]</c>
        /// </summary>
        /// <param name="document">Document</param>
        /// <param name="name">Name of the destination, with the leading slash</param>
        /// <param name="pageIndex">Index of the page</param>
        /// <param name="top">Ordinate of the view, in points from the bottom</param>
        /// <param name="asDictionary">True to write the destination in a dictionary (<c>&lt;&lt; /D [...] &gt;&gt;</c>), a form
        /// allowed by the PDF specification</param>
        public static void AddNamedDestination(PdfDocument document, string name, int pageIndex, double top, bool asDictionary = false)
        {
            var catalog     = document.Internals.Catalog;
            var dests       = catalog.Elements.GetDictionary(DESTSKEY);
            var destination = new PdfArray(document, document.Pages[pageIndex].Reference!, new PdfName(XYZVIEW), new PdfInteger(0),
                new PdfReal(top), new PdfInteger(0));

            if (dests == null)
            {
                dests = new PdfDictionary(document);
                catalog.Elements[DESTSKEY] = dests;
            }

            if (asDictionary)
            {
                var wrapper = new PdfDictionary(document);

                wrapper.Elements["/D"] = destination;
                dests.Elements[name]   = wrapper;
            }
            else
            {
                dests.Elements[name] = destination;
            }
        }

        /// <summary>
        /// Adds to a page a link to a named destination, as the browser writes the internal links
        /// </summary>
        /// <param name="document">Document</param>
        /// <param name="pageIndex">Index of the page of the link</param>
        /// <param name="name">Name of the destination, with the leading slash</param>
        /// <param name="rectangle">Area of the link; null for the area of the links of the token of the page</param>
        public static void AddNamedLink(PdfDocument document, int pageIndex, string name, PdfRectangle? rectangle = null)
        {
            var link = CreateLink(document, pageIndex, rectangle);

            link.Elements[DESTKEY] = new PdfName(name);
        }

        /// <summary>
        /// Adds to a page a link to a URL
        /// </summary>
        /// <param name="document">Document</param>
        /// <param name="pageIndex">Index of the page of the link</param>
        /// <param name="uri">URL of the link</param>
        /// <param name="rectangle">Area of the link; null for the area of the links of the token of the page</param>
        public static void AddUriLink(PdfDocument document, int pageIndex, string uri, PdfRectangle? rectangle = null)
        {
            var link   = CreateLink(document, pageIndex, rectangle);
            var action = new PdfDictionary(document);

            action.Elements["/S"]   = new PdfName("/URI");
            action.Elements["/URI"] = new PdfString(uri);
            link.Elements["/A"]     = action;
        }

        /// <summary>
        /// Creates a document in memory with one page for each token and uncompressed content streams
        /// </summary>
        /// <param name="title">Title of the document; null for none</param>
        /// <param name="tokens">Text of each page, letters and digits only</param>
        /// <returns>Document to dispose</returns>
        public static PdfDocument CreateDocument(string? title, params string[] tokens)
        {
            var result = new PdfDocument();
            var font   = CreateFont(result);

            result.Options.CompressContentStreams = false;
            result.Options.NoCompression          = true;

            if (title != null)
            {
                result.Info.Title = title;
            }

            foreach (var token in tokens)
            {
                AddPage(result, font, string.Format(CONTENTFORMAT, token));
            }

            return result;
        }

        /// <summary>
        /// Gets the content of the first content stream of every page, as written in the file (compressed if filtered)
        /// </summary>
        /// <param name="document">Document</param>
        /// <returns>Content stream dictionaries of the pages, in order</returns>
        public static PdfDictionary[] GetContentStreams(PdfDocument document)
            => document.Pages.Cast<PdfPage>().Select(GetContentStream).ToArray();

        /// <summary>
        /// Gets the blend modes of the graphics states in the resources of a page, e.g. the one of the grayscale rectangle
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>Blend mode of each graphics state that has one, with the leading slash</returns>
        public static string[] GetBlendModes(PdfPage page)
        {
            var states = page.Resources.Elements.GetDictionary("/ExtGState");

            return states == null
                ? Array.Empty<string>()
                : states.Elements.Keys
                    .Select(key => states.Elements.GetDictionary(key))
                    .Where(state => state != null && state.Elements.ContainsKey("/BM"))
                    .Select(state => state!.Elements.GetName("/BM"))
                    .ToArray();
        }

        /// <summary>
        /// Opens a PDF with PDFsharp to examine its objects
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Document to dispose</returns>
        public static PdfDocument Open(byte[] pdf)
        {
            PdfDocument result;

            using (var stream = new MemoryStream(pdf, false))
            {
                result = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
            }

            return result;
        }

        /// <summary>
        /// Adds a page with a content stream
        /// </summary>
        /// <param name="document">Document</param>
        /// <param name="font">Font dictionary, already in the document</param>
        /// <param name="contentText">Operators of the content stream</param>
        /// <returns>Page added</returns>
        private static PdfPage AddPage(PdfDocument document, PdfDictionary font, string contentText)
        {
            var page  = document.AddPage();
            var fonts = new PdfDictionary(document);

            var content = new PdfDictionary(document);

            content.CreateStream(Encoding.ASCII.GetBytes(contentText));
            document.Internals.AddObject(content);

            fonts.Elements[FONTRESOURCE]     = font.Reference;
            page.Resources.Elements["/Font"] = fonts;
            page.Elements[CONTENTSKEY]       = content.Reference;

            return page;
        }

        /// <summary>
        /// Creates a link annotation without destination on a page
        /// </summary>
        /// <param name="document">Document</param>
        /// <param name="pageIndex">Index of the page</param>
        /// <param name="rectangle">Area of the link; null for the area of the links of the token of the page</param>
        /// <returns>Link annotation, already in the annotations of the page</returns>
        private static PdfLinkAnnotation CreateLink(PdfDocument document, int pageIndex, PdfRectangle? rectangle)
        {
            var result = new PdfLinkAnnotation(document);

            result.Rectangle = rectangle ?? new PdfRectangle(new XPoint(LINKLEFT, LINKBOTTOM), new XPoint(LINKRIGHT, LINKTOP));
            document.Pages[pageIndex].Annotations.Add(result);

            return result;
        }

        /// <summary>
        /// Gets the content stream of a page: the single stream written by <see cref="AddPage"/>, or the first of an array
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>Content stream dictionary</returns>
        private static PdfDictionary GetContentStream(PdfPage page)
        {
            var contents = page.Elements.GetObject(CONTENTSKEY);

            return contents is PdfArray array ? (PdfDictionary)((PdfReference)array.Elements[0]).Value : (PdfDictionary)contents!;
        }

        /// <summary>
        /// Creates the dictionary of the standard Helvetica font as an indirect object of the document
        /// </summary>
        /// <param name="document">Document</param>
        /// <returns>Font dictionary</returns>
        private static PdfDictionary CreateFont(PdfDocument document)
        {
            var result = new PdfDictionary(document);

            result.Elements["/Type"]     = new PdfName("/Font");
            result.Elements["/Subtype"]  = new PdfName("/Type1");
            result.Elements["/BaseFont"] = new PdfName("/Helvetica");
            document.Internals.AddObject(result);

            return result;
        }

        #endregion
    }
}
