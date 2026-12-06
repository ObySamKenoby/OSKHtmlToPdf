using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Tests of the reading of the images of the tests: headers of PNG, JPEG and WebP on synthetic data (unit), size and pixels
    /// of images encoded by the browser (integration)
    /// </summary>
    [TestClass]
    public class ImageProbeTests
    {
        #region Constants

        /// <summary>
        /// Size of the synthetic headers and of the images encoded by the browser
        /// </summary>
        private const int IMAGEWIDTH  = 40;
        private const int IMAGEHEIGHT = 30;

        /// <summary>
        /// Maximum difference of each component for the lossy formats
        /// </summary>
        private const int LOSSYTOLERANCE = 24;

        /// <summary>
        /// Script that draws in a canvas of 40 × 30 pixels three colored quadrants (red top left, blue top right, green bottom
        /// left) and leaves the bottom right quadrant transparent, and returns the image encoded in the given MIME type in base64
        /// </summary>
        private const string ENCODESCRIPT =
            "(type) => {"
            + " const canvas = document.createElement('canvas');"
            + " canvas.width = 40;"
            + " canvas.height = 30;"
            + " const context = canvas.getContext('2d');"
            + " context.fillStyle = 'rgb(255, 0, 0)';"
            + " context.fillRect(0, 0, 20, 15);"
            + " context.fillStyle = 'rgb(0, 0, 255)';"
            + " context.fillRect(20, 0, 20, 15);"
            + " context.fillStyle = 'rgb(0, 128, 0)';"
            + " context.fillRect(0, 15, 20, 15);"
            + " return canvas.toDataURL(type, 0.9).split(',')[1];"
            + " }";

        #endregion

        #region Methods

        #region Headers

        /// <summary>
        /// The size of a PNG image is read from the chunk IHDR
        /// </summary>
        [TestMethod]
        public void ReadHeader_Png_ReturnsFormatAndSize()
        {
            // Arrange
            var data = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 }
                .Concat(Ascii("IHDR")).Concat(BigEndian(IMAGEWIDTH, 4)).Concat(BigEndian(IMAGEHEIGHT, 4))
                .Concat(new byte[] { 8, 6, 0, 0, 0 })
                .ToArray();

            // Act
            var header = ImageProbe.ReadHeader(data);

            // Assert
            AssertHeader(header, ImageFormat.Png);
        }

        /// <summary>
        /// The size of a JPEG image is read from the segment "start of frame", after the other segments
        /// </summary>
        [TestMethod]
        [DataRow((byte)0xC0)]
        [DataRow((byte)0xC2)]
        public void ReadHeader_Jpeg_ReturnsFormatAndSize(byte frameMarker)
        {
            // Arrange: start of the image, application segment JFIF of 16 bytes, Huffman table of 4 bytes, start of frame
            var data = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 16 }.Concat(new byte[14])
                .Concat(new byte[] { 0xFF, 0xC4, 0, 4, 0, 0 })
                .Concat(new byte[] { 0xFF, frameMarker, 0, 17, 8 })
                .Concat(BigEndian(IMAGEHEIGHT, 2)).Concat(BigEndian(IMAGEWIDTH, 2))
                .Concat(new byte[10])
                .ToArray();

            // Act
            var header = ImageProbe.ReadHeader(data);

            // Assert
            AssertHeader(header, ImageFormat.Jpeg);
        }

        /// <summary>
        /// The size of a WebP image is read from its first chunk: lossy, lossless or extended
        /// </summary>
        [TestMethod]
        [DataRow("VP8 ")]
        [DataRow("VP8L")]
        [DataRow("VP8X")]
        public void ReadHeader_WebP_ReturnsFormatAndSize(string chunk)
        {
            // Arrange
            IEnumerable<byte> chunkData;

            switch (chunk)
            {
                case "VP8 ":
                    // Frame tag, start code, width and height of 14 bits
                    chunkData = new byte[] { 0, 0, 0, 0x9D, 0x01, 0x2A }
                        .Concat(LittleEndian(IMAGEWIDTH, 2)).Concat(LittleEndian(IMAGEHEIGHT, 2));
                    break;
                case "VP8L":
                    // Signature, then width - 1 and height - 1 in 14 bits each
                    chunkData = new byte[] { 0x2F }
                        .Concat(LittleEndian((IMAGEWIDTH - 1) | ((IMAGEHEIGHT - 1) << 14), 4));
                    break;
                default:
                    // Flags, then width - 1 and height - 1 of the canvas in 24 bits each
                    chunkData = new byte[4].Concat(LittleEndian(IMAGEWIDTH - 1, 3)).Concat(LittleEndian(IMAGEHEIGHT - 1, 3));
                    break;
            }

            var data = Ascii("RIFF").Concat(new byte[4]).Concat(Ascii("WEBP")).Concat(Ascii(chunk)).Concat(new byte[4])
                .Concat(chunkData).Concat(new byte[4])
                .ToArray();

            // Act
            var header = ImageProbe.ReadHeader(data);

            // Assert
            AssertHeader(header, ImageFormat.WebP);
        }

        /// <summary>
        /// Data that is not a PNG, JPEG or WebP image gives no header
        /// </summary>
        [TestMethod]
        [DataRow("")]
        [DataRow("%PDF-1.7 not an image at all")]
        [DataRow("RIFF\0\0\0\0WAVEfmt \0\0\0\0\0\0\0\0")]
        [DataRow("GIF89a\0\0\0\0\0\0\0\0\0\0\0\0\0\0")]
        public void ReadHeader_NotAnImage_ReturnsNull(string text)
        {
            // Act
            var header = ImageProbe.ReadHeader(Ascii(text).ToArray());

            // Assert
            Assert.IsNull(header);
        }

        #endregion

        #region Pixels

        /// <summary>
        /// The images encoded by the browser in the three formats are recognized with their size, and their pixels are read
        /// with the colors drawn, exact for PNG and within a tolerance for the lossy formats; the transparent quadrant has alpha
        /// 0 in the formats with alpha channel
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(2)]
        public async Task ReadPixelsAsync_ImageEncodedByBrowser_ReturnsDrawnColors(int formatId)
        {
            // Arrange
            var format    = ImageFormat.FromId(formatId);
            var data      = await EncodeAsync(format);
            var tolerance = format.SupportsQuality ? LOSSYTOLERANCE : 0;

            // Act
            var header = ImageProbe.ReadHeader(data);
            var pixels = await ImageProbe.ReadPixelsAsync(data, (10, 7), (30, 7), (10, 22), (30, 22));

            // Assert
            AssertHeader(header, format);
            AssertPixel(new ImagePixel(255, 0, 0), pixels[0], tolerance);
            AssertPixel(new ImagePixel(0, 0, 255), pixels[1], tolerance);
            AssertPixel(new ImagePixel(0, 128, 0), pixels[2], tolerance);

            if (format.SupportsTransparency)
            {
                Assert.AreEqual(0, pixels[3].Alpha);
            }
        }

        /// <summary>
        /// Data that is not an image is rejected before using the browser
        /// </summary>
        [TestMethod]
        public async Task ReadPixelsAsync_NotAnImage_ThrowsArgumentException()
        {
            // Act and assert
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => ImageProbe.ReadPixelsAsync(new byte[16], (0, 0)));
        }

        #endregion

        #region Support

        /// <summary>
        /// Encodes the test image in a format with a canvas of the test browser
        /// </summary>
        /// <param name="format">Format of the image</param>
        /// <returns>Bytes of the image</returns>
        private static async Task<byte[]> EncodeAsync(ImageFormat format)
        {
            var    context = await TestBrowser.GetHost().CreateContextAsync();
            string base64;

            try
            {
                var page = await context.NewPageAsync();
                base64 = await page.EvaluateFunctionAsync<string>(ENCODESCRIPT, format.MimeType);
            }
            finally
            {
                await context.CloseAsync();
            }

            return Convert.FromBase64String(base64);
        }

        /// <summary>
        /// Checks format and size of a header against the size of the test images
        /// </summary>
        /// <param name="header">Header read</param>
        /// <param name="format">Expected format</param>
        private static void AssertHeader((ImageFormat Format, int Width, int Height)? header, ImageFormat format)
        {
            Assert.IsNotNull(header);
            Assert.AreSame(format, header.Value.Format);
            Assert.AreEqual(IMAGEWIDTH, header.Value.Width);
            Assert.AreEqual(IMAGEHEIGHT, header.Value.Height);
        }

        /// <summary>
        /// Checks the color of a pixel
        /// </summary>
        /// <param name="expected">Expected color</param>
        /// <param name="actual">Color read</param>
        /// <param name="tolerance">Maximum difference of each component</param>
        private static void AssertPixel(ImagePixel expected, ImagePixel actual, int tolerance)
            => Assert.IsTrue(actual.IsCloseTo(expected, tolerance), "Expected " + expected + ", read " + actual);

        /// <summary>
        /// Gets the bytes of an ASCII text
        /// </summary>
        /// <param name="text">Text</param>
        /// <returns>Bytes of the text</returns>
        private static IEnumerable<byte> Ascii(string text)
            => Encoding.ASCII.GetBytes(text);

        /// <summary>
        /// Writes an integer in big endian order
        /// </summary>
        /// <param name="value">Value</param>
        /// <param name="length">Number of bytes</param>
        /// <returns>Bytes of the value</returns>
        private static IEnumerable<byte> BigEndian(int value, int length)
            => Enumerable.Range(0, length).Select(index => (byte)(value >> (8 * (length - 1 - index))));

        /// <summary>
        /// Writes an integer in little endian order
        /// </summary>
        /// <param name="value">Value</param>
        /// <param name="length">Number of bytes</param>
        /// <returns>Bytes of the value</returns>
        private static IEnumerable<byte> LittleEndian(int value, int length)
            => Enumerable.Range(0, length).Select(index => (byte)(value >> (8 * index)));

        #endregion

        #endregion
    }
}
