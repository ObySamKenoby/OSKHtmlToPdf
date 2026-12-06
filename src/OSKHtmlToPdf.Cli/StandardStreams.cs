using System.IO;

namespace OSKHtmlToPdf.Cli
{
    /// <summary>
    /// Standard streams of the program, passed as parameters so that the tests run the program in their own process
    /// </summary>
    /// <remarks>
    /// The standard output has two views: the binary stream for the PDF and the text writer for the help, the version and the
    /// path written by install-browser. The text writer uses the encoding of the console, so the accented letters of the
    /// messages are shown correctly; a command uses only one of the two views.
    /// </remarks>
    internal sealed class StandardStreams
    {
        #region Properties

        /// <summary>
        /// Standard input, read as bytes
        /// </summary>
        public Stream     Input        { get; }
        /// <summary>
        /// Standard output as bytes, for the PDF
        /// </summary>
        public Stream     Output       { get; }
        /// <summary>
        /// Standard output as text
        /// </summary>
        public TextWriter OutputWriter { get; }
        /// <summary>
        /// Standard error, for the messages
        /// </summary>
        public TextWriter Error        { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the set of the standard streams
        /// </summary>
        /// <param name="input">Standard input, read as bytes</param>
        /// <param name="output">Standard output as bytes</param>
        /// <param name="outputWriter">Standard output as text</param>
        /// <param name="error">Standard error</param>
        public StandardStreams(Stream input, Stream output, TextWriter outputWriter, TextWriter error)
        {
            Input        = input;
            Output       = output;
            OutputWriter = outputWriter;
            Error        = error;
        }

        #endregion
    }
}
