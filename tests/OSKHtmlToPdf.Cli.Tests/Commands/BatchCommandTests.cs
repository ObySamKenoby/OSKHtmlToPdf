using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Cli.CommandLine;
using OSKHtmlToPdf.Cli.Commands;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Cli.Tests.TestSupport;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;
using PdfSharp.Pdf.IO;

namespace OSKHtmlToPdf.Cli.Tests.Commands
{
    /// <summary>
    /// Tests of the batch mode (--read-args-from-stdin): checks of the command line and of the lines, and, with the browser,
    /// batches of the pdf and image commands run in the process, with failed lines, cancellation, cookie file shared by the
    /// lines and browser terminated during the batch
    /// </summary>
    [TestClass]
    public class BatchCommandTests
    {
        #region Constants

        private const string ENGLISH = "en";

        private const string BATCHOPTION = "--read-args-from-stdin";

        private const string PAGEHTML = "<html><body><p>BATCHTOKEN</p></body></html>";
        private const string PDFTITLE = "Batch title";

        /// <summary>
        /// Page of the test server for the network options
        /// </summary>
        private const string NETWORKPAGE = "Network/page.html";

        /// <summary>
        /// Delay of the JavaScript of the line converted while the browser is terminated, in milliseconds
        /// </summary>
        private const string SLOWLINEDELAY = "4000";

        /// <summary>
        /// Wait for a file or for the end of the processes of the browser, in milliseconds
        /// </summary>
        private const int WAITTIMEOUTMILLISECONDS = 30000;
        private const int POLLINTERVALMILLISECONDS = 100;

        /// <summary>
        /// Wait after the start of the slow line, before the browser is terminated, in milliseconds
        /// </summary>
        private const int KILLDELAYMILLISECONDS = 1500;

        /// <summary>
        /// Resources of the messages of the library, and key of the error of the browser stopped during a conversion
        /// </summary>
        private const string LIBRARYMESSAGES        = "OSKHtmlToPdf.Resources.Messages";
        private const string BROWSERDISCONNECTEDKEY = "ErrorBrowserDisconnected";

        #endregion

        #region Methods

        #region Checks

        /// <summary>
        /// An input or an output on the command line of the batch is an error of the command line
        /// </summary>
        [TestMethod]
        [DataRow("pdf",   "page.html")]
        [DataRow("pdf",   "toc")]
        [DataRow("image", "page.png")]
        public void CheckCommandLine_Positional_ThrowsCommandLineException(string command, string positional)
        {
            // Arrange
            var commandLine = CommandLineParser.Parse(new[] { command, BATCHOPTION, positional });

            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BatchCommand.CheckCommandLine(commandLine));

            // Assert
            StringAssert.Contains(exception.Message, positional);
        }

        /// <summary>
        /// The options of the whole batch are rejected in a line, naming the option
        /// </summary>
        [TestMethod]
        [DataRow((int)CommandKind.Pdf,   new[] { "--browser", "chrome", "a.html", "a.pdf" },    "--browser")]
        [DataRow((int)CommandKind.Pdf,   new[] { "--no-sandbox", "a.html", "a.pdf" },           "--no-sandbox")]
        [DataRow((int)CommandKind.Pdf,   new[] { "a.html", "--allow-local-network-access", "a.pdf" }, "--allow-local-network-access")]
        [DataRow((int)CommandKind.Pdf,   new[] { "--log-level", "debug", "a.html", "a.pdf" },  "--log-level")]
        [DataRow((int)CommandKind.Pdf,   new[] { "-q", "a.html", "a.pdf" },                     "--quiet")]
        [DataRow((int)CommandKind.Pdf,   new[] { "--language", "it", "a.html", "a.pdf" },       "--language")]
        [DataRow((int)CommandKind.Pdf,   new[] { "--dump-default-toc-xsl" },                    "--dump-default-toc-xsl")]
        [DataRow((int)CommandKind.Pdf,   new[] { BATCHOPTION, "a.html", "a.pdf" },              BATCHOPTION)]
        [DataRow((int)CommandKind.Image, new[] { "--no-sandbox", "a.html", "a.png" },           "--no-sandbox")]
        [DataRow((int)CommandKind.Image, new[] { "a.html", "a.png", "--help" },                 "--help")]
        public void CheckLine_CommandLineOnlyOption_ThrowsCommandLineException(int command, string[] lineArguments, string option)
        {
            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BatchCommand.CheckLine((CommandKind)command, lineArguments));

