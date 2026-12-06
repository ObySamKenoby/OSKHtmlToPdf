using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PdfSharp.Pdf;

namespace OSKHtmlToPdf.Composition
{
    /// <summary>
    /// Compresses the PDF streams in the complete zlib format of the Flate filter (RFC 1950): header, deflate data and Adler-32
    /// checksum of the uncompressed data
    /// </summary>
    /// <remarks>
    /// The Flate encoder of PDFsharp 6.2.4 omits the Adler-32 checksum: viewers read the data, but qpdf warns on every stream
    /// and a strict validator could reject the file. The composition therefore disables the compression of PDFsharp and
    /// compresses the streams with <see cref="DeflateStream"/>, adding header and checksum.
    /// </remarks>
    internal static class ZlibCompressor
    {
        #region Constants

        /// <summary>
        /// First byte of the zlib header: deflate method with a 32 KB window
        /// </summary>
        internal const byte HEADERMETHOD = 0x78;

        /// <summary>
        /// Second byte of the zlib header: default compression level, no preset dictionary, check bits that make the header a
        /// multiple of 31
        /// </summary>
        internal const byte HEADERFLAGS = 0x9C;

        /// <summary>
        /// Modulus of the Adler-32 checksum, the largest prime smaller than 65536
        /// </summary>
        private const uint ADLERMODULUS = 65521;

        /// <summary>
        /// Maximum number of bytes added before reducing the sums modulo <see cref="ADLERMODULUS"/> without overflowing a
        /// 32-bit integer (value given by RFC 1950)
        /// </summary>
        private const int ADLERBLOCKSIZE = 5552;

        /// <summary>
        /// Key of the filter of a PDF stream
        /// </summary>
        private const string FILTERKEY = "/Filter";

        /// <summary>
        /// Key of the parameters of the filter of a PDF stream
        /// </summary>
        private const string DECODEPARMSKEY = "/DecodeParms";

        /// <summary>
        /// Name of the Flate filter
        /// </summary>
        private const string FLATEDECODE = "/FlateDecode";

        #endregion

        #region Methods

        /// <summary>
        /// Compresses with the Flate filter every stream of the document that has no filter and is not empty; the streams
        /// already filtered (e.g. the ones written by Chromium) stay unchanged
        /// </summary>
        /// <param name="document">Document to compress before saving</param>
        /// <returns>Number of streams compressed</returns>
        public static int CompressStreams(PdfDocument document)
        {
            var result = 0;

            // ToList: the objects are changed while iterating
            var dictionaries = document.Internals.GetAllObjects().OfType<PdfDictionary>().ToList();

            foreach (var dictionary in dictionaries)
            {
                var stream = dictionary.Stream;

                if (stream != null && !dictionary.Elements.ContainsKey(FILTERKEY) && stream.Value.Length > 0)
                {
                    stream.Value = Compress(stream.Value);
                    dictionary.Elements[FILTERKEY] = new PdfName(FLATEDECODE);

                    // Parameters of a missing filter have no meaning, and would apply to the new Flate filter
                    dictionary.Elements.Remove(DECODEPARMSKEY);
                    result++;
                }
            }

            return result;
        }

        /// <summary>
        /// Compresses data in the zlib format
        /// </summary>
        /// <param name="data">Uncompressed data</param>
        /// <returns>zlib header, deflate data and Adler-32 checksum in big-endian order</returns>
        public static byte[] Compress(byte[] data)
        {
            byte[] result;

            using (var output = new MemoryStream())
            {
                output.WriteByte(HEADERMETHOD);
                output.WriteByte(HEADERFLAGS);

                using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, true))
                {
                    deflate.Write(data, 0, data.Length);
                }

                var checksum = ComputeAdler32(data);

                output.WriteByte((byte)(checksum >> 24));
                output.WriteByte((byte)(checksum >> 16));
                output.WriteByte((byte)(checksum >> 8));
                output.WriteByte((byte)checksum);

                result = output.ToArray();
            }

            return result;
        }

        /// <summary>
        /// Computes the Adler-32 checksum of the data (RFC 1950, section 8.2)
        /// </summary>
        /// <param name="data">Data</param>
        /// <returns>Checksum: second sum in the high 16 bits, first sum in the low 16 bits</returns>
        public static uint ComputeAdler32(byte[] data)
        {
            uint first  = 1;
            uint second = 0;
            var  index  = 0;

            // The sums are reduced once per block instead of once per byte
            while (index < data.Length)
            {
                var blockEnd = index + Math.Min(ADLERBLOCKSIZE, data.Length - index);

                for (; index < blockEnd; index++)
                {
                    first  += data[index];
                    second += first;
                }

                first  %= ADLERMODULUS;
                second %= ADLERMODULUS;
            }

            return (second << 16) | first;
        }

        #endregion
    }
}
