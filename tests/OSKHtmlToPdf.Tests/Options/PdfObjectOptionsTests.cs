using System;
using System.Globalization;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the objects of a document: creation of a page, a cover or a table of contents and validation of its options
    /// </summary>
    [TestClass]
    public class PdfObjectOptionsTests
    {
        #region Methods

        /// <summary>
        /// A page keeps its origin and has the default load and rendering options, with internal and external links, included
        /// in the outline
        /// </summary>
        [TestMethod]
        public void Page_Source_HasSourceAndDefaultOptions()
        {
            // Arrange
            var source = HtmlSource.FromUrl("https://example.com/");

            // Act
            var page = PdfObjectOptions.Page(source);

            // Assert
            Assert.AreEqual(PdfObjectKind.Page, page.Kind);
            Assert.AreSame(source, page.Source);
            Assert.IsNotNull(page.Load);
            Assert.IsNotNull(page.Requests);
            Assert.IsNotNull(page.Web);
            Assert.IsTrue(page.ExternalLinks);
            Assert.IsTrue(page.InternalLinks);
            Assert.IsTrue(page.IncludeInOutline);
            Assert.IsFalse(page.TableOfContentsBackLinks);
        }

        /// <summary>
        /// A page without origin is rejected
        /// </summary>
        [TestMethod]
        public void Page_NullSource_ThrowsArgumentNullException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentNullException>(() => PdfObjectOptions.Page(null!));
        }

        /// <summary>
        /// A cover keeps its origin and has the default load and rendering options
        /// </summary>
        [TestMethod]
        public void Cover_Source_HasCoverKindSourceAndDefaultOptions()
        {
            // Arrange
            var source = HtmlSource.FromUrl("https://example.com/");

            // Act
            var cover = PdfObjectOptions.Cover(source);

            // Assert
            Assert.AreEqual(PdfObjectKind.Cover, cover.Kind);
            Assert.AreSame(source, cover.Source);
            Assert.AreEqual(new LoadOptions().JavaScriptDelay, cover.Load.JavaScriptDelay);
            Assert.AreEqual(new WebOptions().Zoom, cover.Web.Zoom);
        }

        /// <summary>
        /// A cover without origin is rejected
        /// </summary>
        [TestMethod]
        public void Cover_NullSource_ThrowsArgumentNullException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentNullException>(() => PdfObjectOptions.Cover(null!));
        }

        /// <summary>
        /// A table of contents has no origin, the options of the table of contents and the default options of a page; it is
        /// described in the messages with a localized text
        /// </summary>
        [TestMethod]
        public void TableOfContents_DefaultOptions_HasNoSourceAndTableOfContentsOptions()
        {
            // Act
            var toc = PdfObjectOptions.TableOfContents();

            // Assert
            Assert.AreEqual(PdfObjectKind.TableOfContents, toc.Kind);
            Assert.IsNull(toc.Source);
            Assert.IsNotNull(toc.TableOfContentsOptions);
            Assert.IsTrue(toc.TableOfContentsOptions.Links);
            Assert.IsTrue(toc.IncludeInOutline);
            Assert.IsTrue(toc.InternalLinks);
            Assert.AreEqual(Messages.TableOfContentsDescription, toc.Description);
        }

        /// <summary>
        /// A table of contents keeps the given options; pages and covers have none
        /// </summary>
        [TestMethod]
        public void TableOfContents_Options_KeepsOptions()
        {
            // Arrange
            var options = new TableOfContentsOptions { Title = "Index" };

            // Act
            var toc = PdfObjectOptions.TableOfContents(options);

            // Assert
            Assert.AreSame(options, toc.TableOfContentsOptions);
            Assert.IsNull(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>")).TableOfContentsOptions);
            Assert.IsNull(PdfObjectOptions.Cover(HtmlSource.FromHtml("<p>Text</p>")).TableOfContentsOptions);
        }

        /// <summary>
        /// The validation of a table of contents includes the options of the table of contents
        /// </summary>
        [TestMethod]
        public void Validate_InvalidTableOfContentsOption_ThrowsArgumentException()
        {
            // Arrange
            var toc = PdfObjectOptions.TableOfContents(new TableOfContentsOptions { TextSizeShrink = 0 });

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(toc.Validate);

            // Assert
            Assert.AreEqual(Messages.OptionTocTextSizeShrinkInvalid, exception.Message);
        }

        /// <summary>
        /// The validation of the object includes the request options, with the origin of the object: POST fields are rejected
        /// for a table of contents, with its description in the message
        /// </summary>
        [TestMethod]
        public void Validate_PostFieldsOnTableOfContents_ThrowsArgumentException()
        {
            // Arrange
            var toc = PdfObjectOptions.TableOfContents();
            toc.Requests.PostFields.Add(PostField.Text("name", "value"));

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(toc.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionPostNotAllowed, Messages.TableOfContentsDescription),
                            exception.Message);
        }

        /// <summary>
        /// POST fields are accepted for a page with an https URL
        /// </summary>
        [TestMethod]
        public void Validate_PostFieldsOnWebPage_DoesNotThrow()
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromUrl("https://example.com/form"));
            page.Requests.PostFields.Add(PostField.Text("name", "value"));

            // Act and assert: no exception
            page.Validate();
        }

        /// <summary>
        /// The validation of the object includes the rendering options
        /// </summary>
        [TestMethod]
        public void Validate_InvalidWebOption_ThrowsArgumentException()
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            page.Web.Zoom = 3;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(page.Validate);
        }

        /// <summary>
        /// The validation of the object includes the load options
        /// </summary>
        [TestMethod]
        public void Validate_InvalidLoadOption_ThrowsArgumentException()
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            page.Load.JavaScriptDelay = TimeSpan.FromSeconds(-1);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(page.Validate);
        }

        /// <summary>
        /// A new object has an empty header, an empty footer and no replacements
        /// </summary>
        [TestMethod]
        public void Page_Source_HasEmptyHeaderFooterAndReplacements()
        {
            // Act
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));

            // Assert
            Assert.IsFalse(page.Header.IsActive);
            Assert.IsFalse(page.Footer.IsActive);
            Assert.AreNotSame(page.Header, page.Footer);
            Assert.IsEmpty(page.Replacements);
        }

        /// <summary>
        /// The names of the replacements are compared without distinction between upper and lower case
        /// </summary>
        [TestMethod]
        public void Replacements_NameInOtherCase_FindsSameReplacement()
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));

            // Act
            page.Replacements["Author"] = "First";
            page.Replacements["author"] = "Second";

            // Assert
            Assert.HasCount(1, page.Replacements);
            Assert.AreEqual("Second", page.Replacements["AUTHOR"]);
        }

        /// <summary>
        /// The validation of the object includes the header, with its name in the message
        /// </summary>
        [TestMethod]
        public void Validate_InvalidHeader_ThrowsArgumentExceptionForHeader()
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            page.Header.FontSize = 0;

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(page.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionFontSizeNotPositive, "Header"), exception.Message);
        }

        /// <summary>
        /// The validation of the object includes the footer, with its name in the message
        /// </summary>
        [TestMethod]
        public void Validate_InvalidFooter_ThrowsArgumentExceptionForFooter()
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            page.Footer.Left = "[page]";
            page.Footer.Html = HtmlSource.FromHtml("<p>Footer</p>");

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(page.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionHeaderFooterTextAndHtml, "Footer"), exception.Message);
        }

        /// <summary>
        /// The header of a cover is validated too, although it is ignored in the conversion
        /// </summary>
        [TestMethod]
        public void Validate_CoverWithInvalidHeader_ThrowsArgumentException()
        {
            // Arrange
            var cover = PdfObjectOptions.Cover(HtmlSource.FromHtml("<p>Text</p>"));
            cover.Header.Spacing = Length.Parse("-1mm");

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(cover.Validate);
        }

        /// <summary>
        /// Replacements with valid names, also with characters outside ASCII and punctuation, are valid
        /// </summary>
        [TestMethod]
        [DataRow("author")]
        [DataRow("città")]
        [DataRow("doc-version_2")]
        [DataRow("pages2")]
        public void Validate_ValidReplacementName_DoesNotThrow(string name)
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            page.Replacements[name] = "Value";

            // Act and assert: no exception
            page.Validate();
        }

        /// <summary>
        /// An empty value of a replacement is valid
        /// </summary>
        [TestMethod]
        public void Validate_EmptyReplacementValue_DoesNotThrow()
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            page.Replacements["author"] = string.Empty;

            // Act and assert: no exception
            page.Validate();
        }

        /// <summary>
        /// A replacement name that is empty or contains spaces or square brackets is rejected
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("two words")]
        [DataRow("tab\tname")]
        [DataRow("[name]")]
        [DataRow("name]")]
        public void Validate_InvalidReplacementName_ThrowsArgumentException(string name)
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            page.Replacements[name] = "Value";

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(page.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionReplacementNameInvalid, name), exception.Message);
        }

        /// <summary>
        /// A replacement with the name of a variable of the page is rejected, also in another case
        /// </summary>
        [TestMethod]
        [DataRow("page")]
        [DataRow("toPage")]
        [DataRow("SECTION")]
        [DataRow("isodate")]
        public void Validate_VariableNameAsReplacement_ThrowsArgumentException(string name)
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            page.Replacements[name] = "Value";

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(page.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionReplacementNameReserved, name), exception.Message);
        }

        /// <summary>
        /// A replacement with a null value, possible for a caller without nullable analysis, is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NullReplacementValue_ThrowsArgumentException()
        {
            // Arrange
            var page = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            page.Replacements["author"] = null!;

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(page.Validate);

            // Assert
            Assert.AreEqual(
                string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing, "Replacements[author]"), exception.Message);
        }

        #endregion
    }
}
