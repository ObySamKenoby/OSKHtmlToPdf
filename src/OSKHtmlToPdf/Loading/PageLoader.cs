using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Loads the page of an object, or the document of a header or footer, in a new tab of a browser context: settings applied
    /// before the navigation, navigation by kind of origin and handling of the load errors
    /// </summary>
    internal static class PageLoader
    {
        #region Constants

        /// <summary>
        /// Value of the timeouts of PuppeteerSharp that disables them: the conversion has its own overall timeout
        /// </summary>
        private const int NOTIMEOUT = 0;

        /// <summary>
        /// Device scale factor of the documents of a PDF: a CSS pixel is a pixel of the window, the zoom of the PDF is the scale
        /// of the printing
        /// </summary>
        internal const double DEFAULTDEVICESCALEFACTOR = 1;

        /// <summary>
        /// First HTTP status considered a load error
        /// </summary>
        private const int FIRSTERRORSTATUS = 400;

        /// <summary>
        /// Name of the fictitious document of the HTML in memory, in its base folder
        /// </summary>
        private const string INMEMORYDOCUMENTNAME = "oskhtmltopdf-document.html";

        /// <summary>
        /// Fictitious URL of the HTML in memory without base location: the host .invalid never resolves, so relative resources
        /// are not found, absolute ones are loaded and the page cannot read local files
        /// </summary>
        private const string NOBASEDOCUMENTURL = NOBASEORIGIN + "/" + INMEMORYDOCUMENTNAME;

        /// <summary>
        /// Origin of the fictitious URL of the HTML in memory without base location
        /// </summary>
        internal const string NOBASEORIGIN = "http://oskhtmltopdf.invalid";

        /// <summary>
        /// Command of the DevTools protocol that ignores the certificate errors of a tab
        /// </summary>
        private const string SETIGNORECERTIFICATEERRORS = "Security.setIgnoreCertificateErrors";

        /// <summary>
        /// Network error code of Chromium at the start of the message of a navigation error (e.g. <c>net::ERR_FILE_NOT_FOUND</c>)
        /// </summary>
        private const string NETWORKERRORPATTERN = @"^net::ERR_[A-Z0-9_]+";

        #endregion

        #region Methods

        /// <summary>
        /// Opens a new tab in the context, loads the page of the object and prepares it for the printing
        /// (<see cref="PagePreparation"/>)
        /// </summary>
        /// <param name="context">Isolated browser context of the conversion, closed by the caller</param>
        /// <param name="document">Options of the document: size of the viewport and network options</param>
        /// <param name="pageObject">Object to load: a page or a cover, with its origin; a table of contents is loaded with the
        /// origin generated from the outline, with the other overload</param>
        /// <param name="postBody">Body of the POST request of the object, prepared at the start of the conversion; null for none</param>
        /// <param name="report">Receives the messages of the loading</param>
        /// <param name="cancellationToken">Cancels the loading</param>
        /// <returns>Loaded page, whose tab stays open; null if the page was skipped because of a load error, of the page or of
        /// one of its resources, with its tab closed</returns>
        /// <exception cref="ConversionException">
        /// The page, or one of its resources, could not be loaded and the error handling is
        /// <see cref="LoadErrorHandling.Abort"/> (<see cref="ConversionError.LoadFailed"/>)
        /// </exception>
        /// <exception cref="OperationCanceledException">The loading was cancelled</exception>
        public static Task<IPage?> LoadAsync(IBrowserContext context, PdfDocumentOptions document, PdfObjectOptions pageObject,
            PostBody? postBody, Action<MessageLevel, string> report, CancellationToken cancellationToken)
            => LoadAsync(context, pageObject.Source!, pageObject.Load, pageObject.Web, pageObject.Requests, postBody,
                document.Network, document.ViewportSize, DEFAULTDEVICESCALEFACTOR, report, cancellationToken);

        /// <summary>
        /// Opens a new tab in the context, loads a document with explicit origin and options and prepares it for the printing
        /// (<see cref="PagePreparation"/>); used for the objects and for the documents of their headers and footers
        /// </summary>
        /// <param name="context">Isolated browser context of the conversion, closed by the caller</param>
        /// <param name="source">Origin of the document</param>
        /// <param name="load">Load options: JavaScript delay, scripts, window status, console messages and error handling</param>
        /// <param name="web">Rendering options: JavaScript, media type and user style sheet</param>
        /// <param name="requests">Request options: headers, credentials, access to the local files and images</param>
        /// <param name="postBody">Body of the POST request of an object, prepared at the start of the conversion; null for none,
        /// always for the documents of the headers and footers</param>
        /// <param name="network">Network options of the conversion: certificate errors and credentials of the proxy</param>
        /// <param name="viewport">Size of the browser window for the screen layout of the document, in CSS pixels</param>
        /// <param name="deviceScaleFactor">Pixels of the window in a CSS pixel: <see cref="DEFAULTDEVICESCALEFACTOR"/> for the
        /// documents of a PDF, the zoom for an image; set before the navigation, so the scripts of the page see the final
        /// window</param>
        /// <param name="report">Receives the messages of the loading</param>
        /// <param name="cancellationToken">Cancels the loading</param>
        /// <returns>Loaded page, whose tab stays open; null if the document was skipped because of a load error, of the
        /// document or of one of its resources, with its tab closed</returns>
        /// <exception cref="ConversionException">
        /// The document, or one of its resources, could not be loaded and the error handling is
        /// <see cref="LoadErrorHandling.Abort"/> (<see cref="ConversionError.LoadFailed"/>)
        /// </exception>
        /// <exception cref="OperationCanceledException">The loading was cancelled</exception>
        public static async Task<IPage?> LoadAsync(IBrowserContext context, HtmlSource source, LoadOptions load, WebOptions web,
            RequestOptions requests, PostBody? postBody, NetworkOptions network, ViewportSize viewport, double deviceScaleFactor,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            IPage? result;
            var    page    = await context.NewPageAsync().WithCancellationAsync(cancellationToken).ConfigureAwait(false);
            var    tracker = new ResourceErrorTracker(web.UserStyleSheet != null ? PagePreparation.GetUserStyleSheetUrl(web.UserStyleSheet) : null);

            page.DefaultTimeout           = NOTIMEOUT;
            page.DefaultNavigationTimeout = NOTIMEOUT;
            AddDiagnosticHandlers(page, load, report);

            await ApplySettingsAsync(page, viewport, deviceScaleFactor, web, requests, network, cancellationToken)
                .ConfigureAwait(false);

            var error = await NavigateAsync(page, source, web, requests, postBody, network.Proxy, tracker, report, cancellationToken)
                .ConfigureAwait(false);

            if (error == null)
            {
                result = page;
            }
            else
            {
                result = HandleLoadError(page, source, load, error, report);
            }

            if (result != null)
            {
                // The resources requested until the end of the preparation, also during the JavaScript delay, are tracked
                await PagePreparation.PrepareAsync(result, load, web, report, cancellationToken).ConfigureAwait(false);
                result = HandleResourceErrors(result, source, load, tracker.Stop(), report);
            }
            else
            {
                tracker.Stop();
            }

            if (result == null)
            {
                // The skipped document is not printed: its tab is closed right away instead of at the end of the conversion
                await CloseAsync(page).ConfigureAwait(false);
            }

            return result;
        }

        /// <summary>
        /// Closes the tab of a page; a tab already closed, or a browser already ended, is ignored
        /// </summary>
        /// <param name="page">Page to close</param>
        /// <returns>Task completed when the tab is closed</returns>
        public static async Task CloseAsync(IPage page)
        {
            try
            {
                await page.CloseAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                // Nothing else to release: the browser context of the conversion is closed at the end in any case
            }
        }

        /// <summary>
        /// Reports the console messages and the unhandled errors of the page as warnings, when the debug of JavaScript is active
        /// </summary>
        /// <param name="page">Page</param>
        /// <param name="load">Load options of the document</param>
        /// <param name="report">Receives the messages</param>
        private static void AddDiagnosticHandlers(IPage page, LoadOptions load, Action<MessageLevel, string> report)
        {
            if (load.DebugJavaScript)
            {
                page.Console += (sender, e) => ReportSafely(report, MessageLevel.Warning,
                    string.Format(CultureInfo.CurrentCulture, Messages.JavaScriptConsoleMessage, e.Message.Type, e.Message.Text));
                page.PageError += (sender, e) => ReportSafely(report, MessageLevel.Warning,
                    string.Format(CultureInfo.CurrentCulture, Messages.JavaScriptError, e.Message));
            }
        }

        /// <summary>
        /// Applies the settings that must precede the navigation: JavaScript, viewport, media type, headers propagated to
        /// every request and certificate errors
        /// </summary>
        /// <param name="page">Page</param>
        /// <param name="viewportSize">Size of the browser window in CSS pixels</param>
        /// <param name="deviceScaleFactor">Pixels of the window in a CSS pixel</param>
        /// <param name="web">Rendering options of the document</param>
        /// <param name="requests">Request options of the document</param>
        /// <param name="network">Network options of the conversion</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Task completed when the settings are applied</returns>
        private static async Task ApplySettingsAsync(IPage page, ViewportSize viewportSize, double deviceScaleFactor, WebOptions web,
            RequestOptions requests, NetworkOptions network, CancellationToken cancellationToken)
        {
            var viewport = CreateViewport(viewportSize.Width, viewportSize.Height, deviceScaleFactor);

            await page.SetJavaScriptEnabledAsync(web.EnableJavaScript).WithCancellationAsync(cancellationToken).ConfigureAwait(false);
            await page.SetViewportAsync(viewport).WithCancellationAsync(cancellationToken).ConfigureAwait(false);
            await page.EmulateMediaTypeAsync(GetMediaType(web)).WithCancellationAsync(cancellationToken).ConfigureAwait(false);

            // The headers only on the main request are added by the interception (RequestInterceptor)
            if (requests.PropagateHeaders && requests.Headers.Count > 0)
            {
                var headers = new Dictionary<string, string>(requests.Headers, StringComparer.OrdinalIgnoreCase);

                await page.SetExtraHttpHeadersAsync(headers).WithCancellationAsync(cancellationToken).ConfigureAwait(false);
            }

            // The command applies to the tab, with its frames and resources, and not to the other tabs of the browser (verified in
            // step 6 of phase 6): the option of the browser would apply to every conversion
            if (network.IgnoreCertificateErrors)
            {
                await page.Client.SendAsync(SETIGNORECERTIFICATEERRORS, new { ignore = true })
                    .WithCancellationAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Creates the options of the browser window of a tab
        /// </summary>
        /// <param name="width">Width of the window in CSS pixels</param>
        /// <param name="height">Height of the window in CSS pixels</param>
        /// <param name="deviceScaleFactor">Pixels of the window in a CSS pixel</param>
        /// <returns>Options of the window of PuppeteerSharp</returns>
        internal static ViewPortOptions CreateViewport(int width, int height, double deviceScaleFactor)
            => new() { Width = width, Height = height, DeviceScaleFactor = deviceScaleFactor };

        /// <summary>
        /// Gets the media type emulated by the tab: always explicit, because in printing Chromium would apply the print media type
        /// </summary>
        /// <param name="web">Rendering options of the document</param>
        /// <returns>Media type of PuppeteerSharp</returns>
        private static PuppeteerSharp.Media.MediaType GetMediaType(WebOptions web)
            => web.MediaType == MediaType.Print ? PuppeteerSharp.Media.MediaType.Print : PuppeteerSharp.Media.MediaType.Screen;

        /// <summary>
        /// Navigates to the origin and waits for the load event, with the interception of the requests when one of its rules
        /// is needed (<see cref="RequestInterceptor"/>) and the tracking of the errors of the resources
        /// </summary>
        /// <param name="page">Page</param>
        /// <param name="source">Origin of the HTML</param>
        /// <param name="web">Rendering options of the document: media type</param>
        /// <param name="requests">Request options of the document</param>
        /// <param name="postBody">Body of the POST request of the object; null for none</param>
        /// <param name="proxy">Proxy of the conversion, with its credentials; null for the settings of the system</param>
        /// <param name="tracker">Tracking of the errors of the resources, attached to the page before the navigation together
        /// with the interception, whose blocked requests it excludes</param>
        /// <param name="report">Receives the warnings of the requests</param>
        /// <param name="cancellationToken">Cancels the navigation</param>
        /// <returns>Description of the load error; null if the page was loaded</returns>
        private static async Task<string?> NavigateAsync(IPage page, HtmlSource source, WebOptions web, RequestOptions requests,
            PostBody? postBody, ProxyOptions? proxy, ResourceErrorTracker tracker, Action<MessageLevel, string> report,
            CancellationToken cancellationToken)
        {
            string? result = null;

            try
            {
                var documentUrl = GetDocumentUrl(source);
                var interceptor = RequestInterceptor.Create(source, requests, postBody, proxy, report);

                if (interceptor != null)
                {
                    await interceptor.AttachAsync(page, cancellationToken).ConfigureAwait(false);
                }

                tracker.Attach(page, interceptor);

                var response = await page.GoToAsync(documentUrl, WaitUntilNavigation.Load)
                    .WithCancellationAsync(cancellationToken).ConfigureAwait(false);

                // With the session of the interception attached, the page keeps the emulated media type, but Chromium prints
                // with the print media type unless the emulation is applied again after the navigation (verified in step 4 of
                // phase 6)
                if (interceptor != null)
                {
                    await page.EmulateMediaTypeAsync(GetMediaType(web)).WithCancellationAsync(cancellationToken).ConfigureAwait(false);
                }

                if (response != null && (int)response.Status >= FIRSTERRORSTATUS)
                {
                    result = string.Format(CultureInfo.CurrentCulture, Messages.LoadHttpStatus, (int)response.Status);
                }
            }
            catch (NavigationException ex)
            {
                result = GetNavigationError(ex.Message);
            }
            catch (IOException ex)
            {
                // File with encoding that cannot be read
                result = ex.Message;
            }
            catch (UnauthorizedAccessException ex)
            {
                result = ex.Message;
            }
            catch (ArgumentException ex)
            {
                // Allowed path that cannot be resolved against the current directory
                result = ex.Message;
            }

            return result;
        }

        /// <summary>
        /// Gets the description of a navigation error for the messages of the load errors, which already cite the origin of the
        /// document: the network error code of Chromium, without the URL that PuppeteerSharp adds to it, often twice (e.g.
        /// <c>net::ERR_FILE_NOT_FOUND at file:///a.html at file:///a.html</c>); any other message unchanged
        /// </summary>
        /// <param name="message">Message of the navigation error of PuppeteerSharp</param>
        /// <returns>Network error code, or the message if it does not start with one</returns>
        internal static string GetNavigationError(string message)
        {
            var match = Regex.Match(message, NETWORKERRORPATTERN, RegexOptions.CultureInvariant);

            return match.Success ? match.Value : message;
        }

        /// <summary>
        /// Gets the URL to which the page of an origin is navigated: the URL of the origin, the URL of the local file, or the
        /// fictitious URL of the HTML in memory, in its base location if it has one
        /// </summary>
        /// <param name="source">Origin of the HTML</param>
        /// <returns>Absolute URL requested for the document; after the loading the page may have another URL, because of a
        /// redirection</returns>
        public static string GetDocumentUrl(HtmlSource source)
        {
            string result;

            if (source.Kind == HtmlSourceKind.Url)
            {
                result = source.Url!.AbsoluteUri;
            }
            else if (source.Kind == HtmlSourceKind.File)
            {
                result = new Uri(source.FilePath!).AbsoluteUri;
            }
            else if (source.BaseUri != null)
            {
                result = new Uri(source.BaseUri, INMEMORYDOCUMENTNAME).AbsoluteUri;
            }
            else
            {
                result = NOBASEDOCUMENTURL;
            }

            return result;
        }

        /// <summary>
        /// Applies the load error handling of the document
        /// </summary>
        /// <param name="page">Page not loaded</param>
        /// <param name="source">Origin of the document</param>
        /// <param name="load">Load options of the document: error handling</param>
        /// <param name="error">Description of the load error</param>
        /// <param name="report">Receives the messages</param>
        /// <returns>Page to print with <see cref="LoadErrorHandling.Ignore"/>; null with <see cref="LoadErrorHandling.Skip"/></returns>
        /// <exception cref="ConversionException">The error handling is <see cref="LoadErrorHandling.Abort"/></exception>
        private static IPage? HandleLoadError(IPage page, HtmlSource source, LoadOptions load, string error,
            Action<MessageLevel, string> report)
        {
            IPage? result      = null;
            var    description = source.ToString();

            switch (load.ErrorHandling)
            {
                case LoadErrorHandling.Skip:
                    report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.LoadErrorSkipped, description, error));
                    break;

                case LoadErrorHandling.Ignore:
                    report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.LoadErrorIgnored, description, error));
                    result = page;
                    break;

                default:
                    throw new ConversionException(ConversionError.LoadFailed,
                        string.Format(CultureInfo.CurrentCulture, Messages.LoadFailed, description, error));
            }

            return result;
        }

        /// <summary>
        /// Applies the handling of the errors of the resources of a loaded document
        /// (<see cref="LoadOptions.ResourceErrorHandling"/>)
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="source">Origin of the document</param>
        /// <param name="load">Load options of the document: handling of the errors of the resources</param>
        /// <param name="errors">Resources not loaded, in the order of the errors</param>
        /// <param name="report">Receives the messages</param>
        /// <returns>Page to print, with <see cref="LoadErrorHandling.Ignore"/> or without errors; null with
        /// <see cref="LoadErrorHandling.Skip"/></returns>
        /// <exception cref="ConversionException">A resource was not loaded and the handling is
        /// <see cref="LoadErrorHandling.Abort"/></exception>
        internal static IPage? HandleResourceErrors(IPage page, HtmlSource source, LoadOptions load,
            IReadOnlyList<ResourceError> errors, Action<MessageLevel, string> report)
        {
            IPage? result = page;

            if (errors.Count > 0)
            {
                var description = source.ToString();
                var firstError  = string.Format(CultureInfo.CurrentCulture, Messages.ResourceError, errors[0].Url, errors[0].Cause);

                switch (load.ResourceErrorHandling)
                {
                    case LoadErrorHandling.Skip:
                        report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.LoadErrorSkipped, description, firstError));
                        result = null;
                        break;

                    case LoadErrorHandling.Ignore:
                        foreach (var error in errors)
                        {
                            report(MessageLevel.Warning,
                                string.Format(CultureInfo.CurrentCulture, Messages.ResourceLoadFailed, description, error.Url, error.Cause));
                        }
                        break;

                    default:
                        throw new ConversionException(ConversionError.LoadFailed,
                            string.Format(CultureInfo.CurrentCulture, Messages.LoadFailed, description, firstError));
                }
            }

            return result;
        }

        /// <summary>
        /// Reports a message from an event handler of PuppeteerSharp, where an exception of the receiver must not escape
        /// </summary>
        /// <param name="report">Receiver of the messages</param>
        /// <param name="level">Level of the message</param>
        /// <param name="message">Text of the message</param>
        internal static void ReportSafely(Action<MessageLevel, string> report, MessageLevel level, string message)
        {
            try
            {
                report(level, message);
            }
            catch (Exception)
            {
                // The receiver failed: the message is lost, the conversion goes on
            }
        }

        #endregion
    }
}
