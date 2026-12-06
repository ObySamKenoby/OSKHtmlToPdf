using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using OSKHtmlToPdf.Options;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Outline;
using PigDocument = UglyToad.PdfPig.PdfDocument;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Conversions of the test pages with the shared browser and reading of the produced PDFs with PdfPig
    /// </summary>
    internal static class TestPdf
    {
        #region Constants

        /// <summary>
        /// Folder of the test pages of the printing, relative to the pages and to the server
        /// </summary>
        public const string RENDERINGFOLDER = "Rendering";

        /// <summary>
        /// Folder of the test pages of the composition, relative to the pages and to the server
        /// </summary>
        public const string COMPOSITIONFOLDER = "Composition";

        /// <summary>
        /// Points in a millimeter
        /// </summary>
        public const double POINTSPERMILLIMETER = 72 / 25.4;

        #endregion

        #region Methods

        /// <summary>
        /// Returns the full path of a test page of the printing
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Full path</returns>
        public static string GetPagePath(string fileName)
            => GetPagePath(RENDERINGFOLDER, fileName);

        /// <summary>
        /// Returns the full path of a test page of a folder
        /// </summary>
        /// <param name="folder">Folder of the page, relative to the pages</param>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Full path</returns>
        public static string GetPagePath(string folder, string fileName)
            => Path.Combine(TestServer.GetInstance().PagesDirectory, folder, fileName);

        /// <summary>
        /// Returns the URL of a test page of the printing on the test server
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Absolute URL</returns>
        public static string GetPageUrl(string fileName)
            => TestServer.GetInstance().GetUrl(RENDERINGFOLDER + "/" + fileName);

        /// <summary>
        /// Returns the origin of a test page of the printing, as a local file or as a URL of the test server
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <param name="fromUrl">True for the URL, false for the local file</param>
        /// <returns>Origin of the page</returns>
        public static HtmlSource GetPageSource(string fileName, bool fromUrl)
            => fromUrl ? HtmlSource.FromUrl(GetPageUrl(fileName)) : HtmlSource.FromFile(GetPagePath(fileName));

        /// <summary>
        /// Creates a document with the default options and a page object
        /// </summary>
        /// <param name="source">Origin of the page</param>
        /// <returns>Document</returns>
        public static PdfDocumentOptions CreateDocument(HtmlSource source)
        {
            var result = new PdfDocumentOptions();
            result.Objects.Add(PdfObjectOptions.Page(source));

            return result;
        }

        /// <summary>
        /// Converts the document with the shared browser
        /// </summary>
        /// <param name="document">Options of the document</param>
        /// <returns>Content of the PDF</returns>
        public static Task<byte[]> ConvertAsync(PdfDocumentOptions document)
            => new PdfConverter(TestBrowser.GetHost()).ConvertAsync(document);

        /// <summary>
        /// Opens a PDF with PdfPig
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Document to dispose</returns>
        public static PigDocument Open(byte[] pdf)
            => PigDocument.Open(pdf);

        /// <summary>
        /// Returns the text of all the pages of a PDF
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Text of the pages, separated by spaces</returns>
        public static string GetText(byte[] pdf)
        {
            string result;

            using (var document = Open(pdf))
            {
                result = string.Join(" ", document.GetPages().Select(page => page.Text));
            }

            return result;
        }

        /// <summary>
        /// Finds a word in a page
        /// </summary>
        /// <param name="page">Page of the PDF</param>
        /// <param name="text">Text of the word</param>
        /// <returns>Word found</returns>
        public static Word FindWord(Page page, string text)
        {
            var result = page.GetWords().FirstOrDefault(word => word.Text == text);

            Assert.IsNotNull(result, $"Word {text} not found in the page: {page.Text}");

            return result;
        }

        /// <summary>
        /// Reads the bookmarks of a PDF in depth-first order
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Title, level from 1, page number and ordinate of the view of each bookmark; NaN for a view without
        /// ordinate</returns>
        public static List<(string Title, int Level, int PageNumber, double Top)> ReadBookmarks(byte[] pdf)
        {
            var result = new List<(string Title, int Level, int PageNumber, double Top)>();

            using (var document = Open(pdf))
            {
                if (document.TryGetBookmarks(out var bookmarks))
                {
                    AddBookmarks(result, bookmarks.Roots, 1);
                }
            }

            return result;
        }

        /// <summary>
        /// Adds bookmarks and their children to a list, in depth-first order
        /// </summary>
        /// <param name="bookmarks">List that receives the bookmarks</param>
        /// <param name="nodes">Bookmarks of a level</param>
        /// <param name="level">Level of the bookmarks, from 1</param>
        private static void AddBookmarks(List<(string Title, int Level, int PageNumber, double Top)> bookmarks,
            IEnumerable<BookmarkNode> nodes, int level)
        {
            foreach (var node in nodes)
            {
                var documentNode = (DocumentBookmarkNode)node;

                bookmarks.Add((node.Title, level, documentNode.PageNumber, documentNode.Destination.Coordinates.Top ?? double.NaN));
                AddBookmarks(bookmarks, node.Children, level + 1);
            }
        }

        #endregion
    }
}
