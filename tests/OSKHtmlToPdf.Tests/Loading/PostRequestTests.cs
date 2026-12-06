using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;

namespace OSKHtmlToPdf.Tests.Loading
{
    /// <summary>
    /// Tests on the body of the POST requests: URL encoded body, reading of the files and multipart body with binary content
    /// </summary>
    [TestClass]
    public class PostRequestTests
    {
        #region Methods

        /// <summary>
        /// Only the fields with a file require the multipart body
        /// </summary>
        [TestMethod]
        public void HasFiles_Fields_TrueOnlyWithAFile()
        {
            // Arrange
            var text = PostField.Text("name", "value");
            var file = PostField.File("upload", "data.bin");

            // Act and assert
            Assert.IsFalse(PostRequest.HasFiles(new[] { text }));
            Assert.IsTrue(PostRequest.HasFiles(new[] { text, file }));
        }

        /// <summary>
        /// The URL encoded body keeps the order, encodes the special and non ASCII characters in UTF-8 and the spaces as +
        /// </summary>
        [TestMethod]
        public void CreateUrlEncodedBody_TextFields_EncodesNamesAndValues()
        {
            // Arrange
            var fields = new[]
            {
                PostField.Text("name", "Città di prova"),
                PostField.Text("a&b", "1=2+3"),
                PostField.Text("empty", string.Empty),
            };

            // Act
            var body = PostRequest.CreateUrlEncodedBody(fields);

            // Assert
            Assert.AreEqual("name=Citt%C3%A0+di+prova&a%26b=1%3D2%2B3&empty=", body);
        }

