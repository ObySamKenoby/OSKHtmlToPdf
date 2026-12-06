using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Loading
{
    /// <summary>
    /// Tests of integration on the options applied to the loaded page, checked on the text of the PDF: JavaScript, delay,
    /// <c>window.status</c>, scripts, debug of JavaScript, user style sheet and viewport
    /// </summary>
    [TestClass]
    [TestCategory(TestCategories.INTEGRATION)]
    public class PagePreparationTests
    {
        #region Constants

        /// <summary>
        /// Folder of the test pages of the preparation, relative to the pages and to the server
        /// </summary>
        private const string PREPARATIONFOLDER = "Preparation";

        private const string SCRIPTSFILE    = "scripts.html";
        private const string DEBUGFILE      = "debug.html";
        private const string STYLESHEETFILE = "user.css";

        private const string STATICTOKEN    = "STATICTOKEN";
        private const string SCRIPTTOKEN    = "SCRIPTTOKEN";
        private const string DELAYEDTOKEN   = "DELAYEDTOKEN";
        private const string CSSTOKEN       = "CSSTOKEN";
        private const string CONSOLETOKEN   = "CONSOLETOKEN";
        private const string PAGEERRORTOKEN = "PAGEERRORTOKEN";

        /// <summary>
        /// Value of <c>window.status</c> set by the test page together with <see cref="DELAYEDTOKEN"/>, after one second
        /// </summary>
        private const string READYSTATUS = "READY";

        /// <summary>
        /// Delay longer than the timer of the test page
        /// </summary>
        private const int LONGDELAYMILLISECONDS = 2000;

        #endregion

        #region Methods

        #region JavaScript, delay and window.status

        /// <summary>
        /// The scripts of the page run only when JavaScript is enabled
        /// </summary>
        [TestMethod]
        [DataRow(true, SCRIPTTOKEN, STATICTOKEN)]
        [DataRow(false, STATICTOKEN, SCRIPTTOKEN)]
        public async Task PrepareAsync_EnableJavaScript_RunsScriptsOfPageOnlyWhenEnabled(bool enableJavaScript, string printedToken,
            string missingToken)
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE);
            document.Objects[0].Web.EnableJavaScript = enableJavaScript;

            // Act
            var text = await ConvertToTextAsync(document);

            // Assert
            StringAssert.Contains(text, printedToken);
            Assert.DoesNotContain(missingToken, text);
        }

        /// <summary>
        /// The JavaScript delay lets the timers of the page complete before the printing
        /// </summary>
        [TestMethod]
        [DataRow(0, false)]
        [DataRow(LONGDELAYMILLISECONDS, true)]
        public async Task PrepareAsync_JavaScriptDelay_WaitsForTimersOfPage(int delayMilliseconds, bool timerCompleted)
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE);
            document.Objects[0].Load.JavaScriptDelay = TimeSpan.FromMilliseconds(delayMilliseconds);

            // Act
            var text = await ConvertToTextAsync(document);

            // Assert
            Assert.AreEqual(timerCompleted, text.Contains(DELAYEDTOKEN));
        }

        /// <summary>
        /// The printing waits until the page sets window.status to the given value, also without delay
        /// </summary>
        [TestMethod]
        public async Task PrepareAsync_WindowStatus_WaitsForValue()
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE);
            document.Objects[0].Load.JavaScriptDelay = TimeSpan.Zero;
            document.Objects[0].Load.WindowStatus    = READYSTATUS;

            // Act
            var text = await ConvertToTextAsync(document);

            // Assert
            StringAssert.Contains(text, DELAYEDTOKEN);
        }

        /// <summary>
        /// A value of window.status that the page never sets ends with the timeout of the conversion
        /// </summary>
        [TestMethod]
        public async Task PrepareAsync_WindowStatusNeverSet_ThrowsTimeout()
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE);
            document.Objects[0].Load.WindowStatus = "NEVER";
            document.Timeout                      = TimeSpan.FromSeconds(3);

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => TestPdf.ConvertAsync(document));

            // Assert
            Assert.AreEqual(ConversionError.Timeout, exception.Error);
        }

        #endregion

        #region Scripts of the options

        /// <summary>
        /// The scripts of the options run in order, also with the JavaScript of the page disabled (V1)
        /// </summary>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task PrepareAsync_RunScripts_RunInOrder(bool enableJavaScript)
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE);
            var load     = document.Objects[0].Load;
            document.Objects[0].Web.EnableJavaScript = enableJavaScript;
            load.RunScripts.Add("document.body.insertAdjacentHTML('beforeend', '<p id=\"run\">RUNSCRIPT1</p>')");
            load.RunScripts.Add("document.getElementById('run').textContent += 'RUNSCRIPT2'");

            // Act
            var text = await ConvertToTextAsync(document);

            // Assert
            StringAssert.Contains(text, "RUNSCRIPT1RUNSCRIPT2");
        }

        /// <summary>
        /// A script that fails is reported as a warning with its position, and the following scripts run
        /// </summary>
        [TestMethod]
        public async Task PrepareAsync_FailingScript_ReportsWarningAndGoesOn()
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE);
            var load     = document.Objects[0].Load;
            load.RunScripts.Add("throw new Error('SCRIPTERROR')");
            load.RunScripts.Add("document.body.insertAdjacentHTML('beforeend', '<p>AFTERERROR</p>')");

            // Act
            var (text, warnings) = await ConvertWithWarningsAsync(document);

            // Assert
            StringAssert.Contains(text, "AFTERERROR");
            Assert.HasCount(1, warnings);
            Assert.Contains("SCRIPTERROR", warnings.Single());
        }

        /// <summary>
        /// A script that returns a promise is awaited before the printing
        /// </summary>
        [TestMethod]
        public async Task PrepareAsync_ScriptReturningPromise_IsAwaited()
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE);
            document.Objects[0].Load.JavaScriptDelay = TimeSpan.Zero;
            document.Objects[0].Load.RunScripts.Add(
                "new Promise(resolve => setTimeout(() => { document.body.insertAdjacentHTML('beforeend', '<p>PROMISETOKEN</p>'); resolve(); }, 500))");

            // Act
            var text = await ConvertToTextAsync(document);

            // Assert
            StringAssert.Contains(text, "PROMISETOKEN");
        }

        #endregion

        #region Debug of JavaScript

        /// <summary>
        /// With the debug of JavaScript the console messages and the unhandled errors of the page become warnings; without, they
        /// are not reported
        /// </summary>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task PrepareAsync_DebugJavaScript_ReportsConsoleAndErrorsOnlyWhenActive(bool debugJavaScript)
        {
            // Arrange
            var document = CreateDocument(DEBUGFILE);
            document.Objects[0].Load.DebugJavaScript = debugJavaScript;

            // Act
            var (_, warnings) = await ConvertWithWarningsAsync(document);

            // Assert
            Assert.AreEqual(debugJavaScript, warnings.Any(warning => warning.Contains(CONSOLETOKEN)));
            Assert.AreEqual(debugJavaScript, warnings.Any(warning => warning.Contains(PAGEERRORTOKEN)));
        }

        #endregion

        #region User style sheet

        /// <summary>
        /// The user style sheet is applied from a local file (also to a remote page) or from a URL, also with the JavaScript of
        /// the page disabled (V1)
        /// </summary>
        [TestMethod]
        [DataRow(false, false, true)]
        [DataRow(false, false, false)]
        [DataRow(true, false, true)]
        [DataRow(false, true, true)]
        [DataRow(false, true, false)]
        public async Task PrepareAsync_UserStyleSheet_IsApplied(bool pageFromUrl, bool styleSheetFromUrl, bool enableJavaScript)
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE, pageFromUrl);
            var web      = document.Objects[0].Web;
            web.EnableJavaScript = enableJavaScript;
            web.UserStyleSheet   = styleSheetFromUrl ? GetUrl(STYLESHEETFILE) : GetPath(STYLESHEETFILE);

            // Act
            var text = await ConvertToTextAsync(document);

            // Assert
            StringAssert.Contains(text, CSSTOKEN);
        }

        /// <summary>
        /// A path relative to the current folder is accepted
        /// </summary>
        [TestMethod]
        public async Task PrepareAsync_RelativeUserStyleSheet_IsApplied()
        {
            // Arrange
            var document         = CreateDocument(SCRIPTSFILE);
            var currentDirectory = Environment.CurrentDirectory;
            document.Objects[0].Web.UserStyleSheet = Path.Combine(TestServer.PAGESFOLDER, PREPARATIONFOLDER, STYLESHEETFILE);

            try
            {
                Environment.CurrentDirectory = AppContext.BaseDirectory;

                // Act
                var text = await ConvertToTextAsync(document);

                // Assert
                StringAssert.Contains(text, CSSTOKEN);
            }
            finally
            {
                Environment.CurrentDirectory = currentDirectory;
            }
        }

        /// <summary>
        /// A user style sheet that cannot be read is reported as a warning and the page is printed without it
        /// </summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task PrepareAsync_MissingUserStyleSheet_ReportsWarning(bool fromUrl)
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE);
            document.Objects[0].Web.UserStyleSheet = fromUrl ? GetUrl("missing.css") : GetPath("missing.css");

            // Act
            var (text, warnings) = await ConvertWithWarningsAsync(document);

            // Assert
            StringAssert.Contains(text, SCRIPTTOKEN);
            Assert.HasCount(1, warnings);
            Assert.Contains("missing.css", warnings.Single());
        }

        #endregion

        #region Viewport

        /// <summary>
        /// The scripts of the page see the size of the viewport of the options
        /// </summary>
        [TestMethod]
        [DataRow(800, 600)]
        [DataRow(1280, 1024)]
        public async Task PrepareAsync_ViewportSize_IsSeenByPage(int width, int height)
        {
            // Arrange
            var document = CreateDocument(SCRIPTSFILE);
            document.ViewportSize = new ViewportSize(width, height);

            // Act
            var text = await ConvertToTextAsync(document);

            // Assert
            StringAssert.Contains(text, $"VIEWPORT{width}x{height}");
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Returns the full path of a file of the test pages of the preparation
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Full path</returns>
        private static string GetPath(string fileName)
            => Path.Combine(TestServer.GetInstance().PagesDirectory, PREPARATIONFOLDER, fileName);

        /// <summary>
        /// Returns the URL of a file of the test pages of the preparation on the test server
        /// </summary>
        /// <param name="fileName">Name of the file</param>
        /// <returns>Absolute URL</returns>
        private static string GetUrl(string fileName)
            => TestServer.GetInstance().GetUrl(PREPARATIONFOLDER + "/" + fileName);

        /// <summary>
        /// Creates a document with a test page of the preparation
        /// </summary>
        /// <param name="fileName">Name of the test page</param>
        /// <param name="fromUrl">True to load the page from the test server, false as a local file</param>
        /// <returns>Document</returns>
        private static PdfDocumentOptions CreateDocument(string fileName, bool fromUrl = false)
            => TestPdf.CreateDocument(fromUrl ? HtmlSource.FromUrl(GetUrl(fileName)) : HtmlSource.FromFile(GetPath(fileName)));

        /// <summary>
        /// Converts the document and returns the text of the PDF
        /// </summary>
        /// <param name="document">Document</param>
        /// <returns>Text of the PDF</returns>
        private static async Task<string> ConvertToTextAsync(PdfDocumentOptions document)
            => TestPdf.GetText(await TestPdf.ConvertAsync(document));

        /// <summary>
        /// Converts the document collecting the warnings
        /// </summary>
        /// <param name="document">Document</param>
        /// <returns>Text of the PDF and warnings</returns>
        private static async Task<(string Text, string[] Warnings)> ConvertWithWarningsAsync(PdfDocumentOptions document)
        {
            var converter = new PdfConverter(TestBrowser.GetHost());
            var warnings  = new ConcurrentQueue<string>();

            converter.Message += (sender, e) =>
            {
                if (e.Level == MessageLevel.Warning)
                {
                    warnings.Enqueue(e.Message);
                }
            };

            var pdf = await converter.ConvertAsync(document);

            return (TestPdf.GetText(pdf), warnings.ToArray());
        }

        #endregion

        #endregion
    }
}
