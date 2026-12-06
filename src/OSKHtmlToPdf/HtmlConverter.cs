using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf
{
    /// <summary>
    /// Base of the converters of HTML documents with a running browser: events of the conversion, timeout, isolated browser
    /// context with the proxy and the cookies, and writing of the output
    /// </summary>
    /// <remarks>
    /// Each conversion works in its own isolated browser context, so the same converter can run several conversions, also at
    /// the same time. The events are raised on thread pool threads, also when the conversion is started from a thread with a
    /// synchronization context (e.g. a user interface): handlers that update a user interface must switch to its thread. An
    /// exception thrown by a handler stops the conversion, except in the handlers of the JavaScript console and errors, where it
    /// is ignored. The class cannot be derived outside the library.
    /// </remarks>
    public abstract class HtmlConverter
    {
        #region Constants

        /// <summary>
        /// Size of the buffer of the output file
        /// </summary>
        private const int FILEBUFFERSIZE = 81920;

        #endregion

        #region Fields

        private readonly BrowserHost _host;

        #endregion

        #region Properties

        /// <summary>
        /// Running browser of the conversions
        /// </summary>
        private protected BrowserHost Host => _host;

        #endregion

        #region Events

        /// <summary>
        /// Raised for errors, warnings, progress and diagnostic details of a conversion
        /// </summary>
        public event EventHandler<ConversionMessageEventArgs>? Message;

        /// <summary>
        /// Raised when a conversion starts a new phase
        /// </summary>
        public event EventHandler<PhaseChangedEventArgs>? PhaseChanged;

        /// <summary>
        /// Raised when a conversion completes an object within a phase, and at the start of each phase
        /// </summary>
        public event EventHandler<ProgressChangedEventArgs>? ProgressChanged;

        /// <summary>
        /// Raised once for each conversion with the cookies of its browser context, after the loading of every document of the
        /// conversion, also if the conversion fails later; the initial cookies are in <see cref="NetworkOptions.Cookies"/>
        /// </summary>
        /// <remarks>
        /// In a PDF conversion the documents are the pages, the covers, the documents of the headers and footers and the tables
        /// of contents, and the event is raised before the printing of the headers and footers. The cookies can be saved for the
        /// next conversions, e.g. with <see cref="CookieFile.Write"/>, after the conversion succeeds.
        /// </remarks>
        public event EventHandler<CookiesCollectedEventArgs>? CookiesCollected;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a converter that uses the given browser
        /// </summary>
        /// <param name="host">Running browser; it stays owned by the caller, who disposes it after the conversions</param>
        /// <exception cref="ArgumentNullException"><paramref name="host"/> is null</exception>
        private protected HtmlConverter(BrowserHost host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
        }

        #endregion

        #region Methods

        #region Conversion

        /// <summary>
        /// Runs a validated conversion on the thread pool within its timeout
        /// </summary>
        /// <param name="timeout">Overall timeout of the conversion</param>
        /// <param name="conversion">Conversion, which receives the token cancelled by the caller or at the end of the
        /// timeout</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Content of the output</returns>
        /// <exception cref="ConversionException">The timeout expired (<see cref="ConversionError.Timeout"/>), the browser
        /// stopped (<see cref="ConversionError.BrowserDisconnected"/>), or the conversion failed</exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        /// <remarks>
        /// The values that depend on the thread of the caller (e.g. date and culture) are read by the derived class before the
        /// call, and captured by <paramref name="conversion"/>. When the browser stops during the conversion, PuppeteerSharp
        /// throws errors of every kind, also <see cref="NullReferenceException"/> (e.g. from the URL of a closed page): every
        /// error with the browser no longer connected, except the cancellation of the caller, is reported as
        /// <see cref="ConversionError.BrowserDisconnected"/>. The conversion is stopped at once by the end of the browser
        /// (<see cref="BrowserHost.StoppedToken"/>): on .NET Framework the end of the connection is noticed late, and the
        /// conversion would wait for its timeout.
        /// </remarks>
        private protected async Task<byte[]> RunWithinTimeoutAsync(TimeSpan timeout,
            Func<CancellationToken, Task<byte[]>> conversion, CancellationToken cancellationToken)
        {
            byte[] result;

            // The end of the browser stops the conversion at once, also when PuppeteerSharp notices it late
            using (var stoppedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _host.StoppedToken))
            {
                try
                {
                    // Task.Run starts the conversion on the thread pool: the events are never raised on the thread of the
                    // caller, and the synchronous counterparts do not depend on its synchronization context
                    result = await ConversionTimeout.RunAsync(timeout, stoppedSource.Token,
                        token => Task.Run(() => conversion(token), CancellationToken.None)).ConfigureAwait(false);
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested && !_host.IsConnected)
                {
                    // The cause of every error, also of a failed load, of the timeout or of the stop of the conversion, is the
                    // browser no longer running
                    throw new ConversionException(ConversionError.BrowserDisconnected, Messages.ErrorBrowserDisconnected, ex);
                }
            }

            return result;
        }

        #endregion

        #region Browser context

        /// <summary>
        /// Creates the isolated browser context of a conversion, with the proxy of the options, and sets its initial cookies
        /// before any tab is opened; the context is closed if the cookies cannot be set
        /// </summary>
        /// <param name="network">Validated network options of the conversion</param>
        /// <param name="hosts">Hosts of the http and https documents of the conversion, which receive the cookies without
        /// domain (<see cref="ContextNetwork.GetDocumentHosts(IEnumerable{HtmlSource})"/>)</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Browser context, closed by the caller at the end of the conversion with
        /// <see cref="CloseContextAsync"/></returns>
        /// <exception cref="ConversionException">The initial cookies could not be set (<see cref="ConversionError.LoadFailed"/>)</exception>
        /// <exception cref="OperationCanceledException">The operation was cancelled</exception>
        private protected async Task<IBrowserContext> CreateContextAsync(NetworkOptions network, IReadOnlyList<string> hosts,
            CancellationToken cancellationToken)
        {
            var options = ContextNetwork.CreateContextOptions(network.Proxy);
            var context = await _host.CreateContextAsync(options).ConfigureAwait(false);
            var ready   = false;

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                await ContextNetwork.SetCookiesAsync(context, network.Cookies, hosts, cancellationToken).ConfigureAwait(false);
                ready = true;
            }
            finally
            {
                if (!ready)
                {
                    await CloseContextAsync(context).ConfigureAwait(false);
                }
            }

            return context;
        }

        /// <summary>
        /// Reads the cookies of the context and raises <see cref="CookiesCollected"/>, if it has handlers; an error of the
        /// reading is a warning, and the event is not raised
        /// </summary>
        /// <param name="context">Browser context of the conversion</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Task completed when the event is raised</returns>
        private protected async Task CollectCookiesAsync(IBrowserContext context, CancellationToken cancellationToken)
        {
            var handler = CookiesCollected;

            if (handler != null)
            {
                IReadOnlyList<System.Net.Cookie>? cookies = null;

                try
                {
                    cookies = await ContextNetwork.GetCookiesAsync(context, OnMessage, cancellationToken).ConfigureAwait(false);
                }
                catch (PuppeteerException ex)
                {
                    OnMessage(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.CookiesNotCollected, ex.Message));
                }

                if (cookies != null)
                {
                    handler(this, new CookiesCollectedEventArgs(cookies));
                }
            }
        }

        /// <summary>
        /// Closes the browser context of a conversion, which ends the operations still running in it
        /// </summary>
        /// <param name="context">Browser context</param>
        /// <returns>Task completed when the context is closed</returns>
        private protected static async Task CloseContextAsync(IBrowserContext context)
        {
            try
            {
                await context.CloseAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The context is already closed, or the browser ended: nothing else to release
            }
        }

        #endregion

        #region Output

        /// <summary>
        /// Checks the path of the output file before starting the conversion
        /// </summary>
        /// <param name="outputPath">Path of the output file</param>
        /// <exception cref="ArgumentNullException"><paramref name="outputPath"/> is null</exception>
        /// <exception cref="ArgumentException">The path is empty; the message is localized</exception>
        private protected static void ValidateOutputPath(string outputPath)
        {
            if (outputPath == null)
            {
                throw new ArgumentNullException(nameof(outputPath));
            }

            if (outputPath.Trim().Length == 0)
            {
                throw new ArgumentException(Messages.OutputPathEmpty);
            }
        }

        /// <summary>
        /// Writes the output of a conversion to a stream, which is flushed and not closed
        /// </summary>
        /// <param name="content">Content of the output</param>
        /// <param name="output">Writable stream</param>
        /// <param name="cancellationToken">Cancels the writing</param>
        /// <returns>Task completed when the output is written</returns>
        /// <exception cref="ConversionException">The stream could not be written (<see cref="ConversionError.OutputFailed"/>)</exception>
        /// <exception cref="OperationCanceledException">The writing was cancelled</exception>
        private protected static async Task WriteToStreamAsync(byte[] content, Stream output, CancellationToken cancellationToken)
        {
            try
            {
                await output.WriteAsync(content, 0, content.Length, cancellationToken).ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                throw new ConversionException(ConversionError.OutputFailed,
                    string.Format(CultureInfo.CurrentCulture, Messages.OutputFailed, Messages.OutputStreamName, ex.Message), ex);
            }
        }

        /// <summary>
        /// Writes the output of a conversion to a file, replacing an existing file; a file partially written because of an error
        /// is deleted
        /// </summary>
        /// <param name="content">Content of the output</param>
        /// <param name="outputPath">Path of the file</param>
        /// <returns>Task completed when the file is written</returns>
        /// <exception cref="ConversionException">The file could not be written (<see cref="ConversionError.OutputFailed"/>)</exception>
        /// <remarks>
        /// The writing is not cancelled: once the output exists, the file is written in full.
        /// </remarks>
        private protected static async Task WriteToFileAsync(byte[] content, string outputPath)
        {
            var created = false;

            try
            {
                using (var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, FILEBUFFERSIZE, true))
                {
                    created = true;
                    await stream.WriteAsync(content, 0, content.Length).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                if (created)
                {
                    DeleteFile(outputPath);
                }

                throw new ConversionException(ConversionError.OutputFailed,
                    string.Format(CultureInfo.CurrentCulture, Messages.OutputFailed, outputPath, ex.Message), ex);
            }
        }

        /// <summary>
        /// Deletes a file partially written
        /// </summary>
        /// <param name="path">Path of the file</param>
        private static void DeleteFile(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
                // The file cannot be deleted either: the error of the writing is the one reported
            }
        }

        #endregion

        #region Event raising

        /// <summary>
        /// Raises <see cref="Message"/>
        /// </summary>
        /// <param name="level">Level of the message</param>
        /// <param name="message">Localized text of the message</param>
        private protected void OnMessage(MessageLevel level, string message)
            => Message?.Invoke(this, new ConversionMessageEventArgs(level, message));

        /// <summary>
        /// Raises <see cref="PhaseChanged"/> and <see cref="ProgressChanged"/> with no object completed
        /// </summary>
        /// <param name="phase">Phase that starts</param>
        /// <param name="objectCount">Number of objects to process in the phase</param>
        private protected void OnPhaseChanged(ConversionPhase phase, int objectCount)
        {
            PhaseChanged?.Invoke(this, new PhaseChangedEventArgs(phase));
            OnProgressChanged(phase, 0, objectCount);
        }

        /// <summary>
        /// Raises <see cref="ProgressChanged"/>
        /// </summary>
        /// <param name="phase">Current phase</param>
        /// <param name="completedObjects">Number of objects completed in the phase</param>
        /// <param name="totalObjects">Number of objects to process in the phase</param>
        private protected void OnProgressChanged(ConversionPhase phase, int completedObjects, int totalObjects)
            => ProgressChanged?.Invoke(this, new ProgressChangedEventArgs(phase, completedObjects, totalObjects));

        #endregion

        #endregion
    }
}
