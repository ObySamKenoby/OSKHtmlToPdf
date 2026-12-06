using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Body of the POST request of an object: <c>application/x-www-form-urlencoded</c> without files, <c>multipart/form-data</c>
    /// with at least one file
    /// </summary>
    /// <remarks>
    /// Both bodies are prepared as bytes at the start of the conversion, with the files read once, and are sent unchanged by the
    /// interception on the main request of the object (<see cref="RequestInterceptor"/>).
    /// </remarks>
    internal static class PostRequest
    {
        #region Constants

        /// <summary>
        /// Type of the body without files
        /// </summary>
        internal const string URLENCODEDCONTENTTYPE = "application/x-www-form-urlencoded";

        /// <summary>
        /// Type of the content of a file in the multipart body
        /// </summary>
        internal const string FILECONTENTTYPE = "application/octet-stream";

        /// <summary>
        /// Separator of the fields of the URL encoded body
        /// </summary>
        private const string FIELDSEPARATOR = "&";

        /// <summary>
        /// Separator of the name and of the value of a field of the URL encoded body
        /// </summary>
        private const string VALUESEPARATOR = "=";

        #endregion

        #region Methods

        /// <summary>
        /// Prepares the bodies of the POST requests of the objects of a document, reading their files once for each object
        /// </summary>
        /// <param name="document">Validated options of the document</param>
        /// <returns>Body by object, for the objects with POST fields; compared by reference</returns>
        /// <exception cref="ConversionException">A file of an object is missing or cannot be read
        /// (<see cref="ConversionError.LoadFailed"/>)</exception>
        internal static async Task<IReadOnlyDictionary<PdfObjectOptions, PostBody>> CreateBodiesAsync(PdfDocumentOptions document)
        {
            var result = new Dictionary<PdfObjectOptions, PostBody>();

            foreach (var documentObject in document.Objects.Where(documentObject => documentObject.Requests.PostFields.Count > 0))
            {
                result.Add(documentObject, (await CreateBodyAsync(documentObject.Source, documentObject.Requests).ConfigureAwait(false))!);
            }

            return result;
        }

        /// <summary>
        /// Prepares the body of the POST request of a single document, reading its files once; used for the objects of a PDF and
        /// for the page of an image
        /// </summary>
        /// <param name="source">Origin of the document, for the messages</param>
        /// <param name="requests">Validated request options of the document</param>
        /// <returns>Body of the request; null if the document has no POST fields</returns>
        /// <exception cref="ConversionException">A file is missing or cannot be read (<see cref="ConversionError.LoadFailed"/>)</exception>
        internal static async Task<PostBody?> CreateBodyAsync(HtmlSource? source, RequestOptions requests)
        {
            PostBody? result = null;

            if (requests.PostFields.Count > 0)
            {
                result = await CreateBodyAsync(requests.PostFields, ReadDocumentFiles(source, requests.PostFields)).ConfigureAwait(false);
            }

            return result;
        }

        /// <summary>
        /// Creates the body of the POST fields: URL encoded without files, multipart with at least one file
        /// </summary>
        /// <param name="fields">Fields of the POST, in order</param>
        /// <param name="files">Content of the files by full path, read with <see cref="ReadFiles"/></param>
        /// <returns>Body of the request, with its type</returns>
        internal static async Task<PostBody> CreateBodyAsync(IList<PostField> fields, IReadOnlyDictionary<string, byte[]> files)
        {
            PostBody result;

            if (HasFiles(fields))
            {
                using (var content = CreateMultipartContent(fields, files))
                {
                    var bytes = await content.ReadAsByteArrayAsync().ConfigureAwait(false);

                    result = new PostBody(content.Headers.ContentType!.ToString(), bytes);
                }
            }
            else
            {
                result = new PostBody(URLENCODEDCONTENTTYPE, Encoding.UTF8.GetBytes(CreateUrlEncodedBody(fields)));
            }

            return result;
        }

        /// <summary>
        /// Tells whether the fields contain a file, which requires the multipart body
        /// </summary>
        /// <param name="fields">Fields of the POST</param>
        /// <returns>True if at least one field is a file</returns>
        internal static bool HasFiles(IEnumerable<PostField> fields)
            => fields.Any(field => field.IsFile);

        /// <summary>
        /// Creates the URL encoded body of text fields: names and values encoded in UTF-8, spaces as <c>+</c>, fields
        /// separated by <c>&amp;</c>
        /// </summary>
        /// <param name="fields">Text fields of the POST, in order</param>
        /// <returns>Body of the request</returns>
        internal static string CreateUrlEncodedBody(IEnumerable<PostField> fields)
            => string.Join(FIELDSEPARATOR, fields.Select(field => WebUtility.UrlEncode(field.Name) + VALUESEPARATOR + WebUtility.UrlEncode(field.Value)));

        /// <summary>
        /// Reads the content of the files of the fields, once for each path
        /// </summary>
        /// <param name="fields">Fields of the POST</param>
        /// <returns>Content of the files by full path, compared as on the file system of the platform</returns>
        /// <exception cref="IOException">A file does not exist or cannot be read</exception>
        /// <exception cref="UnauthorizedAccessException">A file cannot be read</exception>
        internal static IReadOnlyDictionary<string, byte[]> ReadFiles(IEnumerable<PostField> fields)
        {
            var comparer = LocalFileAccess.PlatformComparison == StringComparison.OrdinalIgnoreCase
                               ? StringComparer.OrdinalIgnoreCase
                               : StringComparer.Ordinal;
            var result   = new Dictionary<string, byte[]>(comparer);

            foreach (var field in fields.Where(field => field.IsFile && !result.ContainsKey(field.Value)))
            {
                result.Add(field.Value, File.ReadAllBytes(field.Value));
            }

            return result;
        }

        /// <summary>
        /// Reads the files of the POST fields of a document
        /// </summary>
        /// <param name="source">Origin of the document, for the messages</param>
        /// <param name="fields">POST fields of the document</param>
        /// <returns>Content of the files by full path</returns>
        /// <exception cref="ConversionException">A file is missing or cannot be read (<see cref="ConversionError.LoadFailed"/>)</exception>
        private static IReadOnlyDictionary<string, byte[]> ReadDocumentFiles(HtmlSource? source, IEnumerable<PostField> fields)
        {
            IReadOnlyDictionary<string, byte[]> result;

            try
            {
                result = ReadFiles(fields);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new ConversionException(ConversionError.LoadFailed,
                    string.Format(CultureInfo.CurrentCulture, Messages.PostFileFailed, source, ex.Message), ex);
            }

            return result;
        }

        /// <summary>
        /// Creates the multipart body of the fields, in order: the text fields in UTF-8 without a type, the files with their
        /// name and the type <see cref="FILECONTENTTYPE"/>
        /// </summary>
        /// <param name="fields">Fields of the POST, in order</param>
        /// <param name="files">Content of the files by full path, read with <see cref="ReadFiles"/></param>
        /// <returns>Body of the request, with its type and boundary; the caller disposes it</returns>
        internal static MultipartFormDataContent CreateMultipartContent(IEnumerable<PostField> fields, IReadOnlyDictionary<string, byte[]> files)
        {
            var result = new MultipartFormDataContent();

            try
            {
                foreach (var field in fields)
                {
                    if (field.IsFile)
                    {
                        var content = new ByteArrayContent(files[field.Value]);

                        content.Headers.ContentType = new MediaTypeHeaderValue(FILECONTENTTYPE);
                        result.Add(content, field.Name, Path.GetFileName(field.Value));
                    }
                    else
                    {
                        result.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(field.Value)), field.Name);
                    }
                }
            }
            catch (Exception)
            {
                // The parts already added are disposed with the body
                result.Dispose();
                throw;
            }

            return result;
        }

        #endregion
    }
}