            // Assert
            StringAssert.Contains(exception.Message, option);
        }

        /// <summary>
        /// The standard input and output cannot be used in a line
        /// </summary>
        [TestMethod]
        [DataRow((int)CommandKind.Pdf,   new[] { "-", "a.pdf" })]
        [DataRow((int)CommandKind.Pdf,   new[] { "a.html", "toc", "-" })]
        [DataRow((int)CommandKind.Pdf,   new[] { "cover", "-", "a.pdf" })]
        [DataRow((int)CommandKind.Image, new[] { "a.html", "-" })]
        public void CheckLine_StandardStream_ThrowsCommandLineException(int command, string[] lineArguments)
        {
            // Act
            var exception = Assert.ThrowsExactly<CommandLineException>(() => BatchCommand.CheckLine((CommandKind)command, lineArguments));

            // Assert
            Assert.AreEqual(CliMessages.BatchStandardStreamInLine, exception.Message);
        }

        /// <summary>
        /// A line with the options of a single conversion is accepted
        /// </summary>
        [TestMethod]
        [DataRow((int)CommandKind.Pdf,   new[] { "--outline", "cover", "c.html", "a.html", "--zoom", "2", "toc", "--toc-header-text", "T", "a.pdf" })]
        [DataRow((int)CommandKind.Pdf,   new[] { "--cookie-jar", "jar.txt", "--timeout", "10", "a.html", "a.pdf" })]
        [DataRow((int)CommandKind.Image, new[] { "--width", "300", "--quality", "50", "a.html", "a.jpg" })]
        public void CheckLine_ConversionOptions_DoesNotThrow(int command, string[] lineArguments)
        {
            // Act and assert: no exception
            BatchCommand.CheckLine((CommandKind)command, lineArguments);
        }

        #endregion

        #region Batches without browser

        /// <summary>
        /// An input on the command line of the batch gives the exit code of the command line and reads no line
        /// </summary>
        [TestMethod]
        public void RunAsync_InputOnCommandLine_ReturnsInvalidCommandLine()
        {
            // Act
            var result = ProgramRun.Run(Encoding.UTF8.GetBytes("a.html a.pdf\n"), CancellationToken.None,
                "pdf", "--language", ENGLISH, BATCHOPTION, "page.html");

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode);
            StringAssert.Contains(result.Error, "page.html");
            Assert.DoesNotContain(GetSummary(0, 0), result.Error);
        }

        /// <summary>
        /// Lines that are not valid are reported with their numbers and do not stop the batch; with no line to convert the
        /// browser is not started (the browser of the command line does not exist), and the exit code is the one of the first
        /// failed line
        /// </summary>
        [TestMethod]
        public void RunAsync_InvalidLines_ReportsEveryLineWithoutBrowser()
        {
            // Arrange
            var lines = string.Join("\n", "--no-such-option a.html a.pdf", "# comment", "", "--browser x a.html a.pdf",
                                    "a.html 'a.pdf", "- a.pdf");

            // Act
            var result = ProgramRun.Run(Encoding.UTF8.GetBytes(lines), CancellationToken.None,
                "pdf", "--language", ENGLISH, "--browser", "missing-browser", BATCHOPTION);

            // Assert
            Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode, result.Error);
            StringAssert.Contains(result.Error, "line 1: ");
            StringAssert.Contains(result.Error, "line 4: ");
            StringAssert.Contains(result.Error, "line 5: ");
            StringAssert.Contains(result.Error, "line 6: ");
            Assert.DoesNotContain("line 2: ", result.Error);
            Assert.DoesNotContain("line 3: ", result.Error);
            StringAssert.Contains(result.Error, GetSummary(4, 4));
        }

        /// <summary>
        /// An empty standard input converts nothing and succeeds
        /// </summary>
        [TestMethod]
        public void RunAsync_EmptyInput_ReturnsSuccessWithSummary()
        {
            // Act
            var result = ProgramRun.Run(new byte[0], CancellationToken.None, "image", "--language", ENGLISH, BATCHOPTION);

            // Assert
            Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
            StringAssert.Contains(result.Error, GetSummary(0, 0));
        }

        /// <summary>
        /// --dump-default-toc-xsl replaces the conversion also in the batch mode, without reading the lines
        /// </summary>
        [TestMethod]
        public void RunAsync_DumpDefaultTocXsl_WritesStyleSheet()
        {
            // Act
            var result = ProgramRun.Run(Encoding.UTF8.GetBytes("a.html a.pdf\n"), CancellationToken.None,
                "pdf", BATCHOPTION, "--dump-default-toc-xsl");

            // Assert
            Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
            StringAssert.Contains(result.OutputText, "xsl:stylesheet");
        }

        /// <summary>
        /// Ctrl+C stops the batch with the exit code of the cancellation, before converting the lines
        /// </summary>
        [TestMethod]
        public void RunAsync_Cancelled_ReturnsCancelled()
        {
            // Arrange
            using (var folder = new TemporaryFolder())
            using (var cancellation = new CancellationTokenSource())
            {
                var output = folder.GetFilePath("page.pdf");
                cancellation.Cancel();

                // Act
                var result = ProgramRun.Run(Encoding.UTF8.GetBytes("page.html \"" + output + "\"\n"), cancellation.Token,
                    "pdf", "--language", ENGLISH, BATCHOPTION);

                // Assert
                Assert.AreEqual(ExitCode.Cancelled, result.ExitCode, result.Error);
                StringAssert.Contains(result.Error, CliMessages.ResourceManager.GetString(nameof(CliMessages.Cancelled),
                    new CultureInfo(ENGLISH))!);
                Assert.IsFalse(File.Exists(output));
            }
        }

        #endregion

        #region Batches with the browser

        /// <summary>
        /// Every pdf line is converted with a single browser, with the options of the command line applied to every line;
        /// empty lines and comments are ignored, and the numbers of the lines count them
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_PdfLines_ConvertsEveryLineWithOneBrowser()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var input   = CreatePage(folder, "page one.html");
                var outputs = new[] { folder.GetFilePath("one.pdf"), folder.GetFilePath("two.pdf"), folder.GetFilePath("three.pdf") };
                var lines   = string.Join("\n", "# PDF files", Quote(input) + " " + Quote(outputs[0]), "",
                                          Quote(input) + " " + Quote(outputs[1]), "--outline " + Quote(input) + " " + Quote(outputs[2]));

                // Act
                var result = ProgramRun.Run(Encoding.UTF8.GetBytes(lines), CancellationToken.None,
                    "pdf", "--language", ENGLISH, "--browser", browser, BATCHOPTION, "--title", PDFTITLE);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                foreach (var output in outputs)
                {
                    using (var document = PdfReader.Open(output, PdfDocumentOpenMode.Import))
                    {
                        Assert.AreEqual(PDFTITLE, document.Info.Title);
                    }
                }

                Assert.AreEqual(1, CountOccurrences(result.Error, browser), result.Error);
                StringAssert.Contains(result.Error, "line 2: " + GetDone());
                StringAssert.Contains(result.Error, "line 4: " + GetDone());
                StringAssert.Contains(result.Error, "line 5: " + GetDone());
                StringAssert.Contains(result.Error, GetSummary(3, 0));
                Assert.IsFalse(BrowserProcessesRunning(browser), "Browser processes still running after the batch");
            }
        }

        /// <summary>
        /// Every image line is converted with a single browser and the options of the command line, each in the format of
        /// its output
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_ImageLines_ConvertsEveryLineWithOneBrowser()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var input  = CreatePage(folder, "page.html");
                var png    = folder.GetFilePath("page.png");
                var jpeg   = folder.GetFilePath("page.jpg");
                var narrow = folder.GetFilePath("narrow.png");
                var lines  = string.Join("\n", Quote(input) + " " + Quote(png), Quote(input) + " " + Quote(jpeg),
                                         "--width 300 " + Quote(input) + " " + Quote(narrow));

                // Act
                var result = ProgramRun.Run(Encoding.UTF8.GetBytes(lines), CancellationToken.None,
                    "image", "--language", ENGLISH, "--browser", browser, "--width", "500", "--height", "200", BATCHOPTION);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                Assert.AreEqual((500, 200), ProgramRun.ReadPngSize(File.ReadAllBytes(png)));
                Assert.IsTrue(ProgramRun.IsJpeg(File.ReadAllBytes(jpeg)));
                Assert.AreEqual((300, 200), ProgramRun.ReadPngSize(File.ReadAllBytes(narrow)));
                Assert.AreEqual(1, CountOccurrences(result.Error, browser), result.Error);
                StringAssert.Contains(result.Error, GetSummary(3, 0));
            }
        }

        /// <summary>
        /// A line not valid and a line whose conversion fails do not stop the batch: the following lines are converted, the
        /// errors start with the number of the line and the exit code is the one of the first failed line
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_FailedLines_ContinuesAndReturnsCodeOfFirstFailure()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            {
                var input   = CreatePage(folder, "page.html");
                var first   = folder.GetFilePath("first.pdf");
                var missing = folder.GetFilePath("missing.pdf");
                var last    = folder.GetFilePath("last.pdf");
                var lines   = string.Join("\n", Quote(input) + " " + Quote(first), "--no-such-option a.html a.pdf",
                                          Quote(folder.GetFilePath("missing.html")) + " " + Quote(missing),
                                          Quote(input) + " " + Quote(last));

                // Act
                var result = ProgramRun.Run(Encoding.UTF8.GetBytes(lines), CancellationToken.None,
                    "pdf", "--language", ENGLISH, "--browser", browser, BATCHOPTION);

                // Assert
                Assert.AreEqual(ExitCode.InvalidCommandLine, result.ExitCode, result.Error);
                Assert.IsTrue(File.Exists(first));
                Assert.IsFalse(File.Exists(missing));
                Assert.IsTrue(File.Exists(last));
                StringAssert.Contains(result.Error, "line 2: Error: ");
                StringAssert.Contains(result.Error, "line 3: Error: ");
                StringAssert.Contains(result.Error, "line 4: " + GetDone());
                StringAssert.Contains(result.Error, GetSummary(4, 2));
                Assert.AreEqual(1, CountOccurrences(result.Error, browser), result.Error);
            }
        }

        /// <summary>
        /// With --cookie-jar on the command line every line reads and writes the same file, so the cookies of a line reach
        /// the following lines
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_CookieJarOnCommandLine_PassesCookiesToNextLine()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();
            var server  = TestServer.GetInstance();
            var query   = "?cli-batch-" + Guid.NewGuid().ToString("N");
            var setPath = TestServer.SETCOOKIEROUTE + "batch/xyz/" + NETWORKPAGE + query;

            using (var folder = new TemporaryFolder())
            {
                var jar   = folder.GetFilePath("jar.txt");
                var lines = string.Join("\n", server.GetUrl(setPath) + " " + Quote(folder.GetFilePath("first.png")),
                                        server.GetUrl(NETWORKPAGE + query) + " " + Quote(folder.GetFilePath("second.png")));

                // Act
                var result = ProgramRun.Run(Encoding.UTF8.GetBytes(lines), CancellationToken.None,
                    "image", "--browser", browser, "--cookie-jar", jar, BATCHOPTION);

                // Assert
                Assert.AreEqual(ExitCode.Success, result.ExitCode, result.Error);
                var request = server.GetRequests(NETWORKPAGE + query).First();
                StringAssert.Contains(request.GetHeader("Cookie") ?? string.Empty, "batch=xyz");
                CollectionAssert.Contains(CookieFile.Read(jar).Select(cookie => cookie.Name).ToList(), "batch");
            }
        }

        /// <summary>
        /// V5: the browser terminated between two lines is started again for the next line; terminated during a line, that
        /// line fails and the browser is started again for the following one. No process of the browser is left at the end
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void RunAsync_BrowserTerminated_StartsBrowserAgain()
        {
            // Arrange
            var browser = ProgramRun.GetTestBrowser();

            using (var folder = new TemporaryFolder())
            using (var input = new LineFeedStream())
            {
                var page    = CreatePage(folder, "page.html");
                var outputs = Enumerable.Range(1, 4).Select(index => folder.GetFilePath("page" + index + ".pdf")).ToList();
                var run     = Task.Run(() => ProgramRun.Run(input, CancellationToken.None,
                    "pdf", "--language", ENGLISH, "--browser", browser, "--timeout", "30", BATCHOPTION));

                // Act: browser terminated between the first and the second line
                input.WriteLine(Quote(page) + " " + Quote(outputs[0]));
                Assert.IsTrue(WaitForFile(outputs[0]), "First line not converted");
                KillBrowserProcesses(browser);
                input.WriteLine(Quote(page) + " " + Quote(outputs[1]));
                Assert.IsTrue(WaitForFile(outputs[1]), "Second line not converted");

                // Act: browser terminated during the third line, which waits for its JavaScript delay
                input.WriteLine("--javascript-delay " + SLOWLINEDELAY + " " + Quote(page) + " " + Quote(outputs[2]));
                Thread.Sleep(KILLDELAYMILLISECONDS);
                KillBrowserProcesses(browser);
                input.WriteLine(Quote(page) + " " + Quote(outputs[3]));
                input.Complete();
                var result = run.GetAwaiter().GetResult();

                // Assert
                Assert.AreEqual(ExitCode.ConversionFailed, result.ExitCode, result.Error);
                Assert.IsTrue(File.Exists(outputs[1]));
                Assert.IsFalse(File.Exists(outputs[2]));
                Assert.IsTrue(File.Exists(outputs[3]), result.Error);
                Assert.AreEqual(3, CountOccurrences(result.Error, browser), result.Error);
                StringAssert.Contains(result.Error, "line 2: Warning: ");
                StringAssert.Contains(result.Error, "line 3: Error: " + GetLibraryMessage(BROWSERDISCONNECTEDKEY));
                StringAssert.Contains(result.Error, GetSummary(4, 1));
                Assert.IsFalse(BrowserProcessesRunning(browser), "Browser processes still running after the batch");
            }
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Writes the test page in the folder
        /// </summary>
        /// <param name="folder">Folder of the test</param>
        /// <param name="name">Name of the file</param>
        /// <returns>Full path of the page</returns>
        private static string CreatePage(TemporaryFolder folder, string name)
        {
            var result = folder.GetFilePath(name);

            File.WriteAllText(result, PAGEHTML);

            return result;
        }

        /// <summary>
        /// Encloses an argument of a line in double quotes, for the paths with spaces
        /// </summary>
        /// <param name="argument">Argument</param>
        /// <returns>Argument between double quotes</returns>
        private static string Quote(string argument)
            => "\"" + argument + "\"";

        /// <summary>
        /// Gets the English summary of a batch
        /// </summary>
        /// <param name="conversions">Lines converted</param>
        /// <param name="failures">Lines failed</param>
        /// <returns>Text of the summary</returns>
        private static string GetSummary(int conversions, int failures)
            => string.Format(CultureInfo.InvariantCulture,
                CliMessages.ResourceManager.GetString(nameof(CliMessages.BatchSummary), new CultureInfo(ENGLISH))!, conversions, failures);

        /// <summary>
        /// Gets an English message of the library
        /// </summary>
        /// <param name="key">Key of the message</param>
        /// <returns>Text of the message</returns>
        /// <remarks>
        /// The class of the messages of the library is internal: the resources are read by name
        /// </remarks>
        private static string GetLibraryMessage(string key)
            => new ResourceManager(LIBRARYMESSAGES, typeof(ConversionException).Assembly).GetString(key, new CultureInfo(ENGLISH))!;

        /// <summary>
        /// Gets the English message of a successful conversion
        /// </summary>
        /// <returns>Text of the message</returns>
        private static string GetDone()
            => CliMessages.ResourceManager.GetString(nameof(CliMessages.ConversionDone), new CultureInfo(ENGLISH))!;

        /// <summary>
        /// Counts the occurrences of a text, e.g. the path of the browser in the messages, written once at each start
        /// </summary>
        /// <param name="text">Text where to search</param>
        /// <param name="value">Text to count</param>
        /// <returns>Number of occurrences</returns>
        private static int CountOccurrences(string text, string value)
            => Regex.Matches(text, Regex.Escape(value)).Count;

        /// <summary>
        /// Waits until a file exists
        /// </summary>
        /// <param name="path">Path of the file</param>
        /// <returns>True if the file exists within the timeout</returns>
        private static bool WaitForFile(string path)
        {
            var stopwatch = Stopwatch.StartNew();

            while (!File.Exists(path) && stopwatch.ElapsedMilliseconds < WAITTIMEOUTMILLISECONDS)
            {
                Thread.Sleep(POLLINTERVALMILLISECONDS);
            }

            return File.Exists(path);
        }

        /// <summary>
        /// Gets the processes of the browser started by the tests: the descendants of the process of the tests that run the
        /// browser executable. The tests are not run in parallel, so they belong to the test that calls the method
        /// </summary>
        /// <param name="browser">Path of the browser executable</param>
        /// <returns>Identifiers of the processes of the browser</returns>
        private static List<int> GetBrowserProcessIds(string browser)
        {
            List<int> result;

            using (var current = Process.GetCurrentProcess())
            {
                result = ProcessTree.GetProcessIds(current.Id)
                    .Skip(1)
                    .Where(processId => ProcessTree.RunsExecutable(processId, browser))
                    .ToList();
            }

            return result;
        }

        /// <summary>
        /// Terminates every process of the browser, as a crash
        /// </summary>
        /// <param name="browser">Path of the browser executable</param>
        private static void KillBrowserProcesses(string browser)
        {
            var processIds = GetBrowserProcessIds(browser);

            Assert.IsNotEmpty(processIds, "No browser process to terminate");

            foreach (var processId in processIds)
            {
                try
                {
                    using (var process = Process.GetProcessById(processId))
                    {
                        process.Kill();
                        process.WaitForExit(WAITTIMEOUTMILLISECONDS);
                    }
                }
                catch (ArgumentException)
                {
                    // The process ended with its parent
                }
                catch (InvalidOperationException)
                {
                    // The process ended with its parent
                }
                catch (Win32Exception)
                {
                    // Windows denies the termination of a process that is already ending with its parent
                }
            }
        }

        /// <summary>
        /// Tells whether a process of the browser is still running, waiting at most <see cref="WAITTIMEOUTMILLISECONDS"/> for
        /// the processes that are closing
        /// </summary>
        /// <param name="browser">Path of the browser executable</param>
        /// <returns>True if a process of the browser is still running after the wait</returns>
        private static bool BrowserProcessesRunning(string browser)
        {
            var stopwatch = Stopwatch.StartNew();
            var running   = GetBrowserProcessIds(browser).Count > 0;

            while (running && stopwatch.ElapsedMilliseconds < WAITTIMEOUTMILLISECONDS)
            {
                Thread.Sleep(POLLINTERVALMILLISECONDS);
                running = GetBrowserProcessIds(browser).Count > 0;
            }

            return running;
        }

        #endregion

        #endregion
    }
}
