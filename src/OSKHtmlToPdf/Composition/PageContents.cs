using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Content streams of the pages of the composed document: creation of new streams and enclosure of the content of a page
    /// between two streams, without changing the original streams, which the copies of a page share
    /// </summary>
    internal static class PageContents
    {
        #region Constants

        /// <summary>
        /// Key of the content streams of a page
        /// </summary>
        internal const string CONTENTSKEY = "/Contents";

        #endregion

        #region Methods

        /// <summary>
        /// Creates a content stream as an indirect object, uncompressed
        /// </summary>
        /// <param name="document">Composed document</param>
        /// <param name="content">Operators of the stream</param>
        /// <returns>Reference to the stream</returns>
        public static PdfReference CreateStream(PdfDocument document, string content)
        {
            var stream = new PdfDictionary(document);

            stream.CreateStream(Encoding.ASCII.GetBytes(content));
            document.Internals.AddObject(stream);

            return stream.Reference!;
        }

        /// <summary>
        /// Replaces the content of a page with a new direct array: the first stream, the original streams and the last stream
        /// </summary>
        /// <remarks>
        /// The original contents (a stream, or an array of streams, also indirect) are not changed, because the copies of a
        /// page share them.
        /// </remarks>
        /// <param name="page">Page of the composed document</param>
        /// <param name="first">Stream placed before the original streams</param>
        /// <param name="last">Stream placed after the original streams</param>
        public static void Enclose(PdfPage page, PdfReference first, PdfReference last)
        {
            var contents = new PdfArray(page.Owner);
            var original = page.Elements[CONTENTSKEY];
            var streams  = original is PdfReference reference && reference.Value is PdfArray referencedArray
                ? referencedArray
                : original as PdfArray;

            contents.Elements.Add(first);

            if (streams != null)
            {
                foreach (var stream in streams.Elements)
                {
                    contents.Elements.Add(stream);
                }
            }
            else if (original != null)
            {
                contents.Elements.Add(original);
            }

            contents.Elements.Add(last);
            page.Elements[CONTENTSKEY] = contents;
        }

        #endregion
    }
}
