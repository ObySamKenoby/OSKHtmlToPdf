using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Prepares a loaded page for the printing, in the order of wkhtmltopdf: user style sheet, scripts of the options,
    /// wait for <c>window.status</c> and JavaScript delay
    /// </summary>
    /// <remarks>
    /// The style sheets and the scripts are injected with the DevTools protocol, so they work also with the JavaScript of the
    /// page disabled. Their errors become warnings: the page is printed as it is.
    /// </remarks>
    internal static class PagePreparation
    {
        #region Constants

        /// <summary>
        /// Expression that reads <c>window.status</c> as a string
        /// </summary>
        private const string WINDOWSTATUSEXPRESSION = "String(window.status)";

        /// <summary>
        /// Interval between two reads of <c>window.status</c>, in milliseconds
        /// </summary>
        private const int WINDOWSTATUSPOLLINGMILLISECONDS = 50;

        #endregion

        #region Methods

        /// <summary>
        /// Applies the options that follow the load event
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="load">Load options of the page: scripts, window status and JavaScript delay</param>
        /// <param name="web">Rendering options of the page: user style sheet</param>
        /// <param name="report">Receives the messages</param>
        /// <param name="cancellationToken">Cancels the preparation, also at the end of the timeout of the conversion</param>
        /// <returns>Task completed when the page is ready to be printed</returns>
        /// <exception cref="OperationCanceledException">The preparation was cancelled</exception>
        public static async Task PrepareAsync(IPage page, LoadOptions load, WebOptions web, Action<MessageLevel, string> report,
            CancellationToken cancellationToken)
        {
            if (web.UserStyleSheet != null)
            {
                await AddUserStyleSheetAsync(page, web.UserStyleSheet, report, cancellationToken).ConfigureAwait(false);
            }

            for (var index = 0; index < load.RunScripts.Count; index++)
            {
                await RunScriptAsync(page, index + 1, load.RunScripts[index], report, cancellationToken).ConfigureAwait(false);
            }

            if (load.WindowStatus != null)
            {
                await WaitForWindowStatusAsync(page, load.WindowStatus, cancellationToken).ConfigureAwait(false);
            }

            if (load.JavaScriptDelay > TimeSpan.Zero)
            {
                // Task.Delay accepts at most int.MaxValue milliseconds (about 24 days)
                var delay = (int)Math.Min(Math.Ceiling(load.JavaScriptDelay.TotalMilliseconds), int.MaxValue);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Gets the URL of a user style sheet that the page requests: an http or https URL, added as a link element
        /// </summary>
        /// <param name="styleSheet">Path or URL of the user style sheet</param>
        /// <returns>Absolute URL; null for a local file, which is read and injected as a style element</returns>
        internal static string? GetUserStyleSheetUrl(string styleSheet)
        {
            string? result = null;

            if (Uri.TryCreate(styleSheet, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                result = uri.AbsoluteUri;
            }

            return result;
        }

        /// <summary>
        /// Adds the user style sheet after the style sheets of the page: a local file is read and injected as a style element,
        /// so it works also for remote pages; an http or https URL is added as a link element
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="styleSheet">Path, relative to the current folder or absolute, or URL of the style sheet</param>
        /// <param name="report">Receives the warning if the style sheet cannot be added</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Task completed when the style sheet is applied</returns>
        /// <exception cref="OperationCanceledException">The operation was cancelled</exception>
        private static async Task AddUserStyleSheetAsync(IPage page, string styleSheet, Action<MessageLevel, string> report,
            CancellationToken cancellationToken)
        {
            try
            {
                AddTagOptions options;
                var           url = GetUserStyleSheetUrl(styleSheet);

                if (url != null)
                {
                    options = new AddTagOptions { Url = url };
                }
                else
                {
                    // An absolute path is also an absolute URI with the file scheme
                    var path = Uri.TryCreate(styleSheet, UriKind.Absolute, out var uri) && uri.IsFile
                        ? uri.LocalPath
                        : Path.GetFullPath(styleSheet);
                    options = new AddTagOptions { Content = File.ReadAllText(path) };
                }

                await page.AddStyleTagAsync(options).WithCancellationAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.UserStyleSheetFailed, styleSheet, ex.Message));
            }
        }

        /// <summary>
        /// Runs a script of the options in the page; the value of the script is not read, so it can be any object
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="number">Position of the script in the options, from 1</param>
        /// <param name="script">JavaScript code</param>
        /// <param name="report">Receives the warning if the script fails</param>
        /// <param name="cancellationToken">Cancels the script</param>
        /// <returns>Task completed when the script, and the promise it returns, are completed</returns>
        /// <exception cref="OperationCanceledException">The script was cancelled</exception>
        private static async Task RunScriptAsync(IPage page, int number, string script, Action<MessageLevel, string> report,
            CancellationToken cancellationToken)
        {
            try
            {
                var handle = await page.EvaluateExpressionHandleAsync(script).WithCancellationAsync(cancellationToken).ConfigureAwait(false);
                await handle.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.RunScriptFailed, number, ex.Message));
            }
        }

        /// <summary>
        /// Waits until <c>window.status</c> has the given value, reading it periodically; the wait ends only with the timeout of
        /// the conversion or with the cancellation
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="expected">Value to wait for</param>
        /// <param name="cancellationToken">Ends the wait</param>
        /// <returns>Task completed when <c>window.status</c> has the value</returns>
        /// <exception cref="OperationCanceledException">The wait was cancelled</exception>
        private static async Task WaitForWindowStatusAsync(IPage page, string expected, CancellationToken cancellationToken)
        {
            var ready = false;

            while (!ready)
            {
                try
                {
                    var status = await page.EvaluateExpressionAsync<string>(WINDOWSTATUSEXPRESSION)
                        .WithCancellationAsync(cancellationToken).ConfigureAwait(false);

                    ready = status == expected;
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    // The page is navigating and its execution context changes: the value is read again at the next attempt
                }

                if (!ready)
                {
                    await Task.Delay(WINDOWSTATUSPOLLINGMILLISECONDS, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        #endregion
    }
}
