using System;
using System.Collections.Generic;
using OSKHtmlToPdf.HeaderFooter;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.HeaderFooter
{
    /// <summary>
    /// Tests of the key of the documents of headers and footers, created from the objects as the conversion does: equal keys
    /// for objects that would load the same document in the same way, different keys for every option that changes the loaded
    /// document (interventions 007 and 008)
    /// </summary>
    [TestClass]
    public class HeaderFooterKeyTests
    {
        #region Constants

        /// <summary>
        /// HTML of the header documents of the tests
        /// </summary>
        private const string HEADERHTML = "<p class=\"page\">0</p>";

        /// <summary>
        /// Option of the object changed by a test, see <see cref="ChangeOption"/>
        /// </summary>
        private const string JAVASCRIPTDELAY       = "JavaScriptDelay";
        private const string DEBUGJAVASCRIPT       = "DebugJavaScript";
        private const string ERRORHANDLING         = "ErrorHandling";
        private const string RESOURCEERRORHANDLING = "ResourceErrorHandling";
        private const string ENABLEJAVASCRIPT      = "EnableJavaScript";
        private const string BACKGROUND            = "Background";
        private const string MEDIATYPE             = "MediaType";
        private const string ZOOM                  = "Zoom";
        private const string HEADER                = "Header";
        private const string HEADERVALUE           = "HeaderValue";
        private const string PROPAGATEHEADERS      = "PropagateHeaders";
        private const string USERNAME              = "UserName";
        private const string PASSWORD              = "Password";
        private const string LOCALFILEACCESS       = "LocalFileAccess";
        private const string ALLOWEDPATH           = "AllowedPath";
        private const string LOADIMAGES            = "LoadImages";
        private const string SPACING               = "Spacing";
        private const string LINE                  = "Line";
        private const string POSTFIELD             = "PostField";
        private const string WINDOWSTATUS          = "WindowStatus";
        private const string RUNSCRIPT             = "RunScript";
        private const string USERSTYLESHEET        = "UserStyleSheet";

        #endregion

        #region Methods

        #region Equal keys

        /// <summary>
        /// Two objects with the same HTML document and the same options have equal keys, with the same hash code
        /// </summary>
        [TestMethod]
        public void Equals_SameHtmlDocumentAndOptions_ReturnsTrue()
        {
            // Arrange
            var first  = CreateHtmlKey(CreateHtmlObject());
            var second = CreateHtmlKey(CreateHtmlObject());

            // Act
            var result = first.Equals(second);

            // Assert
            Assert.IsTrue(result);
            Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        }

        /// <summary>
        /// The options that do not change the loaded document leave the key unchanged: spacing and line place the strips on the
        /// pages of each object, the POST fields go only with the main request of the object, window status, scripts to run and
        /// user style sheet are tied to the content of the page and are not inherited
        /// </summary>
        /// <param name="option">Changed option</param>
        [TestMethod]
        [DataRow(SPACING)]
        [DataRow(LINE)]
        [DataRow(POSTFIELD)]
        [DataRow(WINDOWSTATUS)]
        [DataRow(RUNSCRIPT)]
        [DataRow(USERSTYLESHEET)]
        public void Equals_OptionWithoutEffectOnDocument_ReturnsTrue(string option)
        {
            // Arrange
            var changed = CreateHtmlObject();
            ChangeOption(changed, option);
            var first  = CreateHtmlKey(CreateHtmlObject());
            var second = CreateHtmlKey(changed);

            // Act
            var result = first.Equals(second);

            // Assert
            Assert.IsTrue(result);
            Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        }

        /// <summary>
        /// The HTTP headers are compared by name without regard to case and in any order, the allowed paths in any order
        /// </summary>
        [TestMethod]
        public void Equals_HeadersAndPathsInOtherOrderOrCase_ReturnsTrue()
        {
            // Arrange
            var firstObject  = CreateHtmlObject();
            var secondObject = CreateHtmlObject();
            firstObject.Requests.Headers["X-First"]  = "one";
            firstObject.Requests.Headers["X-Second"] = "two";
            firstObject.Requests.AllowedPaths.Add("first");
            firstObject.Requests.AllowedPaths.Add("second");
            secondObject.Requests.Headers["x-second"] = "two";
            secondObject.Requests.Headers["X-FIRST"]  = "one";
            secondObject.Requests.AllowedPaths.Add("second");
            secondObject.Requests.AllowedPaths.Add("first");

            // Act
            var result = CreateHtmlKey(firstObject).Equals(CreateHtmlKey(secondObject));

            // Assert
            Assert.IsTrue(result);
        }

        /// <summary>
        /// Two objects with the same text header and the same known values generate the same HTML: equal keys, whatever the
        /// options of the objects, which the text model does not inherit
        /// </summary>
        [TestMethod]
        public void Equals_SameTextModelAndKnownValues_ReturnsTrue()
        {
            // Arrange
            var firstObject  = CreateTextObject("[page]/[topage]");
            var secondObject = CreateTextObject("[page]/[topage]");
            secondObject.Web.Zoom                   = 1.5;
            secondObject.Load.JavaScriptDelay       = TimeSpan.FromSeconds(1);
            secondObject.Requests.Headers["X-Test"] = "value";
            var first  = HeaderFooterRenderer.CreateKey(firstObject, HeaderFooterPosition.Header, CreateKnownValues("Title"));
            var second = HeaderFooterRenderer.CreateKey(secondObject, HeaderFooterPosition.Header, CreateKnownValues("Other"));

            // Act
            var result = first.Equals(second);

            // Assert: the title is not in the text, so its value does not change the HTML
            Assert.IsTrue(first.IsTemplate);
            Assert.IsTrue(result);
        }

        #endregion

        #region Different keys

        /// <summary>
        /// Every option of the object inherited by its HTML document changes the key
        /// </summary>
        /// <param name="option">Changed option</param>
        [TestMethod]
        [DataRow(JAVASCRIPTDELAY)]
        [DataRow(DEBUGJAVASCRIPT)]
        [DataRow(ERRORHANDLING)]
        [DataRow(RESOURCEERRORHANDLING)]
        [DataRow(ENABLEJAVASCRIPT)]
        [DataRow(BACKGROUND)]
        [DataRow(MEDIATYPE)]
        [DataRow(ZOOM)]
        [DataRow(HEADER)]
        [DataRow(HEADERVALUE)]
        [DataRow(PROPAGATEHEADERS)]
        [DataRow(USERNAME)]
        [DataRow(PASSWORD)]
        [DataRow(LOCALFILEACCESS)]
        [DataRow(ALLOWEDPATH)]
        [DataRow(LOADIMAGES)]
        public void Equals_InheritedOptionChanged_ReturnsFalse(string option)
        {
            // Arrange
            var changed = CreateHtmlObject();
            ChangeOption(changed, option);

            // Act
            var result = CreateHtmlKey(CreateHtmlObject()).Equals(CreateHtmlKey(changed));

            // Assert
            Assert.IsFalse(result);
        }

        /// <summary>
        /// The same document as header and as footer has different keys: the copies are aligned on different sides
        /// </summary>
        [TestMethod]
        public void Equals_OtherPosition_ReturnsFalse()
        {
            // Arrange
            var pageObject = CreateHtmlObject();
            pageObject.Footer.Html = pageObject.Header.Html;
            var header = HeaderFooterRenderer.CreateKey(pageObject, HeaderFooterPosition.Header, CreateKnownValues("Title"));
            var footer = HeaderFooterRenderer.CreateKey(pageObject, HeaderFooterPosition.Footer, CreateKnownValues("Title"));

            // Act
            var result = header.Equals(footer);

            // Assert
            Assert.IsFalse(result);
        }

        /// <summary>
        /// Different sources of the HTML document give different keys: other HTML, base location, file, URL, URL with other
        /// user information or fragment
        /// </summary>
        /// <param name="first">Description of the first source</param>
        /// <param name="second">Description of the second source</param>
        [TestMethod]
        [DataRow("html:<p>A</p>", "html:<p>B</p>")]
        [DataRow("html:<p>A</p>", "base:<p>A</p>")]
        [DataRow("file:header.html", "file:footer.html")]
        [DataRow("file:header.html", "html:header.html")]
        [DataRow("url:http://localhost/header.html", "url:http://localhost/footer.html")]
        [DataRow("url:http://localhost/header.html", "url:http://user@localhost/header.html")]
        [DataRow("url:http://localhost/header.html", "url:http://localhost/header.html#top")]
        public void Equals_OtherSource_ReturnsFalse(string first, string second)
        {
            // Arrange
            var firstObject  = CreateHtmlObject();
            var secondObject = CreateHtmlObject();
            firstObject.Header.Html  = CreateSource(first);
            secondObject.Header.Html = CreateSource(second);

            // Act
            var result = CreateHtmlKey(firstObject).Equals(CreateHtmlKey(secondObject));

            // Assert
            Assert.IsFalse(result);
        }

        /// <summary>
        /// A text header with the title generates a different HTML for objects with different titles: different keys
        /// </summary>
        [TestMethod]
        public void Equals_TextModelWithOtherTitle_ReturnsFalse()
        {
            // Arrange
            var first  = HeaderFooterRenderer.CreateKey(CreateTextObject("[title]"), HeaderFooterPosition.Header,
                CreateKnownValues("First title"));
            var second = HeaderFooterRenderer.CreateKey(CreateTextObject("[title]"), HeaderFooterPosition.Header,
                CreateKnownValues("Second title"));

            // Act
            var result = first.Equals(second);

            // Assert
            Assert.IsFalse(result);
        }

        /// <summary>
        /// An HTML document of the object equal to the HTML generated from the text model is not the same document: the
        /// text model is never scanned for links
        /// </summary>
        [TestMethod]
        public void Equals_HtmlDocumentEqualToTextModel_ReturnsFalse()
        {
            // Arrange
            var textObject = CreateTextObject("[page]");
            var template   = HeaderFooterRenderer.CreateKey(textObject, HeaderFooterPosition.Header, CreateKnownValues("Title"));
            var htmlObject = CreateTextObject("[page]");
            htmlObject.Header.Html          = HtmlSource.FromHtml(template.Source.Html!);
            htmlObject.Load.JavaScriptDelay = TimeSpan.Zero;
            htmlObject.Web.Background       = false;

            // Act
            var result = template.Equals(CreateHtmlKey(htmlObject));

            // Assert: the options derived from the object are those of the text model, only the kind of document differs
            Assert.IsFalse(result);
        }

        /// <summary>
        /// A key is never equal to null or to an object of another type
        /// </summary>
        [TestMethod]
        public void Equals_NullOrOtherType_ReturnsFalse()
        {
            // Arrange
            var key = CreateHtmlKey(CreateHtmlObject());

            // Act
            // The comparison with null comes last: the nullable analysis takes it as a null check of the key
            var withOtherType = key.Equals(HEADERHTML);
            var withNull      = key.Equals((HeaderFooterKey?)null);

            // Assert
            Assert.IsFalse(withNull);
            Assert.IsFalse(withOtherType);
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Changes an option of an object
        /// </summary>
        /// <param name="pageObject">Object, with the default options and an HTML header</param>
        /// <param name="option">Name of the option, one of the constants of the class</param>
        private static void ChangeOption(PdfObjectOptions pageObject, string option)
        {
            switch (option)
            {
                case JAVASCRIPTDELAY:
                    pageObject.Load.JavaScriptDelay = TimeSpan.FromSeconds(1);
                    break;

                case DEBUGJAVASCRIPT:
                    pageObject.Load.DebugJavaScript = true;
                    break;

                case ERRORHANDLING:
                    pageObject.Load.ErrorHandling = LoadErrorHandling.Skip;
                    break;

                case RESOURCEERRORHANDLING:
                    pageObject.Load.ResourceErrorHandling = LoadErrorHandling.Abort;
                    break;

                case ENABLEJAVASCRIPT:
                    pageObject.Web.EnableJavaScript = false;
                    break;

                case BACKGROUND:
                    pageObject.Web.Background = false;
                    break;

                case MEDIATYPE:
                    pageObject.Web.MediaType = MediaType.Print;
                    break;

                case ZOOM:
                    pageObject.Web.Zoom = 1.5;
                    break;

                case HEADER:
                    pageObject.Requests.Headers["X-Test"] = "value";
                    break;

                case HEADERVALUE:
                    pageObject.Requests.Headers["X-Shared"] = "other";
                    break;

                case PROPAGATEHEADERS:
                    pageObject.Requests.PropagateHeaders = true;
                    break;

                case USERNAME:
                    pageObject.Requests.UserName = "user";
                    break;

                case PASSWORD:
                    pageObject.Requests.Password = "password";
                    break;

                case LOCALFILEACCESS:
                    pageObject.Requests.LocalFileAccess = true;
                    break;

                case ALLOWEDPATH:
                    pageObject.Requests.AllowedPaths.Add("allowed");
                    break;

                case LOADIMAGES:
                    pageObject.Requests.LoadImages = false;
                    break;

                case SPACING:
                    pageObject.Header.Spacing = new Length(5, LengthUnit.Millimeter);
                    break;

                case LINE:
                    pageObject.Header.Line = true;
                    break;

                case POSTFIELD:
                    pageObject.Requests.PostFields.Add(PostField.Text("field", "value"));
                    break;

                case WINDOWSTATUS:
                    pageObject.Load.WindowStatus = "ready";
                    break;

                case RUNSCRIPT:
                    pageObject.Load.RunScripts.Add("document.title = 'x'");
                    break;

                case USERSTYLESHEET:
                    pageObject.Web.UserStyleSheet = "user.css";
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(option), option, null);
            }
        }

        /// <summary>
        /// Creates the key of the HTML header of an object
        /// </summary>
        /// <param name="pageObject">Object with an HTML header</param>
        /// <returns>Key of the header</returns>
        private static HeaderFooterKey CreateHtmlKey(PdfObjectOptions pageObject)
            => HeaderFooterRenderer.CreateKey(pageObject, HeaderFooterPosition.Header, CreateKnownValues("Title"));

        /// <summary>
        /// Creates the values known before the printing of an object with a title
        /// </summary>
        /// <param name="title">Title of the object</param>
        /// <returns>Known values</returns>
        private static IReadOnlyDictionary<string, string> CreateKnownValues(string title)
            => new Dictionary<string, string> { ["title"] = title };

        /// <summary>
        /// Creates an object with the default options and an HTML header in memory, with an HTTP header and a user name, so
        /// the tests can change the value of the header and set the password alone
        /// </summary>
        /// <returns>Object</returns>
        private static PdfObjectOptions CreateHtmlObject()
        {
            var result = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>"));
            result.Header.Html                  = HtmlSource.FromHtml(HEADERHTML);
            result.Requests.Headers["X-Shared"] = "value";
            result.Requests.UserName            = "shared";

            return result;
        }

        /// <summary>
        /// Creates an object with a text header with a centered text
        /// </summary>
        /// <param name="center">Centered text of the header</param>
        /// <returns>Object</returns>
        private static PdfObjectOptions CreateTextObject(string center)
        {
            var result = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>PAGE</p>"));
            result.Header.Center = center;

            return result;
        }

        /// <summary>
        /// Creates a source of an HTML document from its description: "html:" followed by the HTML, "base:" followed by the
        /// HTML with the current folder as base location, "file:" followed by the path, "url:" followed by the URL
        /// </summary>
        /// <param name="description">Description of the source</param>
        /// <returns>Source</returns>
        private static HtmlSource CreateSource(string description)
        {
            HtmlSource result;
            var separator = description.IndexOf(':');
            var kind      = description.Substring(0, separator);
            var value     = description.Substring(separator + 1);

            switch (kind)
            {
                case "html":
                    result = HtmlSource.FromHtml(value);
                    break;

                case "base":
                    result = HtmlSource.FromHtml(value, Environment.CurrentDirectory);
                    break;

                case "file":
                    result = HtmlSource.FromFile(value);
                    break;

                default:
                    result = HtmlSource.FromUrl(value);
                    break;
            }

            return result;
        }

        #endregion

        #endregion
    }
}
