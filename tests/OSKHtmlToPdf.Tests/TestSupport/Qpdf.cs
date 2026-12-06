using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Structural check of the PDFs with qpdf, when it is in the path (Linux test container); elsewhere the tests that need it
    /// are inconclusive
    /// </summary>
    internal static class Qpdf
    {
        #region Constants

        /// <summary>
        /// Name of the qpdf executable, searched in the path
        /// </summary>
        private const string EXECUTABLE = "qpdf";

        /// <summary>
        /// Exit code of qpdf for a file without errors and without warnings
        /// </summary>
        public const int EXITCODESUCCESS = 0;

        /// <summary>
        /// Maximum duration of a check
        /// </summary>
        private const int TIMEOUTMILLISECONDS = 30000;

        #endregion

        #region Methods

        /// <summary>
        /// Runs qpdf --check on a PDF; the test is inconclusive if qpdf is not available
        /// </summary>
        /// <param name="pdf">Content of the PDF</param>
        /// <returns>Exit code of qpdf and its output (standard output and error)</returns>
        public static (int ExitCode, string Output) Check(byte[] pdf)
        {
            (int ExitCode, string Output) result = (-1, string.Empty);
            var path      = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
            var available = true;

            File.WriteAllBytes(path, pdf);

            try
            {
                result = Run("--check \"" + path + "\"");
            }
            catch (Win32Exception)
            {
                // The executable is not in the path
                available = false;
            }
            finally
            {
                File.Delete(path);
            }

            if (!available)
            {
                Assert.Inconclusive("qpdf is not available: the structural check of the PDF runs in the Linux test container");
            }

            return result;
        }

        /// <summary>
        /// Runs qpdf and waits for its end
        /// </summary>
        /// <param name="arguments">Command line arguments</param>
        /// <returns>Exit code and output</returns>
        /// <exception cref="Win32Exception">qpdf is not in the path</exception>
        private static (int ExitCode, string Output) Run(string arguments)
        {
            var startInfo = new ProcessStartInfo(EXECUTABLE, arguments)
            {
                UseShellExecute        = false,
                RedirectStandardOutput = true,
                RedirectStandardError  = true,
                CreateNoWindow         = true,
            };

            using (var process = Process.Start(startInfo)!)
            {
                var error  = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEnd();

                Assert.IsTrue(process.WaitForExit(TIMEOUTMILLISECONDS), "qpdf did not end");

                return (process.ExitCode, output + error.Result);
            }
        }

        #endregion
    }
}
