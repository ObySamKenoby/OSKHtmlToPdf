using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Browser
{
    /// <summary>
    /// Running browser used by the conversions; each conversion works in its own isolated context, so the same host can serve
    /// several conversions, also at the same time
    /// </summary>
    /// <remarks>
    /// Disposing the host closes the browser and all its processes.
    /// </remarks>
    public sealed class BrowserHost : IDisposable, IAsyncDisposable
    {
        #region Constants

        /// <summary>
        /// Argument of Chromium that disables the sandbox
        /// </summary>
        private const string NOSANDBOXARGUMENT = "--no-sandbox";

        /// <summary>
        /// Argument of Edge that keeps the browser in the started process
        /// </summary>
        /// <remarks>
        /// Without it Edge 159 on Windows starts itself again in a new process and the first one ends with exit code 0: the launch
        /// fails, and the new process stays open because nobody controls it.
        /// </remarks>
        private const string EDGENORELAUNCHARGUMENT = "--edge-skip-compat-layer-relaunch";

        /// <summary>
        /// Argument of Chromium that disables features, followed by their names separated by commas
        /// </summary>
        private const string DISABLEFEATURESARGUMENT = "--disable-features=";

        /// <summary>
        /// Feature of Chromium that blocks the requests of the public origins to the loopback addresses and to the local network
        /// </summary>
        private const string LOCALNETWORKACCESSFEATURE = "LocalNetworkAccessChecks";

        /// <summary>
        /// Separator of the names of the features
        /// </summary>
        private const string FEATURESEPARATOR = ",";

        /// <summary>
        /// Value of <see cref="LaunchOptions.Timeout"/> that disables the launch timeout
        /// </summary>
        private const int NOLAUNCHTIMEOUT = 0;

        #endregion

        #region Fields

        private readonly IBrowser                _browser;
        private readonly SemaphoreSlim           _screenshotLock;
        private readonly CancellationTokenSource _stopped;
        private readonly Process?                _process;
        private          int                     _disposed;

        #endregion

        #region Properties

        /// <summary>
        /// Full path of the browser executable
        /// </summary>
        public string        ExecutablePath { get; }
        /// <summary>
        /// Where the browser was found
        /// </summary>
        public BrowserSource Source         { get; }
        /// <summary>
        /// Product and version reported by the browser, for example HeadlessChrome/158.0.8127.36
        /// </summary>
        public string        Version        { get; }

        /// <summary>
        /// Tells whether the browser is still running and connected: false after the disposal of the host, or when the browser
        /// was closed or terminated from outside. A host no longer connected cannot convert and is replaced by a new one
        /// </summary>
        /// <remarks>
        /// The end of the main process is also read directly, because its event arrives shortly after the end, and a check
        /// made in between would find the host still connected.
        /// </remarks>
        public bool IsConnected => Volatile.Read(ref _disposed) == 0 && !_stopped.IsCancellationRequested && _browser.IsConnected
                                   && !HasProcessExited();

        /// <summary>
        /// Cancelled when the browser stops: end of its main process, end of the DevTools connection or disposal of the host;
        /// the conversions in progress stop at once instead of waiting for their timeout
        /// </summary>
        internal CancellationToken StoppedToken => _stopped.Token;

        /// <summary>
        /// Identifier of the main process of the browser; null if not available
        /// </summary>
        internal int? ProcessId => _browser.Process?.Id;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the host of a started browser
        /// </summary>
        /// <param name="browser">Started browser</param>
        /// <param name="candidate">Executable and where it was found</param>
        /// <param name="version">Product and version reported by the browser</param>
        private BrowserHost(IBrowser browser, BrowserCandidate candidate, string version)
        {
            _browser        = browser;
            _screenshotLock = new SemaphoreSlim(1, 1);
            _stopped        = new CancellationTokenSource();
            _process        = browser.Process;
            _disposed       = 0;
            ExecutablePath = candidate.Path;
            Source         = candidate.Source;
            Version        = version;

            WatchBrowser();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Finds and starts the browser
        /// </summary>
        /// <param name="options">Browser options</param>
        /// <param name="cancellationToken">Cancels the launch</param>
        /// <returns>Host of the started browser, to dispose when no longer needed</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null</exception>
        /// <exception cref="ArgumentException">An option is not valid</exception>
        /// <exception cref="ConversionException">
        /// No browser found (<see cref="ConversionError.BrowserNotFound"/>) or the browser did not start
        /// (<see cref="ConversionError.BrowserLaunchFailed"/>)
        /// </exception>
        /// <exception cref="OperationCanceledException">The launch was cancelled</exception>
        public static Task<BrowserHost> LaunchAsync(BrowserOptions options, CancellationToken cancellationToken = default)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            options.Validate();

            return LaunchAsync(options, BrowserLocator.Locate(options), cancellationToken);
        }

        /// <inheritdoc cref="LaunchAsync(BrowserOptions, CancellationToken)"/>
        public static BrowserHost Launch(BrowserOptions options, CancellationToken cancellationToken = default)
            => LaunchAsync(options, cancellationToken).ConfigureAwait(false).GetAwaiter().GetResult();

        /// <summary>
        /// Starts the given browser executable
        /// </summary>
        /// <param name="options">Validated browser options</param>
        /// <param name="candidate">Executable to start and where it was found</param>
        /// <param name="cancellationToken">Cancels the launch</param>
        /// <returns>Host of the started browser</returns>
        /// <exception cref="ConversionException">The browser did not start (<see cref="ConversionError.BrowserLaunchFailed"/>)</exception>
        /// <exception cref="OperationCanceledException">The launch was cancelled</exception>
        internal static async Task<BrowserHost> LaunchAsync(BrowserOptions options, BrowserCandidate candidate,
            CancellationToken cancellationToken)
        {
            IBrowser browser;
            string   version;

            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                browser = await Puppeteer.LaunchAsync(CreateLaunchOptions(options, candidate)).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                throw new ConversionException(ConversionError.BrowserLaunchFailed, CreateLaunchFailedMessage(candidate.Path, ex), ex);
            }

            // PuppeteerSharp cannot cancel the launch: the browser started in the meantime is closed before reporting the cancellation
            try
            {
                version = await browser.GetVersionAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await CloseBrowserAsync(browser).ConfigureAwait(false);

                throw new ConversionException(ConversionError.BrowserLaunchFailed, CreateLaunchFailedMessage(candidate.Path, ex), ex);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                await CloseBrowserAsync(browser).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
            }

            return new BrowserHost(browser, candidate, version);
        }

        /// <summary>
        /// Creates a new isolated context (cookies, storage, cache) for a conversion, with the proxy settings of the browser;
        /// the caller closes it at the end
        /// </summary>
        /// <returns>New browser context</returns>
        /// <exception cref="ObjectDisposedException">The host was disposed</exception>
        internal Task<IBrowserContext> CreateContextAsync()
            => CreateContextAsync(null);

        /// <summary>
        /// Creates a new isolated context (cookies, storage, cache) for a conversion; the caller closes it at the end
        /// </summary>
        /// <param name="options">Options of the context: proxy and hosts reached without it; null for the proxy settings of the
        /// browser, which are the ones of the system</param>
        /// <returns>New browser context</returns>
        /// <exception cref="ObjectDisposedException">The host was disposed</exception>
        internal Task<IBrowserContext> CreateContextAsync(BrowserContextOptions? options)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                throw new ObjectDisposedException(nameof(BrowserHost));
            }

            return _browser.CreateBrowserContextAsync(options);
        }

        /// <summary>
        /// Runs an operation that takes a screenshot, one at a time for the whole browser: the tab of the screenshot is brought
        /// to the front by the operation, and another screenshot would bring its own tab to the front in the meantime
        /// </summary>
        /// <remarks>
        /// With Edge and Chrome in the headless mode of the full browser, the screenshot of a tab that is not in front gets no
        /// answer (prototype P1). The printing to PDF does not need the front tab and does not wait for the lock.
        /// </remarks>
        /// <typeparam name="T">Type of the result of the operation</typeparam>
        /// <param name="operation">Operation that brings its tab to the front and takes the screenshot</param>
        /// <param name="cancellationToken">Cancels the wait for the lock; the operation receives its own token</param>
        /// <returns>Result of the operation</returns>
        /// <exception cref="OperationCanceledException">The wait was cancelled</exception>
        internal async Task<T> RunScreenshotAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
        {
            T result;

            await _screenshotLock.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                result = await operation().ConfigureAwait(false);
            }
            finally
            {
                _screenshotLock.Release();
            }

            return result;
        }

        /// <summary>
        /// Closes the browser and all its processes
        /// </summary>
        /// <returns>Task completed when the browser is closed</returns>
        /// <remarks>
        /// The source of <see cref="StoppedToken"/> is cancelled and not disposed: a converter may still read the token of a
        /// disposed host, and the events of the browser may arrive after the disposal. It has no timer and no wait handle, so
        /// nothing is left to release.
        /// </remarks>
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                MarkStopped();
                await CloseBrowserAsync(_browser).ConfigureAwait(false);

                _browser.Disconnected -= OnBrowserStopped;

                if (_process != null)
                {
                    _process.Exited -= OnBrowserStopped;
                }
            }
        }

        /// <inheritdoc cref="DisposeAsync"/>
        public void Dispose()
            => DisposeAsync().ConfigureAwait(false).GetAwaiter().GetResult();

        /// <summary>
        /// Watches the end of the browser: the end of the DevTools connection and the end of the main process. On .NET Framework
        /// the end of the connection of a terminated browser is noticed late, so the end of the process is watched as well
        /// </summary>
        private void WatchBrowser()
        {
            _browser.Disconnected += OnBrowserStopped;

            if (_process != null)
            {
                _process.EnableRaisingEvents = true;
                _process.Exited             += OnBrowserStopped;

                // The process may have ended before the subscription
                if (_process.HasExited)
                {
                    MarkStopped();
                }
            }
        }

        /// <summary>
        /// Tells whether the main process of the browser has ended
        /// </summary>
        /// <returns>True if the process has ended; false if it is running or not known</returns>
        private bool HasProcessExited()
        {
            bool result;

            try
            {
                result = _process != null && _process.HasExited;
            }
            catch (InvalidOperationException)
            {
                // The process is no longer associated with the object: it is not running
                result = true;
            }

            return result;
        }

        /// <summary>
        /// Handles the end of the connection or of the process of the browser
        /// </summary>
        /// <param name="sender">Browser or process</param>
        /// <param name="e">Arguments of the event</param>
        private void OnBrowserStopped(object? sender, EventArgs e)
            => MarkStopped();

        /// <summary>
        /// Cancels <see cref="StoppedToken"/>; the errors of the registered callbacks are ignored, because this runs also in the
        /// handlers of the events of the browser and of the process, where an exception would end the program
        /// </summary>
        private void MarkStopped()
        {
            try
            {
                _stopped.Cancel();
            }
            catch (Exception)
            {
                // The conversions stopped by the token report their own errors
            }
        }

        /// <summary>
        /// Converts the browser options into the launch options of PuppeteerSharp
        /// </summary>
        /// <param name="options">Browser options</param>
        /// <param name="candidate">Executable to start</param>
        /// <returns>Launch options</returns>
        private static LaunchOptions CreateLaunchOptions(BrowserOptions options, BrowserCandidate candidate)
        {
            int timeout;

            if (options.LaunchTimeout == Timeout.InfiniteTimeSpan)
            {
                timeout = NOLAUNCHTIMEOUT;
            }
            else
            {
                timeout = (int)Math.Min(Math.Ceiling(options.LaunchTimeout.TotalMilliseconds), int.MaxValue);
            }

            return new LaunchOptions
            {
                ExecutablePath = candidate.Path,
                HeadlessMode   = BrowserLocator.GetHeadlessMode(candidate.Path),
                Args             = CreateArguments(options, candidate.Path).ToArray(),
                Timeout          = timeout,
                WebSocketFactory = ConnectWebSocketAsync,
            };
        }

        /// <summary>
        /// Opens the DevTools connection to the browser without a proxy
        /// </summary>
        /// <remarks>
        /// The default factory of PuppeteerSharp uses the default proxy of the process: on .NET, unlike .NET Framework, it does
        /// not exclude the loopback addresses, so with a system proxy (on Linux the variables <c>http_proxy</c> and
        /// <c>all_proxy</c>) the connection to the local endpoint of the browser goes to the proxy and the launch fails. The
        /// browser always listens on the loopback address, so the connection is always direct; the proxy of the pages is
        /// unchanged.
        /// </remarks>
        /// <param name="url">Local DevTools endpoint of the browser</param>
        /// <param name="options">Connection options of PuppeteerSharp</param>
        /// <param name="cancellationToken">Cancels the connection</param>
        /// <returns>Connected WebSocket</returns>
        private static async Task<WebSocket> ConnectWebSocketAsync(Uri url, IConnectionOptions options, CancellationToken cancellationToken)
        {
            var result = new ClientWebSocket();

            // No keep-alive frames: the endpoint is local and the connection lasts as long as the browser
            result.Options.KeepAliveInterval = TimeSpan.Zero;
            result.Options.Proxy             = null;

            try
            {
                await result.ConnectAsync(url, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                result.Dispose();
                throw;
            }

            return result;
        }

        /// <summary>
        /// Creates the command line arguments of the browser: sandbox, relaunch of Edge, access to the local network and
        /// additional arguments
        /// </summary>
        /// <param name="options">Browser options</param>
        /// <param name="executablePath">Path of the browser executable</param>
        /// <returns>Arguments; the feature of the access to the local network is added to the last <c>--disable-features</c>
        /// argument of the options, because Chromium reads only the last one</returns>
        internal static IReadOnlyList<string> CreateArguments(BrowserOptions options, string executablePath)
        {
            var result = new List<string>();

            if (!options.Sandbox)
            {
                result.Add(NOSANDBOXARGUMENT);
            }

            if (BrowserLocator.IsEdge(executablePath))
            {
                result.Add(EDGENORELAUNCHARGUMENT);
            }

            result.AddRange(options.Arguments);

            if (options.AllowLocalNetworkAccess)
            {
                var index = result.FindLastIndex(argument => argument.StartsWith(DISABLEFEATURESARGUMENT, StringComparison.Ordinal));

                if (index >= 0)
                {
                    result[index] = result[index] + FEATURESEPARATOR + LOCALNETWORKACCESSFEATURE;
                }
                else
                {
                    result.Add(DISABLEFEATURESARGUMENT + LOCALNETWORKACCESSFEATURE);
                }
            }

            return result;
        }

        /// <summary>
        /// Creates the message of a failed launch, with the hints for Linux
        /// </summary>
        /// <param name="executablePath">Path of the browser executable</param>
        /// <param name="exception">Error of the launch, with the output of Chromium</param>
        /// <returns>Localized message</returns>
        private static string CreateLaunchFailedMessage(string executablePath, Exception exception)
        {
            var result = string.Format(CultureInfo.CurrentCulture, Messages.BrowserLaunchFailed, executablePath, exception.Message);

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                result += Environment.NewLine + Messages.BrowserLaunchFailedLinuxHint;
            }

            return result;
        }

        /// <summary>
        /// Closes the browser; if it does not close, ends its main process, which ends the other processes of the browser
        /// </summary>
        /// <param name="browser">Browser to close</param>
        /// <returns>Task completed when the browser is closed</returns>
        private static async Task CloseBrowserAsync(IBrowser browser)
        {
            try
            {
                await browser.CloseAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                KillProcess(browser);
            }
            finally
            {
                try
                {
                    browser.Dispose();
                }
                catch (Exception)
                {
                    // Already closed: nothing else to release
                }
            }
        }

        /// <summary>
        /// Ends the main process of the browser, if still running
        /// </summary>
        /// <param name="browser">Browser whose process must end</param>
        private static void KillProcess(IBrowser browser)
        {
            try
            {
                var process = browser.Process;

                if (process != null && !process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (Exception)
            {
                // The process ended in the meantime
            }
        }

        #endregion
    }
}