        /// <summary>
        /// The files are read once for each path; a missing file raises an IOException
        /// </summary>
        [TestMethod]
        public void ReadFiles_Fields_ReadsEachFileOnce()
        {
            // Arrange
            var path    = Path.GetTempFileName();
            var content = new byte[] { 0, 1, 2, 0xC3, 0x28, 0xFF };

            try
            {
                File.WriteAllBytes(path, content);
                var fields  = new[] { PostField.File("first", path), PostField.Text("name", "value"), PostField.File("second", path) };
                var missing = new[] { PostField.File("missing", path + ".missing") };

                // Act
                var files = PostRequest.ReadFiles(fields);

                // Assert
                Assert.HasCount(1, files);
                CollectionAssert.AreEqual(content, files[path]);
                Assert.ThrowsExactly<FileNotFoundException>(() => PostRequest.ReadFiles(missing));
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// The multipart body has the fields in order, separated by CRLF, the text in UTF-8, the file with its name, the type
        /// application/octet-stream and every byte unchanged, also those not valid in UTF-8
        /// </summary>
        [TestMethod]
        public async Task CreateMultipartContent_TextAndFile_HasConformingPartsAndIntactBytes()
        {
            // Arrange
            var path    = Path.Combine(Path.GetTempPath(), "upload.bin");
            var content = Enumerable.Range(0, 256).Select(value => (byte)value).ToArray();
            var fields  = new[] { PostField.Text("title", "Città"), PostField.File("upload", path) };
            var files   = new Dictionary<string, byte[]> { [path] = content };

            // Act
            using var multipart = PostRequest.CreateMultipartContent(fields, files);
            var body     = await multipart.ReadAsByteArrayAsync();
            var text     = Encoding.UTF8.GetString(body);
            var boundary = multipart.Headers.ContentType!.Parameters.Single(parameter => parameter.Name == "boundary").Value!.Trim('"');

            // Assert
            Assert.AreEqual("multipart/form-data", multipart.Headers.ContentType.MediaType);
            Assert.IsTrue(text.StartsWith("--" + boundary + "\r\n", StringComparison.Ordinal), text);
            Assert.Contains("name=title", text);
            Assert.Contains("\r\n\r\nCittà\r\n", text);
            Assert.Contains("name=upload", text);
            Assert.Contains("filename=upload.bin", text);
            Assert.Contains("Content-Type: " + PostRequest.FILECONTENTTYPE, text);
            Assert.IsLessThan(text.IndexOf("name=upload", StringComparison.Ordinal), text.IndexOf("name=title", StringComparison.Ordinal));
            Assert.IsGreaterThanOrEqualTo(0, TestBytes.IndexOf(body, content), "The bytes of the file are altered");
        }

        /// <summary>
        /// Without files the body is URL encoded, with its type; with a file it is multipart, with the boundary in its type
        /// </summary>
        [TestMethod]
        public async Task CreateBodyAsync_Fields_ChoosesEncodingByFiles()
        {
            // Arrange
            var path     = Path.Combine(Path.GetTempPath(), "upload.bin");
            var text     = new[] { PostField.Text("name", "Città") };
            var files    = new Dictionary<string, byte[]> { [path] = new byte[] { 0xFF, 0x00 } };
            var withFile = new[] { PostField.Text("name", "value"), PostField.File("upload", path) };

            // Act
            var urlEncoded = await PostRequest.CreateBodyAsync(text, new Dictionary<string, byte[]>());
            var multipart  = await PostRequest.CreateBodyAsync(withFile, files);

            // Assert
            Assert.AreEqual(PostRequest.URLENCODEDCONTENTTYPE, urlEncoded.ContentType);
            Assert.AreEqual("name=Citt%C3%A0", Encoding.UTF8.GetString(urlEncoded.Content));
            Assert.StartsWith("multipart/form-data; boundary=", multipart.ContentType);
            Assert.IsGreaterThanOrEqualTo(0, TestBytes.IndexOf(multipart.Content, files[path]));
        }

        /// <summary>
        /// The bodies are prepared only for the objects with POST fields
        /// </summary>
        [TestMethod]
        public async Task CreateBodiesAsync_Document_PreparesObjectsWithFields()
        {
            // Arrange
            var document    = new PdfDocumentOptions();
            var withPost    = PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com/form"));
            var withoutPost = PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com/page"));
            withPost.Requests.PostFields.Add(PostField.Text("name", "value"));
            document.Objects.Add(withPost);
            document.Objects.Add(withoutPost);

            // Act
            var bodies = await PostRequest.CreateBodiesAsync(document);

            // Assert
            Assert.HasCount(1, bodies);
            Assert.AreEqual("name=value", Encoding.UTF8.GetString(bodies[withPost].Content));
        }

        /// <summary>
        /// A missing file of the POST fields stops the conversion with a load error that names the object
        /// </summary>
        [TestMethod]
        public async Task CreateBodiesAsync_MissingFile_ThrowsLoadFailed()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var source   = HtmlSource.FromUrl("https://example.com/form");
            var path     = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".missing");
            document.Objects.Add(PdfObjectOptions.Page(source));
            document.Objects[0].Requests.PostFields.Add(PostField.File("upload", path));

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => PostRequest.CreateBodiesAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.StartsWith(source + ":", exception.Message);
            Assert.Contains(path, exception.Message);
        }

        /// <summary>
        /// The body of a single document, as the page of an image, is prepared only with POST fields
        /// </summary>
        [TestMethod]
        public async Task CreateBodyAsync_SingleDocument_PreparesBodyOnlyWithFields()
        {
            // Arrange
            var source      = HtmlSource.FromUrl("https://example.com/form");
            var withPost    = new RequestOptions();
            var withoutPost = new RequestOptions();
            withPost.PostFields.Add(PostField.Text("name", "value"));

            // Act
            var body    = await PostRequest.CreateBodyAsync(source, withPost);
            var noBody  = await PostRequest.CreateBodyAsync(source, withoutPost);

            // Assert
            Assert.IsNotNull(body);
            Assert.AreEqual("name=value", Encoding.UTF8.GetString(body.Content));
            Assert.IsNull(noBody);
        }

        #endregion
    }
}
