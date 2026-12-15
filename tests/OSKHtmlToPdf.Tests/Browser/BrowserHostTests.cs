using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
#if !NETFRAMEWORK
using System.Net.Http;
#endif
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Tests.TestSupport;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Tests.Browser
{
    /// <summary>
    /// Tests on the launch of the browser: arguments, errors without a browser, and with the test browser version, isolated
    /// contexts, access to the local network and closing of all the processes
    /// </summary>
    [TestClass]
    public class BrowserHostTests
    {
        #region Constants

        /// <summary>
        /// Time allowed to the processes of the browser to end after the host is disposed
        /// </summary>
        private const int PROCESSEXITTIMEOUTMILLISECONDS = 10000;

        /// <summary>
        /// Time allowed to the child processes of the browser to start after the launch
        /// </summary>
        private const int PROCESSSTARTTIMEOUTMILLISECONDS = 10000;

        private const int    POLLINTERVALMILLISECONDS = 100;
        private const string COOKIEDOMAIN             = "example.com";
        private const string EDGEEXECUTABLE           = "msedge.exe";

        /// <summary>
        /// Executable without arguments of its own
        /// </summary>
        private const string SHELLPATH = "/cache/chrome-headless-shell";

        /// <summary>
        /// Argument that disables the checks of the access to the local network
        /// </summary>
        private const string LOCALNETWORKARGUMENT = "--disable-features=LocalNetworkAccessChecks";

        #endregion

        #region Methods

        /// <summary>
        /// The default options have no arguments; without sandbox the first argument disables it, followed by the additional
        /// arguments
        /// </summary>
        [TestMethod]
        public void CreateArguments_SandboxAndArguments_ReturnsArgumentsInOrder()
        {
            // Arrange
            var options = new BrowserOptions { Sandbox = false };
            options.Arguments.Add("--lang=it");

            // Act
            var defaults  = BrowserHost.CreateArguments(new BrowserOptions(), SHELLPATH);
            var arguments = BrowserHost.CreateArguments(options, SHELLPATH);

            // Assert
            Assert.IsEmpty(defaults);
            CollectionAssert.AreEqual(new[] { "--no-sandbox", "--lang=it" }, arguments.ToList());
        }

        /// <summary>
        /// The access to the local network adds the feature to disable, to the last --disable-features argument of the options
        /// if there is one, because Chromium reads only the last one
        /// </summary>
        /// <param name="additional">Additional arguments, separated by spaces; empty for none</param>
        /// <param name="expected">Expected arguments, separated by spaces</param>
        [TestMethod]
        [DataRow("", LOCALNETWORKARGUMENT)]
        [DataRow("--lang=it", "--lang=it " + LOCALNETWORKARGUMENT)]
        [DataRow("--disable-features=First --lang=it --disable-features=Second",
                 "--disable-features=First --lang=it --disable-features=Second,LocalNetworkAccessChecks")]
        public void CreateArguments_AllowLocalNetworkAccess_DisablesChecks(string additional, string expected)
        {
            // Arrange
            var options = new BrowserOptions { AllowLocalNetworkAccess = true };

            foreach (var argument in additional.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                options.Arguments.Add(argument);
            }

            // Act
            var arguments = BrowserHost.CreateArguments(options, SHELLPATH);

            // Assert
            Assert.AreEqual(expected, string.Join(" ", arguments));
        }

        /// <summary>
        /// Edge gets the argument that keeps it in the started process, before the additional arguments; the other browsers do not
        /// </summary>
        /// <param name="path">Path of the executable</param>
        /// <param name="expected">Expected arguments, separated by spaces</param>
        [TestMethod]
        [DataRow(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", "--edge-skip-compat-layer-relaunch --lang=it")]
        [DataRow(@"D:\Browsers\MSEdge.EXE", "--edge-skip-compat-layer-relaunch --lang=it")]
        [DataRow(@"C:\Program Files\Google\Chrome\Application\chrome.exe", "--lang=it")]
        [DataRow(SHELLPATH, "--lang=it")]
        public void CreateArguments_Executable_AddsRelaunchArgumentOnlyForEdge(string path, string expected)
        {
            // Arrange
            var options = new BrowserOptions();
            options.Arguments.Add("--lang=it");

            // Act
            var arguments = BrowserHost.CreateArguments(options, path);

            // Assert
            Assert.AreEqual(expected, string.Join(" ", arguments));
        }

        /// <summary>
        /// Null options are rejected
        /// </summary>
        [TestMethod]
        public async Task LaunchAsync_NullOptions_ThrowsArgumentNullException()
        {
            // Act and assert
            await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => BrowserHost.LaunchAsync(null!));
        }

        /// <summary>
        /// Invalid options are rejected before searching the browser
        /// </summary>
        [TestMethod]
        public async Task LaunchAsync_InvalidOptions_ThrowsArgumentException()
        {
            // Arrange
            var options = new BrowserOptions();
            options.LaunchTimeout = TimeSpan.Zero;

            // Act and assert
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => BrowserHost.LaunchAsync(options));
        }

        /// <summary>
        /// A missing explicit path is reported as browser not found
        /// </summary>
        [TestMethod]
        public void Launch_MissingExplicitPath_ThrowsBrowserNotFound()
        {
            // Arrange
            var options = new BrowserOptions();
            options.ExecutablePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "browser.exe");

            // Act
            var exception = Assert.ThrowsExactly<ConversionException>(() => BrowserHost.Launch(options));

            // Assert
            Assert.AreEqual(ConversionError.BrowserNotFound, exception.Error);
        }

        /// <summary>
        /// A file that is not a browser cannot start: the error names the file
        /// </summary>
        [TestMethod]
        public void Launch_NotABrowser_ThrowsBrowserLaunchFailed()
        {
            // Arrange
            var path    = Path.Combine(Path.GetTempPath(), "OSKHtmlToPdf.Tests." + Guid.NewGuid().ToString("N") + ".exe");
            var options = new BrowserOptions();
            options.ExecutablePath = path;
            File.WriteAllText(path, "Not a browser");

            try
            {
                // Act
                var exception = Assert.ThrowsExactly<ConversionException>(() => BrowserHost.Launch(options));

                // Assert
                Assert.AreEqual(ConversionError.BrowserLaunchFailed, exception.Error);
                Assert.Contains(path, exception.Message);
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// A cancelled launch does not start the browser
        /// </summary>
        [TestMethod]
        public async Task LaunchAsync_CancelledToken_ThrowsOperationCanceledException()
        {
            // Arrange
            var candidate = new BrowserCandidate("browser", BrowserSource.ExplicitPath);

            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();

                // Act and assert
                await Assert.ThrowsAsync<OperationCanceledException>(
                    () => BrowserHost.LaunchAsync(new BrowserOptions(), candidate, cancellation.Token));
            }
        }

        /// <summary>
        /// The test browser starts and reports its version; from the cache, the version is the pinned build
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void Launch_TestBrowser_ReportsVersion()
        {
            // Act
            var host = TestBrowser.GetHost();

            // Assert
            Assert.IsTrue(File.Exists(host.ExecutablePath));
            Assert.AreNotEqual(BrowserSource.Installed, host.Source);
            Assert.IsNotEmpty(host.Version);

            if (host.Source == BrowserSource.Cache)
            {
                Assert.EndsWith("/" + BrowserInstaller.BUILDID, host.Version);
            }
        }

        /// <summary>
        /// Two contexts created at the same time do not share the cookies
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task CreateContextAsync_TwoContexts_AreIsolated()
        {
            // Arrange
            var host     = TestBrowser.GetHost();
            var contexts = await Task.WhenAll(host.CreateContextAsync(), host.CreateContextAsync());

            try
            {
                var cookie = new CookieData { Name = "isolation", Value = "first", Domain = COOKIEDOMAIN, Path = "/" };

                // Act
                await contexts[0].SetCookieAsync(cookie);
                var firstCookies  = await contexts[0].GetCookiesAsync();
                var secondCookies = await contexts[1].GetCookiesAsync();

                // Assert
                Assert.HasCount(1, firstCookies);
                Assert.IsEmpty(secondCookies);
            }
            finally
            {
                await Task.WhenAll(contexts.Select(context => context.CloseAsync()));
            }
        }

        /// <summary>
        /// Disposing the host ends all the processes of the browser; a second dispose does nothing
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void Dispose_LaunchedHost_EndsAllProcesses()
        {
            // Arrange
            var host       = TestBrowser.LaunchNewHost();
            var processes  = WaitForChildProcesses(host.ProcessId!.Value);

            // Act
            host.Dispose();
            host.Dispose();

            // Assert
            Assert.IsGreaterThan(1, processes.Count);
            var running = WaitForExit(processes);
            Assert.IsEmpty(running, "Processes still running after the dispose: " + string.Join(", ", running));
        }

        /// <summary>
        /// After conversions failed because of the proxy (credentials rejected, proxy not reachable) disposing the host ends all
        /// the processes of the browser
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task Dispose_AfterProxyErrors_EndsAllProcesses()
        {
            // Arrange
            var host       = TestBrowser.LaunchNewHost();
            var processes  = WaitForChildProcesses(host.ProcessId!.Value);
            var converter  = new PdfConverter(host);

            using (var proxy = new TestProxy("user", "password"))
            {
                // Act: the closed proxy of the second conversion refuses the connection
                await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(CreateProxyDocument(proxy.GetServer("http"))));
            }

            await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(CreateProxyDocument(new Uri("http://127.0.0.1:1"))));
            await host.DisposeAsync();

            // Assert
            var running = WaitForExit(processes);
            Assert.IsEmpty(running, "Processes still running after the dispose: " + string.Join(", ", running));
        }

        /// <summary>
        /// After conversions to image failed (timeout while loading, crop outside the page, cancellation while waiting for the
        /// screenshot of another conversion) disposing the host ends all the processes of the browser
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task Dispose_AfterImageErrors_EndsAllProcesses()
        {
            // Arrange
            var host         = TestBrowser.LaunchNewHost();
            var processes    = WaitForChildProcesses(host.ProcessId!.Value);
            var converter    = new ImageConverter(host);
            var noResponse   = new ImageOptions(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl(TestServer.NORESPONSEROUTE)));
            var outside      = new ImageOptions(HtmlSource.FromHtml("<p>Text</p>")) { Crop = new CropArea(0, 5000, null, null) };
            var waiting      = new ImageOptions(HtmlSource.FromHtml("<p>Text</p>"));
            var otherCapture = new TaskCompletionSource<bool>();
            noResponse.Timeout = TimeSpan.FromSeconds(1);

            // Act
            await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(noResponse));
            await Assert.ThrowsExactlyAsync<ConversionException>(() => converter.ConvertAsync(outside));

            var heldLock = host.RunScreenshotAsync(() => otherCapture.Task, CancellationToken.None);

            using (var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(1)))
            {
                await Assert.ThrowsAsync<OperationCanceledException>(() => converter.ConvertAsync(waiting, cancellation.Token));
            }

            otherCapture.SetResult(true);
            await heldLock;
            await host.DisposeAsync();

            // Assert
            var running = WaitForExit(processes);
            Assert.IsEmpty(running, "Processes still running after the dispose: " + string.Join(", ", running));
        }

        /// <summary>
        /// The screenshots of a browser run one at a time: the second operation starts after the end of the first one, and the
        /// wait can be cancelled
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task RunScreenshotAsync_TwoOperations_RunOneAtATime()
        {
            // Arrange
            var host        = TestBrowser.GetHost();
            var firstEnd    = new TaskCompletionSource<bool>();
            var secondStart = new TaskCompletionSource<bool>();
            var first       = host.RunScreenshotAsync(() => firstEnd.Task, CancellationToken.None);
            Task<bool> second;

            using (var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200)))
            {
                // Act: the cancelled wait does not run its operation
                await Assert.ThrowsAsync<OperationCanceledException>(
                    () => host.RunScreenshotAsync(() => RunUnexpectedOperationAsync(), cancellation.Token));
            }

            second = host.RunScreenshotAsync(() => { secondStart.SetResult(true); return Task.FromResult(true); }, CancellationToken.None);
            await Task.Delay(200);
            var startedWhileFirstRunning = secondStart.Task.IsCompleted;
            firstEnd.SetResult(true);
            await first;
            await second;

            // Assert
            Assert.IsFalse(startedWhileFirstRunning);
            Assert.IsTrue(secondStart.Task.IsCompleted);
        }

        /// <summary>
        /// The connection of the library to the browser does not use the default proxy of the process (on Linux the one of the
        /// environment variables), which does not exclude the loopback addresses: the proxy requires credentials, so a
        /// connection through it would fail, and it receives no request
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LaunchAsync_DefaultProxyOfProcess_ConnectsWithoutProxy()
        {
            // Arrange
            using (var proxy = new TestProxy("user", "password"))
            {
                var         previousProxy = GetDefaultProxy();
                BrowserHost host;

                SetDefaultProxy(new WebProxy(proxy.GetServer("http")) { BypassProxyOnLocal = false });

                try
                {
                    // Act
                    host = await BrowserHost.LaunchAsync(new BrowserOptions(), TestBrowser.GetCandidate(), CancellationToken.None);
                }
                finally
                {
                    SetDefaultProxy(previousProxy);
                }

                await host.DisposeAsync();

                // Assert
                Assert.IsEmpty(proxy.Requests, string.Join(Environment.NewLine, proxy.Requests));
            }
        }

        /// <summary>
        /// A disposed host cannot create contexts
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task CreateContextAsync_DisposedHost_ThrowsObjectDisposedException()
        {
            // Arrange
            var host = TestBrowser.LaunchNewHost();
            await host.DisposeAsync();

            // Act and assert
            await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => host.CreateContextAsync());
        }

        /// <summary>
        /// A launched host is connected; it is no longer connected after its disposal
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task IsConnected_LaunchedAndDisposedHost_TrueThenFalse()
        {
            // Arrange
            var host = TestBrowser.LaunchNewHost();

            // Act
            var launched = host.IsConnected;
            await host.DisposeAsync();
            var disposed = host.IsConnected;

            // Assert
            Assert.IsTrue(launched);
            Assert.IsFalse(disposed);
        }

        /// <summary>
        /// A host whose browser was terminated from outside is no longer connected, and its disposal still succeeds
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task IsConnected_BrowserTerminated_ReturnsFalse()
        {
            // Arrange
            var host = TestBrowser.LaunchNewHost();

            try
            {
                // Act
                using (var process = Process.GetProcessById(host.ProcessId!.Value))
                {
                    process.Kill();
                    process.WaitForExit();
                }

                var connected = await WaitForDisconnectionAsync(host);

                // Assert
                Assert.IsFalse(connected);
            }
            finally
            {
                await host.DisposeAsync();
            }
        }

        /// <summary>
        /// Windows: Edge found among the installed browsers starts with the headless mode of the full browser
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public void Launch_InstalledEdge_Starts()
        {
            // Arrange
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Assert.Inconclusive("Edge is tested only on Windows");
            }

            var candidates = BrowserLocator.GetCandidates(null, OSPlatform.Windows, Environment.GetEnvironmentVariable, "missing")
                .Where(candidate => candidate.Path.EndsWith(EDGEEXECUTABLE, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var edge       = candidates.FirstOrDefault(candidate => File.Exists(candidate.Path));

            if (edge == null)
            {
                Assert.Inconclusive("Edge is not installed");
            }

            // Act
            using (var host = BrowserHost.LaunchAsync(new BrowserOptions(), edge!, CancellationToken.None).GetAwaiter().GetResult())
            {
                // Assert
                Assert.AreEqual(BrowserSource.Installed, host.Source);
                Assert.AreEqual(edge!.Path, host.ExecutablePath);
                Assert.IsNotEmpty(host.Version);
            }
        }

        #region Helper methods

        /// <summary>
        /// Creates a document with a page of the test server reached through a proxy, also for the loopback addresses
        /// </summary>
        /// <param name="server">URI of the proxy</param>
        /// <returns>Document with the proxy</returns>
        private static PdfDocumentOptions CreateProxyDocument(Uri server)
        {
            var result = TestPdf.CreateDocument(HtmlSource.FromUrl(TestServer.GetInstance().GetUrl("Loading/page.html")));

            result.Network.Proxy = new ProxyOptions { Server = server };
            result.Network.Proxy.BypassList.Add("<-loopback>");

            return result;
        }

        /// <summary>
        /// Default proxy of the process, used by the connections that do not set their own
        /// </summary>
        /// <returns>Default proxy</returns>
        private static IWebProxy? GetDefaultProxy()
        {
#if NETFRAMEWORK
            return WebRequest.DefaultWebProxy;
#else
            return HttpClient.DefaultProxy;
#endif
        }

        /// <summary>
        /// Replaces the default proxy of the process
        /// </summary>
        /// <param name="proxy">New default proxy</param>
        private static void SetDefaultProxy(IWebProxy? proxy)
        {
#if NETFRAMEWORK
            WebRequest.DefaultWebProxy = proxy;
#else
            HttpClient.DefaultProxy = proxy!;
#endif
        }

        /// <summary>
        /// Operation of a screenshot that must not run
        /// </summary>
        /// <returns>Never returns: the test fails</returns>
        private static Task<bool> RunUnexpectedOperationAsync()
        {
            Assert.Fail("Operation run while waiting for the screenshot lock");

            return Task.FromResult(false);
        }

        /// <summary>
        /// Reads the tree of the processes of the browser until it contains at least one child process, at most
        /// <see cref="PROCESSSTARTTIMEOUTMILLISECONDS"/>: right after the launch, under load, the child processes may not have
        /// started yet, and a single reading would miss them (intervention 018)
        /// </summary>
        /// <param name="rootProcessId">Identifier of the main process of the browser</param>
        /// <returns>
        /// Identities of the processes, starting with the main one; only the main one if no child started in time. The start
        /// times are read right away, before the identifiers of the processes can be reused
        /// </returns>
        private static List<ProcessTree.ProcessIdentity> WaitForChildProcesses(int rootProcessId)
        {
            var stopwatch  = Stopwatch.StartNew();
            var processIds = ProcessTree.GetProcessIds(rootProcessId);

            while (processIds.Count < 2 && stopwatch.ElapsedMilliseconds < PROCESSSTARTTIMEOUTMILLISECONDS)
            {
                Thread.Sleep(POLLINTERVALMILLISECONDS);
                processIds = ProcessTree.GetProcessIds(rootProcessId);
            }

            return ProcessTree.GetIdentities(processIds);
        }

        /// <summary>
        /// Waits for the end of the processes, at most <see cref="PROCESSEXITTIMEOUTMILLISECONDS"/>
        /// </summary>
        /// <param name="processes">Identities of the processes</param>
        /// <returns>Processes still running at the end of the time allowed; empty if all ended</returns>
        private static List<ProcessTree.ProcessIdentity> WaitForExit(IReadOnlyCollection<ProcessTree.ProcessIdentity> processes)
        {
            var stopwatch = Stopwatch.StartNew();
            var running   = processes.Where(ProcessTree.IsRunning).ToList();

            while (running.Count > 0 && stopwatch.ElapsedMilliseconds < PROCESSEXITTIMEOUTMILLISECONDS)
            {
                Thread.Sleep(POLLINTERVALMILLISECONDS);
                running = running.Where(ProcessTree.IsRunning).ToList();
            }

            return running;
        }

        /// <summary>
        /// Waits until the host is no longer connected, at most <see cref="PROCESSEXITTIMEOUTMILLISECONDS"/>: the end of the
        /// connection reaches the host shortly after the end of the process
        /// </summary>
        /// <param name="host">Host whose browser was terminated</param>
        /// <returns>Last value of <see cref="BrowserHost.IsConnected"/></returns>
        private static async Task<bool> WaitForDisconnectionAsync(BrowserHost host)
        {
            var stopwatch = Stopwatch.StartNew();
            var connected = host.IsConnected;

            while (connected && stopwatch.ElapsedMilliseconds < PROCESSEXITTIMEOUTMILLISECONDS)
            {
                await Task.Delay(POLLINTERVALMILLISECONDS);
                connected = host.IsConnected;
            }

            return connected;
        }

        #endregion

        #endregion
    }
}
