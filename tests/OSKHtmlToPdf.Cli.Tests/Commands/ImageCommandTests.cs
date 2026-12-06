using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Commands;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Cli.Tests.TestSupport;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.Tests.Commands
{
    /// <summary>
    /// Tests of the image command without browser: input and output, options of the image and shared options built from the
    /// command line, format, origin of the input
    /// </summary>
    [TestClass]
    public class ImageCommandTests
    {
        #region Constants

        private const string INPUTFILE  = "in.html";
        private const string OUTPUTFILE = "out.png";

        /// <summary>
        /// HTML with accented letters, to check the decoding of the standard input
        /// </summary>
        private const string ACCENTEDHTML = "<p>Città è</p>";

        #endregion

        #region Methods

        #region Input and output

        /// <summary>
        /// The output is the second positional argument, also with options after it
        /// </summary>
        [TestMethod]
        public void GetOutput_InputAndOutput_ReturnsSecond()
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "image", INPUTFILE, OUTPUTFILE, "--width", "800" });

            // Act
            var result = ImageCommand.GetOutput(commandLine);

            // Assert
            Assert.AreEqual(OUTPUTFILE, result);
        }

        /// <summary>
        /// Input and output are both required
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "image" })]
        [DataRow(new[] { "image", INPUTFILE })]
        public void GetOutput_MissingPositionals_ThrowsCommandLineException(string[] args)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(args);

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => ImageCommand.GetOutput(commandLine));

            // Assert
            Assert.AreEqual(CliMessages.ImageInputOutputMissing, exception.Message);
        }

        /// <summary>
        /// The image command has a single input: a third positional argument is unexpected
        /// </summary>
        [TestMethod]
        public void GetOutput_ThreePositionals_ThrowsCommandLineException()
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { "image", INPUTFILE, "second.html", OUTPUTFILE });

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => ImageCommand.GetOutput(commandLine));

            // Assert
            StringAssert.Contains(exception.Message, OUTPUTFILE);
        }

        #endregion

        #region Format

        /// <summary>
        /// Without --format the format is the one of the extension of the output, ignoring case, and PNG for the standard
        /// output
        /// </summary>
        [TestMethod]
        [DataRow("out.png", 0)]
        [DataRow("out.JPG", 1)]
        [DataRow("folder/out.jpeg", 1)]
        [DataRow("out.webp", 2)]
        [DataRow("-", 0)]
        public void GetOutputFormat_Output_ReturnsFormat(string output, int expected)
        {
            // Act
            var result = ImageCommand.GetOutputFormat(output);

            // Assert
            Assert.AreEqual(ImageFormat.FromId(expected), result);
        }

        /// <summary>
        /// An output without the extension of a supported format is an error of the command line
        /// </summary>
        [TestMethod]
        [DataRow("out.bmp")]
        [DataRow("out.pdf")]
        [DataRow("out")]
        public void GetOutputFormat_UnknownExtension_ThrowsCommandLineException(string output)
        {
            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => ImageCommand.GetOutputFormat(output));

            // Assert
            StringAssert.Contains(exception.Message, output);
        }

        /// <summary>
        /// --format, also as -f and ignoring case, prevails over the extension of the output, which can then be any
        /// </summary>
        [TestMethod]
        [DataRow("-f", "webp", "out.png", 2)]
        [DataRow("--format", "JPEG", "-", 1)]
        [DataRow("--format", "png", "out.bmp", 0)]
        public void CreateSettings_FormatOption_PrevailsOverExtension(string option, string value, string output, int expected)
        {
            // Act
            var result = BuildSettings("image", option, value, INPUTFILE, output);

            // Assert
            Assert.AreEqual(ImageFormat.FromId(expected), result.Image.Format);
        }

        /// <summary>
        /// A format that is not supported is an invalid value of --format
        /// </summary>
        [TestMethod]
        public void CreateSettings_UnknownFormat_ThrowsCommandLineException()
        {
            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BuildSettings("image", "-f", "bmp", INPUTFILE, OUTPUTFILE));

            // Assert
            StringAssert.Contains(exception.Message, "--format");
            StringAssert.Contains(exception.Message, "webp");
        }

        #endregion

        #region Options of the image

        /// <summary>
        /// Without options the defaults of the library are kept, with the format of the output
        /// </summary>
        [TestMethod]
        public void CreateSettings_NoOptions_KeepsLibraryDefaults()
        {
            // Arrange
            var defaults = new ImageOptions(HtmlSource.FromHtml(ACCENTEDHTML));

            // Act
            var result = BuildSettings("image", INPUTFILE, OUTPUTFILE);

            // Assert
            Assert.AreEqual(Path.GetFullPath(INPUTFILE), result.Image.Source.FilePath);
            Assert.AreEqual(ImageFormat.Png, result.Image.Format);
            Assert.AreEqual(defaults.Width, result.Image.Width);
            Assert.IsTrue(result.Image.SmartWidth);
            Assert.IsNull(result.Image.Height);
            Assert.IsNull(result.Image.Crop);
            Assert.AreEqual(defaults.Quality, result.Image.Quality);
            Assert.IsFalse(result.Image.Transparent);
            Assert.AreEqual(defaults.Timeout, result.Image.Timeout);
            Assert.IsFalse(result.QualityGiven);
            Assert.IsNull(result.CookieJar);
        }

        /// <summary>
        /// The options of the image set size, smart width, crop, quality and transparency, wherever they are written
        /// </summary>
        [TestMethod]
        public void CreateSettings_ImageOptions_SetImage()
        {
            // Arrange
            var args = new[]
            {
                "image", "--width", "800", "--height", "600", "--disable-smart-width", INPUTFILE, "--crop-x", "10", "--crop-y", "20",
                "--crop-w", "300", "--crop-h", "400", "out.webp", "--quality", "50", "--transparent",
            };

            // Act
            var result = BuildSettings(args);

            // Assert
            Assert.AreEqual(800, result.Image.Width);
            Assert.AreEqual(600, result.Image.Height);
            Assert.IsFalse(result.Image.SmartWidth);
            Assert.AreEqual(10, result.Image.Crop!.X);
            Assert.AreEqual(20, result.Image.Crop.Y);
            Assert.AreEqual(300, result.Image.Crop.Width);
            Assert.AreEqual(400, result.Image.Crop.Height);
            Assert.AreEqual(50, result.Image.Quality);
            Assert.IsTrue(result.QualityGiven);
            Assert.IsTrue(result.Image.Transparent);
            Assert.AreEqual(ImageFormat.WebP, result.Image.Format);
        }

        /// <summary>
        /// A single crop option creates the crop area: the other coordinate starts from the edge and the sizes reach the end
        /// </summary>
        [TestMethod]
        public void CreateSettings_SingleCropOption_CreatesCropWithDefaults()
        {
            // Act
            var crop = BuildSettings("image", "--crop-y", "100", INPUTFILE, OUTPUTFILE).Image.Crop!;

            // Assert
            Assert.AreEqual(0, crop.X);
            Assert.AreEqual(100, crop.Y);
            Assert.IsNull(crop.Width);
            Assert.IsNull(crop.Height);
        }

        /// <summary>
        /// Of two opposite options the last one prevails
        /// </summary>
        [TestMethod]
        public void CreateSettings_OppositeOptions_LastPrevails()
        {
            // Act
            var result = BuildSettings("image", "--disable-smart-width", "--transparent", INPUTFILE, "--enable-smart-width",
                "--no-transparent", OUTPUTFILE);

            // Assert
            Assert.IsTrue(result.Image.SmartWidth);
            Assert.IsFalse(result.Image.Transparent);
        }

        /// <summary>
        /// A value that is not an integer is an error of the command line that names the option
        /// </summary>
        [TestMethod]
        [DataRow("--width", "wide")]
        [DataRow("--height", "1.5")]
        [DataRow("--crop-w", "x")]
        [DataRow("--quality", "high")]
        public void CreateSettings_InvalidValue_ThrowsCommandLineException(string option, string value)
        {
            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BuildSettings("image", option, value, INPUTFILE, OUTPUTFILE));

            // Assert
            StringAssert.Contains(exception.Message, option);
        }

        /// <summary>
        /// Values out of range and transparency with JPEG are rejected by the validation of the library, before the browser
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "--width", "0" }, OUTPUTFILE)]
        [DataRow(new[] { "--height", "20000" }, OUTPUTFILE)]
        [DataRow(new[] { "--quality", "101" }, "out.jpg")]
        [DataRow(new[] { "--crop-w", "0" }, OUTPUTFILE)]
        [DataRow(new[] { "--transparent" }, "out.jpg")]
        public void Validate_InvalidImageOptions_ThrowsArgumentException(string[] options, string output)
        {
            // Arrange
            var settings = BuildSettings(new[] { "image" }.Concat(options).Concat(new[] { INPUTFILE, output }).ToArray());

            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => settings.Image.Validate());
        }

        /// <summary>
        /// --quality with PNG gives a warning, since the format ignores it; with JPEG and WebP, or without --quality, nothing
        /// </summary>
        [TestMethod]
        [DataRow(new[] { "--quality", "50" }, "out.png", true)]
        [DataRow(new[] { "--quality", "50" }, "out.jpg", false)]
        [DataRow(new[] { "--quality", "50" }, "out.webp", false)]
        [DataRow(new string[0], "out.png", false)]
        public void GetQualityWarning_Format_WarnsOnlyForIgnoredQuality(string[] options, string output, bool expected)
        {
            // Arrange
            var settings = BuildSettings(new[] { "image" }.Concat(options).Concat(new[] { INPUTFILE, output }).ToArray());

            // Act
            var result = ImageCommand.GetQualityWarning(settings);

            // Assert
            Assert.AreEqual(expected, result != null);
        }

        #endregion

        #region Shared options

        /// <summary>
        /// The options shared with the pdf command set loading, appearance, requests, network, timeout and browser of the image
        /// </summary>
        [TestMethod]
        public void CreateSettings_SharedOptions_SetImageAndBrowser()
        {
            // Arrange
            var args = new[]
            {
                "image", "--zoom", "2", "--print-media-type", "--javascript-delay", "500", "--window-status", "ready",
                "--run-script", "init()", "--load-error-handling", "ignore", INPUTFILE, "--custom-header", "X-Test", "value",
                "--username", "user", "--no-images", "--allow", "folder", "--timeout", "30", "--browser", "browser.exe",
                "--no-sandbox", "--proxy", "proxy.example.com:3128", "--bypass-proxy-for", "*.example.com", "--cookie", "session",
                "abc", "--cookie-jar", "cookies.txt", "--ignore-certificate-errors", OUTPUTFILE,
            };

            // Act
            var result = BuildSettings(args);

            // Assert
            var image = result.Image;
            Assert.AreEqual(2, image.Web.Zoom);
            Assert.AreEqual(MediaType.Print, image.Web.MediaType);
            Assert.AreEqual(TimeSpan.FromMilliseconds(500), image.Load.JavaScriptDelay);
            Assert.AreEqual("ready", image.Load.WindowStatus);
            CollectionAssert.AreEqual(new[] { "init()" }, image.Load.RunScripts.ToList());
            Assert.AreEqual(LoadErrorHandling.Ignore, image.Load.ErrorHandling);
            Assert.AreEqual("value", image.Requests.Headers["X-Test"]);
            Assert.AreEqual("user", image.Requests.UserName);
            Assert.IsFalse(image.Requests.LoadImages);
            CollectionAssert.AreEqual(new[] { Path.GetFullPath("folder") }, image.Requests.AllowedPaths.ToList());
            Assert.AreEqual(TimeSpan.FromSeconds(30), image.Timeout);
            Assert.AreEqual("browser.exe", result.Browser.ExecutablePath);
            Assert.IsFalse(result.Browser.Sandbox);
            Assert.AreEqual(new Uri("http://proxy.example.com:3128"), image.Network.Proxy!.Server);
            CollectionAssert.AreEqual(new[] { "*.example.com" }, image.Network.Proxy.BypassList.ToList());
            Assert.AreEqual("session", image.Network.Cookies.Single().Name);
            Assert.AreEqual(Path.GetFullPath("cookies.txt"), result.CookieJar);
            Assert.IsTrue(image.Network.IgnoreCertificateErrors);
        }

        /// <summary>
        /// --bypass-proxy-for without --proxy is an error, as for the pdf command
        /// </summary>
        [TestMethod]
        public void CreateSettings_BypassWithoutProxy_ThrowsCommandLineException()
        {
            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(
                () => BuildSettings("image", "--bypass-proxy-for", "example.com", INPUTFILE, OUTPUTFILE));

            // Assert
            Assert.AreEqual(CliMessages.ProxyBypassWithoutProxy, exception.Message);
        }

        /// <summary>
        /// The cookies of the file come before those of --cookie also for the image
        /// </summary>
        [TestMethod]
        public void ReadCookieJar_ImageSettings_AddsCookiesBeforeCommandLine()
        {
            using (var folder = new TemporaryFolder())
            {
                // Arrange
                var path = folder.GetFilePath("cookies.txt");
                CookieFile.Write(path, new[] { new Cookie("first", "1", "/", "example.com") });
                var settings = BuildSettings("image", "--cookie-jar", path, "--cookie", "session", "abc", INPUTFILE, OUTPUTFILE);

                // Act
                ConversionCommand.ReadCookieJar(settings);

                // Assert
                CollectionAssert.AreEqual(new[] { "first", "session" }, settings.Image.Network.Cookies.Select(cookie => cookie.Name).ToList());
            }
        }

        #endregion

        #region Input

        /// <summary>
        /// A URL is the origin of the image
        /// </summary>
        [TestMethod]
        public void CreateSettings_UrlInput_CreatesUrlSource()
        {
            // Act
            var source = BuildSettings("image", "https://example.com/page", OUTPUTFILE).Image.Source;

            // Assert
            Assert.AreEqual(HtmlSourceKind.Url, source.Kind);
            Assert.AreEqual(new Uri("https://example.com/page"), source.Url);
        }

        /// <summary>
        /// --encoding is not accepted with a URL
        /// </summary>
        [TestMethod]
        public void CreateSettings_UrlWithEncoding_ThrowsCommandLineException()
        {
            // Act and assert
            Assert.ThrowsExactly<CommandLineException>(
                () => BuildSettings("image", "--encoding", "utf-8", "https://example.com/page", OUTPUTFILE));
        }

        /// <summary>
        /// The standard input is read with the encoding of --encoding, written also after the input, and can go with the
        /// standard output
        /// </summary>
        [TestMethod]
        public void CreateSettings_StandardInputWithEncoding_DecodesText()
        {
            // Arrange
            var input = Encoding.GetEncoding("iso-8859-1").GetBytes(ACCENTEDHTML);

            // Act
            var result = BuildSettings(input, "image", "-", "--encoding", "iso-8859-1", "-");

            // Assert
            Assert.AreEqual(HtmlSourceKind.Html, result.Image.Source.Kind);
            Assert.AreEqual(ACCENTEDHTML, result.Image.Source.Html);
            Assert.AreEqual(ImageFormat.Png, result.Image.Format);
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Builds the settings of a command line with an empty standard input
        /// </summary>
        /// <param name="args">Command line arguments</param>
        /// <returns>Settings of the image command</returns>
        private static ImageCommandSettings BuildSettings(params string[] args)
            => BuildSettings(Array.Empty<byte>(), args);

        /// <summary>
        /// Builds the settings of a command line with the given standard input
        /// </summary>
        /// <param name="input">Bytes of the standard input</param>
        /// <param name="args">Command line arguments</param>
        /// <returns>Settings of the image command</returns>
        private static ImageCommandSettings BuildSettings(byte[] input, params string[] args)
        {
            ImageCommandSettings result;

            using (var stream = new MemoryStream(input))
            {
                result = ImageCommand.CreateSettings(CommandLineParser.Parse(args), stream);
            }

            return result;
        }

        #endregion

        #endregion
    }
}
