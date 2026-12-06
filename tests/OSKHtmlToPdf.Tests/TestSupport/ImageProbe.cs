using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OSKHtmlToPdf.Options;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Reading of the images produced by the conversion, without external libraries: format and size from the headers of PNG,
    /// JPEG and WebP, pixels decoded by the test browser
    /// </summary>
    /// <remarks>
    /// The pixels are read by loading the image in a tab and drawing it in a <c>canvas</c>, which decodes the three formats;
    /// the colors of JPEG and WebP must be compared with a tolerance (<see cref="ImagePixel.IsCloseTo"/>).
    /// </remarks>
    internal static class ImageProbe
    {
        #region Constants

        /// <summary>
        /// Type of the first chunk of a PNG file, with width and height
        /// </summary>
        private const string PNGHEADERCHUNK = "IHDR";

        /// <summary>
        /// Offsets in a PNG file of the type of the first chunk, of the width and of the height (big endian, 4 bytes)
        /// </summary>
        private const int PNGCHUNKTYPEOFFSET = 12;
        private const int PNGWIDTHOFFSET     = 16;
        private const int PNGHEIGHTOFFSET    = 20;

        /// <summary>
        /// Prefix of the markers of JPEG, and markers of the start of the image and of the end of the image
        /// </summary>
        private const byte JPEGMARKERPREFIX = 0xFF;
        private const byte JPEGSTARTOFIMAGE = 0xD8;
        private const byte JPEGENDOFIMAGE   = 0xD9;

        /// <summary>
        /// Range of the markers of JPEG "start of frame" (SOF0-SOF15), with height and width
        /// </summary>
        private const byte JPEGFIRSTFRAME = 0xC0;
        private const byte JPEGLASTFRAME  = 0xCF;

        /// <summary>
        /// Markers of JPEG in the range of the frames that are not frames: Huffman tables (DHT), JPG extension and arithmetic
        /// coding conditioning (DAC)
        /// </summary>
        private const byte JPEGHUFFMANTABLE    = 0xC4;
        private const byte JPEGEXTENSION       = 0xC8;
        private const byte JPEGARITHMETICTABLE = 0xCC;

        /// <summary>
        /// Offsets in a segment "start of frame" of JPEG, from its marker, of the height and of the width (big endian, 2 bytes)
        /// </summary>
        private const int JPEGFRAMEHEIGHTOFFSET = 5;
        private const int JPEGFRAMEWIDTHOFFSET  = 7;

        /// <summary>
        /// Identifiers of the container RIFF and of the WebP format, and offsets of the type of the first chunk and of its data
        /// </summary>
        private const string RIFFIDENTIFIER   = "RIFF";
        private const string WEBPIDENTIFIER   = "WEBP";
        private const int    WEBPFORMATOFFSET = 8;
        private const int    WEBPCHUNKOFFSET  = 12;
        private const int    WEBPDATAOFFSET   = 20;

        /// <summary>
        /// Types of the first chunk of WebP: lossy (VP8), lossless (VP8L) and extended (VP8X)
        /// </summary>
        private const string WEBPLOSSYCHUNK    = "VP8 ";
        private const string WEBPLOSSLESSCHUNK = "VP8L";
        private const string WEBPEXTENDEDCHUNK = "VP8X";

        /// <summary>
        /// Lossy WebP: offset of width and height in the data of the chunk (little endian, 14 bits, after the frame tag of 3
        /// bytes and the start code of 3 bytes)
        /// </summary>
        private const int WEBPLOSSYSIZEOFFSET = 6;
        private const int WEBPLOSSYSIZEMASK   = 0x3FFF;

        /// <summary>
        /// Lossless WebP: offset of width and height in the data of the chunk (after the signature byte), 14 bits each minus 1
        /// </summary>
        private const int WEBPLOSSLESSSIZEOFFSET = 1;
        private const int WEBPLOSSLESSSIZEBITS   = 14;
        private const int WEBPLOSSLESSSIZEMASK   = 0x3FFF;

        /// <summary>
        /// Extended WebP: offsets of width and height of the canvas in the data of the chunk (little endian, 24 bits, minus 1)
        /// </summary>
        private const int WEBPEXTENDEDWIDTHOFFSET  = 4;
        private const int WEBPEXTENDEDHEIGHTOFFSET = 7;

        /// <summary>
        /// Script that decodes the image of a data URL, draws it in a canvas and returns the components of the given points
        /// </summary>
        private const string READPIXELSSCRIPT =
            "async (url, points) => {"
            + " const image = new Image();"
            + " image.src = url;"
            + " await image.decode();"
            + " const canvas = document.createElement('canvas');"
            + " canvas.width = image.naturalWidth;"
            + " canvas.height = image.naturalHeight;"
            + " const context = canvas.getContext('2d', { willReadFrequently: true });"
            + " context.drawImage(image, 0, 0);"
            + " return points.map(point => Array.from(context.getImageData(point[0], point[1], 1, 1).data));"
            + " }";

        #endregion

        #region Fields

        /// <summary>
        /// Signature at the start of a PNG file
        /// </summary>
        private static readonly byte[] _pngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        #endregion

        #region Methods

        /// <summary>
        /// Reads format and size of an image from its headers
        /// </summary>
        /// <param name="data">Bytes of the image</param>
        /// <returns>Format, width and height in pixels; null if the data is not a PNG, JPEG or WebP image</returns>
        public static (ImageFormat Format, int Width, int Height)? ReadHeader(byte[] data)
        {
            (ImageFormat Format, int Width, int Height)? result = null;

            if (data.Length > PNGHEIGHTOFFSET + 4 && data.Take(_pngSignature.Length).SequenceEqual(_pngSignature)
                && ReadAscii(data, PNGCHUNKTYPEOFFSET, PNGHEADERCHUNK.Length) == PNGHEADERCHUNK)
            {
                result = (ImageFormat.Png, ReadBigEndian(data, PNGWIDTHOFFSET, 4), ReadBigEndian(data, PNGHEIGHTOFFSET, 4));
            }
            else if (data.Length > 2 && data[0] == JPEGMARKERPREFIX && data[1] == JPEGSTARTOFIMAGE)
            {
                result = ReadJpegHeader(data);
            }
            else if (data.Length > WEBPDATAOFFSET && ReadAscii(data, 0, RIFFIDENTIFIER.Length) == RIFFIDENTIFIER
                     && ReadAscii(data, WEBPFORMATOFFSET, WEBPIDENTIFIER.Length) == WEBPIDENTIFIER)
            {
                result = ReadWebPHeader(data);
            }

            return result;
        }

        /// <summary>
        /// Reads the colors of some pixels of an image, decoded by the test browser
        /// </summary>
        /// <param name="data">Bytes of a PNG, JPEG or WebP image</param>
        /// <param name="points">Coordinates of the pixels, from the top left corner</param>
        /// <returns>Colors of the pixels, in the order of the points</returns>
        /// <exception cref="ArgumentException">The data is not a PNG, JPEG or WebP image</exception>
        /// <exception cref="AssertInconclusiveException">The test browser is not available</exception>
        public static async Task<IReadOnlyList<ImagePixel>> ReadPixelsAsync(byte[] data, params (int X, int Y)[] points)
        {
            var header  = ReadHeader(data) ?? throw new ArgumentException("The data is not a PNG, JPEG or WebP image.", nameof(data));
            var url     = "data:" + header.Format.MimeType + ";base64," + Convert.ToBase64String(data);
            var context = await TestBrowser.GetHost().CreateContextAsync();
            int[][] components;

            try
            {
                var page = await context.NewPageAsync();
                components = await page.EvaluateFunctionAsync<int[][]>(
                    READPIXELSSCRIPT, url, points.Select(point => new[] { point.X, point.Y }).ToArray());
            }
            finally
            {
                await context.CloseAsync();
            }

            return components.Select(pixel => new ImagePixel(pixel[0], pixel[1], pixel[2], pixel[3])).ToList();
        }

        /// <summary>
        /// Reads the size of a JPEG image from its first segment "start of frame"
        /// </summary>
        /// <param name="data">Bytes of the image, starting with the marker of the start of the image</param>
        /// <returns>Format, width and height; null if no frame is found</returns>
        private static (ImageFormat Format, int Width, int Height)? ReadJpegHeader(byte[] data)
        {
            (ImageFormat Format, int Width, int Height)? result = null;
            var position = 2;
            var ended    = false;

            // Segments: marker (prefix and code, with optional fill prefixes) followed by the length of the segment, which
            // includes the two bytes of the length itself
            while (result == null && !ended && position + JPEGFRAMEWIDTHOFFSET + 2 <= data.Length)
            {
                if (data[position] != JPEGMARKERPREFIX)
                {
                    ended = true;
                }
                else if (data[position + 1] == JPEGMARKERPREFIX)
                {
                    position++;
                }
                else
                {
                    var marker = data[position + 1];

                    if (marker >= JPEGFIRSTFRAME && marker <= JPEGLASTFRAME
                        && marker != JPEGHUFFMANTABLE && marker != JPEGEXTENSION && marker != JPEGARITHMETICTABLE)
                    {
                        result = (ImageFormat.Jpeg,
                                  ReadBigEndian(data, position + JPEGFRAMEWIDTHOFFSET, 2),
                                  ReadBigEndian(data, position + JPEGFRAMEHEIGHTOFFSET, 2));
                    }
                    else if (marker == JPEGENDOFIMAGE)
                    {
                        ended = true;
                    }
                    else
                    {
                        position += 2 + ReadBigEndian(data, position + 2, 2);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Reads the size of a WebP image from its first chunk: lossy, lossless or extended
        /// </summary>
        /// <param name="data">Bytes of the image, in a RIFF container of type WEBP</param>
        /// <returns>Format, width and height; null if the first chunk is not known or too short</returns>
        private static (ImageFormat Format, int Width, int Height)? ReadWebPHeader(byte[] data)
        {
            (ImageFormat Format, int Width, int Height)? result = null;
            var chunk = ReadAscii(data, WEBPCHUNKOFFSET, WEBPLOSSYCHUNK.Length);

            if (chunk == WEBPLOSSYCHUNK && data.Length >= WEBPDATAOFFSET + WEBPLOSSYSIZEOFFSET + 4)
            {
                var offset = WEBPDATAOFFSET + WEBPLOSSYSIZEOFFSET;
                result = (ImageFormat.WebP,
                          ReadLittleEndian(data, offset, 2) & WEBPLOSSYSIZEMASK,
                          ReadLittleEndian(data, offset + 2, 2) & WEBPLOSSYSIZEMASK);
            }
            else if (chunk == WEBPLOSSLESSCHUNK && data.Length >= WEBPDATAOFFSET + WEBPLOSSLESSSIZEOFFSET + 4)
            {
                var bits = ReadLittleEndian(data, WEBPDATAOFFSET + WEBPLOSSLESSSIZEOFFSET, 4);
                result = (ImageFormat.WebP,
                          (bits & WEBPLOSSLESSSIZEMASK) + 1,
                          ((bits >> WEBPLOSSLESSSIZEBITS) & WEBPLOSSLESSSIZEMASK) + 1);
            }
            else if (chunk == WEBPEXTENDEDCHUNK && data.Length >= WEBPDATAOFFSET + WEBPEXTENDEDHEIGHTOFFSET + 3)
            {
                result = (ImageFormat.WebP,
                          ReadLittleEndian(data, WEBPDATAOFFSET + WEBPEXTENDEDWIDTHOFFSET, 3) + 1,
                          ReadLittleEndian(data, WEBPDATAOFFSET + WEBPEXTENDEDHEIGHTOFFSET, 3) + 1);
            }

            return result;
        }

        /// <summary>
        /// Reads an unsigned integer in big endian order
        /// </summary>
        /// <param name="data">Bytes to read</param>
        /// <param name="offset">Position of the first byte</param>
        /// <param name="length">Number of bytes, at most 4</param>
        /// <returns>Value read</returns>
        private static int ReadBigEndian(byte[] data, int offset, int length)
        {
            var result = 0;

            for (var index = 0; index < length; index++)
            {
                result = (result << 8) | data[offset + index];
            }

            return result;
        }

        /// <summary>
        /// Reads an unsigned integer in little endian order
        /// </summary>
        /// <param name="data">Bytes to read</param>
        /// <param name="offset">Position of the first byte</param>
        /// <param name="length">Number of bytes, at most 4</param>
        /// <returns>Value read</returns>
        private static int ReadLittleEndian(byte[] data, int offset, int length)
        {
            var result = 0;

            for (var index = length - 1; index >= 0; index--)
            {
                result = (result << 8) | data[offset + index];
            }

            return result;
        }

        /// <summary>
        /// Reads an identifier of ASCII characters
        /// </summary>
        /// <param name="data">Bytes to read</param>
        /// <param name="offset">Position of the first character</param>
        /// <param name="length">Number of characters</param>
        /// <returns>Identifier read</returns>
        private static string ReadAscii(byte[] data, int offset, int length)
            => Encoding.ASCII.GetString(data, offset, length);

        #endregion
    }
}
