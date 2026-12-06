using System;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// Conversion of a pdf or image command whose options are read and validated, ready to run with a started browser: its
    /// own browser for a single conversion, the browser shared by the lines in the batch mode
    /// </summary>
    internal sealed class PreparedConversion
    {
        #region Properties

        /// <summary>
        /// Options of the browser, already validated, used to start the browser of the conversion
        /// </summary>
        public BrowserOptions                   Browser { get; }
        /// <summary>
        /// Runs the conversion with a started browser and writes its output and the files besides it; returns the exit code of
        /// a conversion whose result is written, the other errors are thrown
        /// </summary>
        public Func<BrowserHost, Task<ExitCode>> Convert { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the prepared conversion
        /// </summary>
        /// <param name="browser">Options of the browser, already validated</param>
        /// <param name="convert">Conversion with a started browser</param>
        public PreparedConversion(BrowserOptions browser, Func<BrowserHost, Task<ExitCode>> convert)
        {
            Browser = browser;
            Convert = convert;
        }

        #endregion
    }
}
