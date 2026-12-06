using System;
using System.Globalization;
using System.Threading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the document options: default values, page size with orientation and validation
    /// </summary>
    [TestClass]
    public class PdfDocumentOptionsTests
    {
        #region Constants

        /// <summary>
        /// Tolerance of the comparisons between sizes in points
        /// </summary>
        private const double DELTA = 0.01;

        #endregion

        #region Methods

        /// <summary>
        /// The defaults are A4 portrait, 10 mm margins, 800 × 600 viewport, 60 s timeout, title of the first object,
        /// compression, one collated copy, page offset 0, bookmarks of 4 levels, default network options and no objects
        /// </summary>
        [TestMethod]
        public void Constructor_Default_HasDefaultValues()
        {
            // Act
            var document = new PdfDocumentOptions();

            // Assert
            Assert.AreSame(PaperSize.A4, document.PaperSize);
            Assert.IsNull(document.PageWidth);
            Assert.IsNull(document.PageHeight);
            Assert.AreEqual(Orientation.Portrait, document.Orientation);
            Assert.AreEqual(new Length(10, LengthUnit.Millimeter), document.Margins.Top);
            Assert.AreEqual(new ViewportSize(800, 600), document.ViewportSize);
            Assert.AreEqual(TimeSpan.FromSeconds(60), document.Timeout);
            Assert.IsNull(document.Title);
            Assert.IsTrue(document.Compression);
            Assert.AreEqual(1, document.Copies);
            Assert.IsTrue(document.Collate);
            Assert.AreEqual(0, document.PageOffset);
            Assert.IsTrue(document.Outline);
            Assert.AreEqual(4, document.OutlineDepth);
            Assert.AreEqual(4, document.LoadConcurrency);
            Assert.IsNotNull(document.Network);
            Assert.IsNull(document.Network.Proxy);
            Assert.IsEmpty(document.Objects);
        }

        /// <summary>
        /// The validation of the document includes the network options
        /// </summary>
        [TestMethod]
        public void Validate_InvalidNetworkOption_ThrowsArgumentException()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>")));
            document.Network.Proxy = new ProxyOptions { Password = "secret" };

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(document.Validate);

            // Assert
            Assert.AreEqual(string.Format(CultureInfo.CurrentCulture, Messages.OptionPasswordWithoutUserName, "Network.Proxy.Password"),
                            exception.Message);
        }

        /// <summary>
        /// A document with the default options and one page is valid
        /// </summary>
        [TestMethod]
        public void Validate_DefaultsWithOnePage_DoesNotThrow()
        {
            // Arrange
            var document = CreateDocument();

            // Act and assert: no exception
            document.Validate();
        }

        /// <summary>
        /// Every page offset is valid, negative values included
        /// </summary>
        [TestMethod]
        [DataRow(-1)]
        [DataRow(5)]
        [DataRow(int.MinValue)]
        [DataRow(int.MaxValue)]
        public void Validate_AnyPageOffset_DoesNotThrow(int pageOffset)
        {
            // Arrange
            var document = CreateDocument();
            document.PageOffset = pageOffset;

            // Act and assert: no exception
            document.Validate();
        }

        /// <summary>
        /// The validation of the document includes the headers, footers and replacements of its objects
        /// </summary>
        [TestMethod]
        public void Validate_ObjectWithInvalidReplacement_ThrowsArgumentException()
        {
            // Arrange
            var document = CreateDocument();
            document.Objects[0].Replacements["page"] = "Value";

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// The landscape orientation swaps width and height of the page size
        /// </summary>
        [TestMethod]
        public void GetPageWidth_Landscape_SwapsDimensions()
        {
            // Arrange
            var document = CreateDocument();
            document.Orientation = Orientation.Landscape;

            // Act
            var width  = document.GetPageWidth().ToPoints();
            var height = document.GetPageHeight().ToPoints();

            // Assert
            Assert.AreEqual(841.89, width, DELTA);
            Assert.AreEqual(595.28, height, DELTA);
        }

        /// <summary>
        /// The custom page size replaces the standard size when both dimensions are set
        /// </summary>
        [TestMethod]
        public void GetPageWidth_CustomSize_ReplacesPaperSize()
        {
            // Arrange
            var document = CreateDocument();
            document.PageWidth  = Length.Parse("100mm");
            document.PageHeight = Length.Parse("5in");

            // Act
            var width  = document.GetPageWidth();
            var height = document.GetPageHeight();

            // Assert
            Assert.AreEqual(document.PageWidth, width);
            Assert.AreEqual(document.PageHeight, height);
        }

        /// <summary>
        /// Only one custom dimension is rejected
        /// </summary>
        [TestMethod]
        public void Validate_OnlyPageWidth_ThrowsArgumentException()
        {
            // Arrange
            var document = CreateDocument();
            document.PageWidth = Length.Parse("100mm");

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// A custom dimension that is not greater than zero is rejected
        /// </summary>
        [TestMethod]
        [DataRow("0mm")]
        [DataRow("-10mm")]
        public void Validate_NotPositivePageWidth_ThrowsArgumentException(string width)
        {
            // Arrange
            var document = CreateDocument();
            document.PageWidth  = Length.Parse(width);
            document.PageHeight = Length.Parse("100mm");

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// Zero margins are valid
        /// </summary>
        [TestMethod]
        public void Validate_ZeroMargins_DoesNotThrow()
        {
            // Arrange
            var document = CreateDocument();
            document.Margins = new Margins(Length.Parse("0"));

            // Act and assert: no exception
            document.Validate();
        }

        /// <summary>
        /// A negative margin is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NegativeMargin_ThrowsArgumentException()
        {
            // Arrange
            var document = CreateDocument();
            document.Margins.Left = Length.Parse("-1mm");

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// Margins that cover the whole width or height of the page leave no printable area
        /// </summary>
        [TestMethod]
        [DataRow("105mm", "10mm")]
        [DataRow("10mm", "148.5mm")]
        public void Validate_MarginsAsLargeAsPage_ThrowsArgumentException(string horizontal, string vertical)
        {
            // Arrange: A4 portrait, 210 × 297 mm
            var document = CreateDocument();
            document.Margins = new Margins(Length.Parse(vertical), Length.Parse(horizontal), Length.Parse(vertical),
                Length.Parse(horizontal));

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// The printable area is checked with the orientation applied: 200 mm of horizontal margins fit only in landscape
        /// </summary>
        [TestMethod]
        public void Validate_WideMarginsInLandscape_DoesNotThrow()
        {
            // Arrange
            var document = CreateDocument();
            document.Orientation   = Orientation.Landscape;
            document.Margins.Left  = Length.Parse("100mm");
            document.Margins.Right = Length.Parse("100mm");

            // Act and assert: no exception
            document.Validate();
        }

        /// <summary>
        /// A margin set to null is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NullMargin_ThrowsArgumentException()
        {
            // Arrange
            var document = CreateDocument();
            document.Margins.Top = null!;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// A timeout that is not greater than zero is rejected
        /// </summary>
        [TestMethod]
        [DataRow(0)]
        [DataRow(-1000)]
        public void Validate_NotPositiveTimeout_ThrowsArgumentException(int milliseconds)
        {
            // Arrange
            var document = CreateDocument();
            document.Timeout = TimeSpan.FromMilliseconds(milliseconds);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// An infinite timeout disables the limit
        /// </summary>
        [TestMethod]
        public void Validate_InfiniteTimeout_DoesNotThrow()
        {
            // Arrange
            var document = CreateDocument();
            document.Timeout = Timeout.InfiniteTimeSpan;

            // Act and assert: no exception
            document.Validate();
        }

        /// <summary>
        /// A number of copies lower than 1 is rejected
        /// </summary>
        [TestMethod]
        [DataRow(0)]
        [DataRow(-1)]
        public void Validate_NotPositiveCopies_ThrowsArgumentException(int copies)
        {
            // Arrange
            var document = CreateDocument();
            document.Copies = copies;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// A number of documents loaded at the same time lower than 1 is rejected
        /// </summary>
        [TestMethod]
        [DataRow(0)]
        [DataRow(-1)]
        public void Validate_NotPositiveLoadConcurrency_ThrowsArgumentException(int loadConcurrency)
        {
            // Arrange
            var document = CreateDocument();
            document.LoadConcurrency = loadConcurrency;

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(document.Validate);

            // Assert
            Assert.AreEqual(Messages.OptionLoadConcurrencyNotPositive, exception.Message);
        }

        /// <summary>
        /// A negative depth of the bookmarks is rejected
        /// </summary>
        [TestMethod]
        [DataRow(-1)]
        [DataRow(int.MinValue)]
        public void Validate_NegativeOutlineDepth_ThrowsArgumentException(int outlineDepth)
        {
            // Arrange
            var document = CreateDocument();
            document.OutlineDepth = outlineDepth;

            // Act and assert
            var exception = Assert.ThrowsExactly<ArgumentException>(document.Validate);
            Assert.AreEqual(Messages.OptionOutlineDepthNegative, exception.Message);
        }

        /// <summary>
        /// A depth of the bookmarks of 0 (no bookmarks) or greater is valid, also without bookmarks
        /// </summary>
        [TestMethod]
        [DataRow(0, true)]
        [DataRow(1, true)]
        [DataRow(int.MaxValue, true)]
        [DataRow(4, false)]
        public void Validate_NotNegativeOutlineDepth_DoesNotThrow(int outlineDepth, bool outline)
        {
            // Arrange
            var document = CreateDocument();
            document.OutlineDepth = outlineDepth;
            document.Outline      = outline;

            // Act and assert: no exception
            document.Validate();
        }

        /// <summary>
        /// More copies, collated or not, are valid
        /// </summary>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Validate_MoreCopies_DoesNotThrow(bool collate)
        {
            // Arrange
            var document = CreateDocument();
            document.Copies  = 3;
            document.Collate = collate;

            // Act and assert: no exception
            document.Validate();
        }

        /// <summary>
        /// A document without objects is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NoObjects_ThrowsArgumentException()
        {
            // Arrange
            var document = new PdfDocumentOptions();

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// A document of tables of contents only is rejected, because they would have nothing to list
        /// </summary>
        [TestMethod]
        public void Validate_OnlyTablesOfContents_ThrowsArgumentException()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.TableOfContents());
            document.Objects.Add(PdfObjectOptions.TableOfContents());

            // Act
            var exception = Assert.ThrowsExactly<ArgumentException>(document.Validate);

            // Assert
            Assert.AreEqual(Messages.OptionObjectsOnlyTableOfContents, exception.Message);
        }

        /// <summary>
        /// A document with a table of contents and a page is valid, in any order
        /// </summary>
        /// <param name="tocFirst">True for the table of contents before the page</param>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Validate_TableOfContentsAndPage_DoesNotThrow(bool tocFirst)
        {
            // Arrange
            var document = new PdfDocumentOptions();
            var page     = PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>"));
            var toc      = PdfObjectOptions.TableOfContents();
            document.Objects.Add(tocFirst ? toc : page);
            document.Objects.Add(tocFirst ? page : toc);

            // Act and assert
            document.Validate();
        }

        /// <summary>
        /// A document with a cover and several pages is valid
        /// </summary>
        [TestMethod]
        public void Validate_CoverAndTwoPages_DoesNotThrow()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Objects.Add(PdfObjectOptions.Cover(HtmlSource.FromHtml("<p>Cover</p>")));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>First</p>")));
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Second</p>")));

            // Act
            document.Validate();

            // Assert
            Assert.HasCount(3, document.Objects);
        }

        /// <summary>
        /// The validation includes every object, not only the first
        /// </summary>
        [TestMethod]
        public void Validate_InvalidSecondObject_ThrowsArgumentException()
        {
            // Arrange
            var document = CreateDocument();
            document.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Second</p>")));
            document.Objects[1].Web.Zoom = 0;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// A null object is rejected
        /// </summary>
        [TestMethod]
        public void Validate_NullObject_ThrowsArgumentException()
        {
            // Arrange
            var document = new PdfDocumentOptions();
            document.Objects.Add(null!);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// The validation includes the options of the objects
        /// </summary>
        [TestMethod]
        public void Validate_InvalidObjectOption_ThrowsArgumentException()
        {
            // Arrange
            var document = CreateDocument();
            document.Objects[0].Web.Zoom = 0;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// Standard options set to null are rejected
        /// </summary>
        [TestMethod]
        public void Validate_NullPaperSize_ThrowsArgumentException()
        {
            // Arrange
            var document = CreateDocument();
            document.PaperSize = null!;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(document.Validate);
        }

        /// <summary>
        /// The messages of the validation follow the current UI culture, with the numbers in the current culture
        /// </summary>
        [TestMethod]
        public void Validate_ItalianUICulture_ThrowsItalianMessage()
        {
            // Arrange
            var document = CreateDocument();
            document.Objects[0].Web.Zoom = 3;

            var previousCulture   = CultureInfo.CurrentCulture;
            var previousUICulture = CultureInfo.CurrentUICulture;
            var italian           = new CultureInfo("it-IT");
            string message;

            // Act
            try
            {
                CultureInfo.CurrentCulture   = italian;
                CultureInfo.CurrentUICulture = italian;

                var exception = Assert.ThrowsExactly<ArgumentException>(document.Validate);
                message       = exception.Message;
            }
            finally
            {
                CultureInfo.CurrentCulture   = previousCulture;
                CultureInfo.CurrentUICulture = previousUICulture;
            }

            // Assert
            Assert.AreEqual("Il fattore di zoom deve essere compreso tra 0,1 e 2.", message);
        }

        #region Helper methods

        /// <summary>
        /// Creates a document with the default options and one page with HTML in memory
        /// </summary>
        /// <returns>Valid document</returns>
        private static PdfDocumentOptions CreateDocument()
        {
            var result = new PdfDocumentOptions();
            result.Objects.Add(PdfObjectOptions.Page(HtmlSource.FromHtml("<p>Text</p>")));

            return result;
        }

        #endregion

        #endregion
    }
}
