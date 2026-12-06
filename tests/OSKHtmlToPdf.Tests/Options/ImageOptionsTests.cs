using System;
using System.Threading;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the options of the conversion to image: default values, window height and validation, also of the nested
    /// options
    /// </summary>
    [TestClass]
    public class ImageOptionsTests
    {
        #region Constants

        /// <summary>
        /// Address of the page of the tests
        /// </summary>
        private const string PAGEURL = "https://example.com/";

        #endregion

        #region Methods

        /// <summary>
        /// The defaults are PNG, 1024 pixels wide with smart width, full page, no crop, quality 94, no transparency, 60 s
        /// timeout and the default load, request, rendering and network options
        /// </summary>
        [TestMethod]
        public void Constructor_Default_HasDefaultValues()
        {
            // Arrange
            var source = HtmlSource.FromUrl(PAGEURL);

            // Act
            var options = new ImageOptions(source);

            // Assert
            Assert.AreSame(source, options.Source);
            Assert.AreSame(ImageFormat.Png, options.Format);
            Assert.AreEqual(1024, options.Width);
            Assert.IsTrue(options.SmartWidth);
            Assert.IsNull(options.Height);
            Assert.IsNull(options.Crop);
            Assert.AreEqual(94, options.Quality);
            Assert.IsFalse(options.Transparent);
            Assert.AreEqual(TimeSpan.FromSeconds(60), options.Timeout);
            Assert.AreEqual(TimeSpan.FromMilliseconds(200), options.Load.JavaScriptDelay);
            Assert.IsTrue(options.Requests.LoadImages);
            Assert.AreEqual(MediaType.Screen, options.Web.MediaType);
            Assert.AreEqual(1.0, options.Web.Zoom);
            Assert.IsNull(options.Network.Proxy);
        }

        /// <summary>
        /// The origin is required
        /// </summary>
        [TestMethod]
        public void Constructor_NullSource_ThrowsArgumentNullException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentNullException>(() => new ImageOptions(null!));
        }

        /// <summary>
        /// The default options are valid
        /// </summary>
        [TestMethod]
        public void Validate_Default_DoesNotThrow()
        {
            // Arrange
            var options = CreateOptions();

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// The window of the full page is 768 pixels high, as a screen; with a height the window has that height
        /// </summary>
        [TestMethod]
        [DataRow(null, 768)]
        [DataRow(300, 300)]
        public void GetWindowHeight_Height_ReturnsExpected(int? height, int expected)
        {
            // Arrange
            var options = CreateOptions();
            options.Height = height;

            // Act
            var result = options.GetWindowHeight();

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// Width and height at the limits of the range are valid
        /// </summary>
        [TestMethod]
        [DataRow(1, 1)]
        [DataRow(ImageOptions.MAXIMUMSIZE, ImageOptions.MAXIMUMSIZE)]
        [DataRow(800, null)]
        public void Validate_SizeAtLimit_DoesNotThrow(int width, int? height)
        {
            // Arrange
            var options = CreateOptions();
            options.Width  = width;
            options.Height = height;

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// Width and height not greater than zero or beyond the limit of the browser are rejected
        /// </summary>
        [TestMethod]
        [DataRow(0, null)]
        [DataRow(-1, null)]
        [DataRow(ImageOptions.MAXIMUMSIZE + 1, null)]
        [DataRow(800, 0)]
        [DataRow(800, ImageOptions.MAXIMUMSIZE + 1)]
        public void Validate_SizeOutOfRange_ThrowsArgumentException(int width, int? height)
        {
            // Arrange
            var options = CreateOptions();
            options.Width  = width;
            options.Height = height;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        /// <summary>
        /// The quality must be between 0 and 100, also for PNG, which ignores it
        /// </summary>
        [TestMethod]
        [DataRow(0, false)]
        [DataRow(100, false)]
        [DataRow(-1, true)]
        [DataRow(101, true)]
        public void Validate_Quality_ThrowsOnlyOutOfRange(int quality, bool expectedError)
        {
            // Arrange
            var options = CreateOptions();
            options.Quality = quality;

            // Act
            var error = TryValidate(options);

            // Assert
            Assert.AreEqual(expectedError, error != null);
        }

        /// <summary>
        /// The crop area is validated with the options
        /// </summary>
        [TestMethod]
        public void Validate_InvalidCrop_ThrowsArgumentException()
        {
            // Arrange
            var options = CreateOptions();
            options.Crop = new CropArea(-1, 0, null, null);

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        /// <summary>
        /// The transparency is accepted only by the formats with alpha channel: an error with JPEG
        /// </summary>
        [TestMethod]
        [DataRow(0, false)]
        [DataRow(1, true)]
        [DataRow(2, false)]
        public void Validate_Transparent_ThrowsOnlyWithoutAlphaChannel(int formatId, bool expectedError)
        {
            // Arrange
            var options = CreateOptions();
            options.Format      = ImageFormat.FromId(formatId);
            options.Transparent = true;

            // Act
            var error = TryValidate(options);

            // Assert
            Assert.AreEqual(expectedError, error != null);
        }

        /// <summary>
        /// The format is required: a caller without nullable analysis can set null
        /// </summary>
        [TestMethod]
        public void Validate_NullFormat_ThrowsArgumentException()
        {
            // Arrange
            var options = CreateOptions();
            options.Format = null!;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        /// <summary>
        /// The timeout must be greater than zero, or infinite
        /// </summary>
        [TestMethod]
        public void Validate_TimeoutNotPositive_ThrowsArgumentException()
        {
            // Arrange
            var options = CreateOptions();
            options.Timeout = TimeSpan.Zero;

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        /// <summary>
        /// An infinite timeout is valid
        /// </summary>
        [TestMethod]
        public void Validate_InfiniteTimeout_DoesNotThrow()
        {
            // Arrange
            var options = CreateOptions();
            options.Timeout = Timeout.InfiniteTimeSpan;

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// The nested options are validated: load, rendering, requests and network
        /// </summary>
        [TestMethod]
        [DataRow("Load")]
        [DataRow("Web")]
        [DataRow("Requests")]
        [DataRow("Network")]
        public void Validate_InvalidNestedOption_ThrowsArgumentException(string nestedOptions)
        {
            // Arrange
            var options = CreateOptions();

            switch (nestedOptions)
            {
                case "Load":
                    options.Load.JavaScriptDelay = TimeSpan.FromMilliseconds(-1);
                    break;
                case "Web":
                    options.Web.Zoom = 3;
                    break;
                case "Requests":
                    options.Requests.Headers.Add("Invalid Name", "value");
                    break;
                default:
                    options.Network.Proxy = new ProxyOptions { Server = new Uri("ftp://proxy.example.com") };
                    break;
            }

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        /// <summary>
        /// The POST fields are accepted for a page loaded from an http or https URL
        /// </summary>
        [TestMethod]
        public void Validate_PostFieldsOnWebPage_DoesNotThrow()
        {
            // Arrange
            var options = CreateOptions();
            options.Requests.PostFields.Add(PostField.Text("name", "value"));

            // Act and assert: no exception
            options.Validate();
        }

        /// <summary>
        /// The POST fields are rejected for a page in memory
        /// </summary>
        [TestMethod]
        public void Validate_PostFieldsOnHtmlInMemory_ThrowsArgumentException()
        {
            // Arrange
            var options = new ImageOptions(HtmlSource.FromHtml("<p>Text</p>"));
            options.Requests.PostFields.Add(PostField.Text("name", "value"));

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        /// <summary>
        /// Creates the default options of a web page
        /// </summary>
        /// <returns>Options with the default values</returns>
        private static ImageOptions CreateOptions()
            => new(HtmlSource.FromUrl(PAGEURL));

        /// <summary>
        /// Validates the options and returns the error, if any
        /// </summary>
        /// <param name="options">Options to validate</param>
        /// <returns>Error of the validation; null if the options are valid</returns>
        private static ArgumentException? TryValidate(ImageOptions options)
        {
            ArgumentException? result = null;

            try
            {
                options.Validate();
            }
            catch (ArgumentException ex)
            {
                result = ex;
            }

            return result;
        }

        #endregion
    }
}
