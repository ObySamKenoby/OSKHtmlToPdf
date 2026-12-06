using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using OSKHtmlToPdf.Browser;

namespace OSKHtmlToPdf.Cli.Tests.TestSupport
{
    /// <summary>
    /// Result of a run of the program in the process of the tests, with the standard streams captured in memory
    /// </summary>
    internal sealed class ProgramRun
    {
        #region Constants

        /// <summary>
        /// First bytes of every PDF file
        /// </summary>
        public const string PDFHEADER = "%PDF-";

        /// <summary>
        /// Type of the first chunk of a PNG image, with width and height, and its offsets
        /// </summary>
        private const string PNGHEADERCHUNK     = "IHDR";
        private const int    PNGCHUNKTYPEOFFSET = 12;
        private const int    PNGWIDTHOFFSET     = 16;
        private const int    PNGHEIGHTOFFSET    = 20;

        /// <summary>
        /// Message of the inconclusive tests when the test browser is missing
        /// </summary>
        private const string INSTALLHINT =
            "Test browser not available: install the pinned build with 'dotnet run --project src/OSKHtmlToPdf.Cli -f net10.0 -- "
            + "install-browser', or set the environment variable " + BrowserOptions.EXECUTABLEPATHVARIABLE + ".";

        #endregion

        #region Fields

        /// <summary>
        /// Signature at the start of every PNG image
        /// </summary>
        private static readonly byte[] _pngSignature;

        /// <summary>
        /// Marker at the start of every JPEG image (SOI, followed by the first marker)
        /// </summary>
        private static readonly byte[] _jpegStart;

        #endregion

        #region Properties

        /// <summary>
        /// Exit code of the program
        /// </summary>
        public ExitCode ExitCode   { get; }
        /// <summary>
        /// Bytes written on the standard output as binary stream (the PDF)
        /// </summary>
        public byte[]   Output     { get; }
        /// <summary>
        /// Text written on the standard output (help, version, path of the browser)
        /// </summary>
        public string   OutputText { get; }
        /// <summary>
        /// Text written on the standard error (messages)
        /// </summary>
        public string   Error      { get; }

        /// <summary>
        /// Tells whether the standard output received a PDF
        /// </summary>
        public bool OutputIsPdf => Output.Length > PDFHEADER.Length
                                   && Encoding.ASCII.GetString(Output, 0, PDFHEADER.Length) == PDFHEADER;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the signatures of the image formats
        /// </summary>
        static ProgramRun()
        {
            _pngSignature = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            _jpegStart    = new byte[] { 0xFF, 0xD8, 0xFF };
        }

        /// <summary>
        /// Creates the result of a run
        /// </summary>
        /// <param name="exitCode">Exit code</param>
        /// <param name="output">Bytes of the standard output</param>
        /// <param name="outputText">Text of the standard output</param>
        /// <param name="error">Text of the standard error</param>
        private ProgramRun(ExitCode exitCode, byte[] output, string outputText, string error)
        {
            ExitCode   = exitCode;
            Output     = output;
            OutputText = outputText;
            Error      = error;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Runs the program with an empty standard input
        /// </summary>
        /// <param name="args">Command line arguments</param>
        /// <returns>Result of the run</returns>
        public static ProgramRun Run(params string[] args)
            => Run(Array.Empty<byte>(), CancellationToken.None, args);

        /// <summary>
        /// Runs the program with the given standard input and cancellation
        /// </summary>
        /// <param name="input">Bytes of the standard input</param>
        /// <param name="cancellationToken">Token passed to the program, as Ctrl+C</param>
        /// <param name="args">Command line arguments</param>
        /// <returns>Result of the run</returns>
        public static ProgramRun Run(byte[] input, CancellationToken cancellationToken, params string[] args)
        {
            ProgramRun result;

            using (var inputStream = new MemoryStream(input))
            {
                result = Run(inputStream, cancellationToken, args);
            }

            return result;
        }

        /// <summary>
        /// Runs the program with the given standard input stream and cancellation
        /// </summary>
        /// <param name="inputStream">Standard input, read by the program; it is not closed</param>
        /// <param name="cancellationToken">Token passed to the program, as Ctrl+C</param>
        /// <param name="args">Command line arguments</param>
        /// <returns>Result of the run</returns>
        public static ProgramRun Run(Stream inputStream, CancellationToken cancellationToken, params string[] args)
        {
            ProgramRun result;

            using (var outputStream = new MemoryStream())
            using (var outputWriter = new StringWriter())
            using (var errorWriter = new StringWriter())
            {
                var streams  = new StandardStreams(inputStream, outputStream, outputWriter, errorWriter);
                var exitCode = Program.RunAsync(args, streams, cancellationToken).GetAwaiter().GetResult();

                result = new ProgramRun(exitCode, outputStream.ToArray(), outputWriter.ToString(), errorWriter.ToString());
            }

            return result;
        }

        /// <summary>
        /// Reads the size of a PNG image from its header (chunk IHDR, after the signature)
        /// </summary>
        /// <param name="data">Bytes of the image</param>
        /// <returns>Width and height in pixels; null if the data are not a PNG image</returns>
        public static (int Width, int Height)? ReadPngSize(byte[] data)
        {
            (int Width, int Height)? result = null;

            if (data.Length >= PNGHEIGHTOFFSET + sizeof(int)
                && data.Take(_pngSignature.Length).SequenceEqual(_pngSignature)
                && Encoding.ASCII.GetString(data, PNGCHUNKTYPEOFFSET, PNGHEADERCHUNK.Length) == PNGHEADERCHUNK)
            {
                result = (ReadBigEndian(data, PNGWIDTHOFFSET), ReadBigEndian(data, PNGHEIGHTOFFSET));
            }

            return result;
        }

        /// <summary>
        /// Tells whether the data start with the marker of the start of a JPEG image
        /// </summary>
        /// <param name="data">Bytes of the image</param>
        /// <returns>True for a JPEG image</returns>
        public static bool IsJpeg(byte[] data)
            => data.Take(_jpegStart.Length).SequenceEqual(_jpegStart);

        /// <summary>
        /// Reads an integer of 4 bytes in big endian order
        /// </summary>
        /// <param name="data">Bytes to read</param>
        /// <param name="offset">Position of the first byte</param>
        /// <returns>Integer read</returns>
        private static int ReadBigEndian(byte[] data, int offset)
            => (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];

        /// <summary>
        /// Gets the browser of the tests of integration: the environment variable OSKHTMLTOPDF_BROWSER or the pinned build in
        /// the cache, never the installed browsers, so the results are reproducible
        /// </summary>
        /// <returns>Path of the executable, to pass with --browser</returns>
        /// <exception cref="AssertInconclusiveException">The test browser is not available</exception>
        public static string GetTestBrowser()
        {
            var result = Environment.GetEnvironmentVariable(BrowserOptions.EXECUTABLEPATHVARIABLE);

            if (string.IsNullOrEmpty(result))
            {
                result = BrowserInstaller.GetInstalledPath();
            }

            if (string.IsNullOrEmpty(result))
            {
                Assert.Inconclusive(INSTALLHINT);
            }

            return result!;
        }

        #endregion
    }
}
