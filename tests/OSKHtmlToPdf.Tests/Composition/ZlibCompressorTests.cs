using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using OSKHtmlToPdf.Composition;
using OSKHtmlToPdf.Tests.TestSupport;
using PdfSharp.Pdf;

namespace OSKHtmlToPdf.Tests.Composition
{
    /// <summary>
    /// Tests of the zlib compression of the PDF streams: header, Adler-32 checksum, round trip with DeflateStream and choice
    /// of the streams to compress
    /// </summary>
    [TestClass]
    public class ZlibCompressorTests
    {
        #region Constants

        /// <summary>
        /// Length of the zlib header
        /// </summary>
        private const int HEADERLENGTH = 2;

        /// <summary>
        /// Length of the Adler-32 checksum at the end of the zlib data
        /// </summary>
        private const int CHECKSUMLENGTH = 4;

        /// <summary>
        /// Modulus of the Adler-32 checksum
        /// </summary>
        private const uint ADLERMODULUS = 65521;

        #endregion

        #region Methods

        #region Compression

        /// <summary>
        /// The data start with the zlib header of the deflate method, whose value is a multiple of 31 as required by RFC 1950
        /// </summary>
        [TestMethod]
        public void Compress_Data_StartsWithValidZlibHeader()
        {
            // Act
            var result = ZlibCompressor.Compress(Encoding.ASCII.GetBytes("BT /F1 24 Tf (TEXT) Tj ET"));

            // Assert
            Assert.AreEqual(0x78, result[0]);
            Assert.AreEqual(0, ((result[0] << 8) | result[1]) % 31);
            Assert.AreEqual(0, result[1] & 0x20, "The header must not declare a preset dictionary");
        }

        /// <summary>
        /// The data end with the Adler-32 of the uncompressed data in big-endian order
        /// </summary>
        [TestMethod]
        public void Compress_Data_EndsWithBigEndianAdler32()
        {
            // Arrange
            var data = CreateData(10000);

            // Act
            var result = ZlibCompressor.Compress(data);

            // Assert
            var expected = ComputeAdler32ByteByByte(data);
            var actual   = ((uint)result[result.Length - 4] << 24) | ((uint)result[result.Length - 3] << 16)
                | ((uint)result[result.Length - 2] << 8) | result[result.Length - 1];
            Assert.AreEqual(expected, actual);
        }

        /// <summary>
        /// The deflate data between header and checksum decompress to the original data, also when empty
        /// </summary>
        [TestMethod]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(100000)]
        public void Compress_Data_DecompressesToOriginal(int length)
        {
            // Arrange
            var data = CreateData(length);

            // Act
            var result = ZlibCompressor.Compress(data);

            // Assert
            CollectionAssert.AreEqual(data, Decompress(result));
        }

        #endregion

        #region Checksum

        /// <summary>
        /// The checksum of known texts matches the value of the specification and of the reference implementations
        /// </summary>
        [TestMethod]
        [DataRow("", 0x00000001u)]
        [DataRow("a", 0x00620062u)]
        [DataRow("Wikipedia", 0x11E60398u)]
        public void ComputeAdler32_KnownText_ReturnsKnownValue(string text, uint expected)
        {
            // Act
            var result = ZlibCompressor.ComputeAdler32(Encoding.ASCII.GetBytes(text));

            // Assert
            Assert.AreEqual(expected, result);
        }

        /// <summary>
        /// The checksum computed by blocks matches the one reduced at every byte, also beyond the size of a block and with
        /// bytes that make the sums grow faster
        /// </summary>
        [TestMethod]
        [DataRow(5551, (byte)0)]
        [DataRow(5552, (byte)255)]
        [DataRow(5553, (byte)255)]
        [DataRow(200000, (byte)0)]
        [DataRow(200000, (byte)255)]
        public void ComputeAdler32_LongData_MatchesByteByByteComputation(int length, byte fill)
        {
            // Arrange: data generated, or all the bytes at the given value (worst case for the overflow)
            var data = fill == 0 ? CreateData(length) : Enumerable.Repeat(fill, length).ToArray();

            // Act
            var result = ZlibCompressor.ComputeAdler32(data);

            // Assert
            Assert.AreEqual(ComputeAdler32ByteByByte(data), result);
        }

        #endregion

        #region Streams of a document

        /// <summary>
        /// The unfiltered streams get the Flate filter and their data compressed; the filtered streams stay unchanged
        /// </summary>
        [TestMethod]
        public void CompressStreams_MixedStreams_CompressesOnlyUnfilteredStreams()
        {
            // Arrange: the second page has a stream already compressed by another producer
            using (var document = SyntheticPdf.CreateDocument(null, "FIRST", "SECOND"))
            {
                var streams       = SyntheticPdf.GetContentStreams(document);
                var original      = streams[0].Stream.Value;
                var precompressed = ZlibCompressor.Compress(streams[1].Stream.Value);
                streams[1].Stream.Value = precompressed;
                streams[1].Elements[SyntheticPdf.FILTERKEY] = new PdfName(SyntheticPdf.FLATEDECODE);

                // Act
                var result = ZlibCompressor.CompressStreams(document);

                // Assert
                Assert.AreEqual(1, result);
                Assert.AreEqual(SyntheticPdf.FLATEDECODE, streams[0].Elements.GetName(SyntheticPdf.FILTERKEY));
                CollectionAssert.AreEqual(original, Decompress(streams[0].Stream.Value));
                CollectionAssert.AreEqual(precompressed, streams[1].Stream.Value);
            }
        }

        /// <summary>
        /// The parameters of a missing filter are removed, so they do not apply to the new Flate filter
        /// </summary>
        [TestMethod]
        public void CompressStreams_UnfilteredStreamWithDecodeParameters_RemovesParameters()
        {
            // Arrange
            using (var document = SyntheticPdf.CreateDocument(null, "TOKEN"))
            {
                var stream = SyntheticPdf.GetContentStreams(document)[0];
                stream.Elements["/DecodeParms"] = new PdfDictionary(document);

                // Act
                ZlibCompressor.CompressStreams(document);

                // Assert
                Assert.IsFalse(stream.Elements.ContainsKey("/DecodeParms"));
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Creates compressible data that are not trivial: repeated text with a varying counter
        /// </summary>
        /// <param name="length">Length of the data</param>
        /// <returns>Data</returns>
        private static byte[] CreateData(int length)
        {
            var result = new byte[length];

            for (var index = 0; index < length; index++)
            {
                result[index] = (byte)("0 0 m 100 100 l S "[index % 18] + index / 1000 % 3);
            }

            return result;
        }

        /// <summary>
        /// Adler-32 computed independently from the implementation under test, reducing the sums at every byte
        /// </summary>
        /// <param name="data">Data</param>
        /// <returns>Checksum</returns>
        private static uint ComputeAdler32ByteByByte(byte[] data)
        {
            uint first  = 1;
            uint second = 0;

            foreach (var value in data)
            {
                first  = (first + value) % ADLERMODULUS;
                second = (second + first) % ADLERMODULUS;
            }

            return (second << 16) | first;
        }

        /// <summary>
        /// Decompresses zlib data with DeflateStream, skipping header and checksum
        /// </summary>
        /// <param name="zlibData">zlib data</param>
        /// <returns>Uncompressed data</returns>
        private static byte[] Decompress(byte[] zlibData)
        {
            byte[] result;

            using (var input = new MemoryStream(zlibData, HEADERLENGTH, zlibData.Length - HEADERLENGTH - CHECKSUMLENGTH, false))
            using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                deflate.CopyTo(output);
                result = output.ToArray();
            }

            return result;
        }

        #endregion

        #endregion
    }
}
