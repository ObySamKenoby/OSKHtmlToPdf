using System;
using System.Collections.Generic;
using System.Globalization;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Records the resources of a tab that could not be loaded, from the navigation to the end of the preparation of the page:
    /// network errors (event <see cref="IPage.RequestFailed"/>) and HTTP error statuses (event <see cref="IPage.Response"/>)
    /// </summary>
    /// <remarks>
    /// Only the resources that make up the printed page are tracked (<see cref="IsTrackedType"/>): the requests of the scripts
    /// are handled by the page, the prefetches and the manifests are not printed. The main navigation, handled by the load
    /// error handling of the document, the requests blocked by the <see cref="RequestInterceptor"/>, which have their own
    /// warning or are wanted, the user style sheet, which has its own warning, and the requests cancelled
    /// (<c>net::ERR_ABORTED</c>) are not errors of the resources.
    /// </remarks>
    internal sealed class ResourceErrorTracker
    {
        #region Constants

        /// <summary>
        /// First HTTP status considered an error of a resource
        /// </summary>
        private const int FIRSTERRORSTATUS = 400;

        /// <summary>
        /// Network error of a request cancelled by the page or by the browser, for example an image whose source is changed, a
        /// frame removed or a resource of a document that navigates; it follows also the error status of some resources
        /// </summary>
        private const string ABORTEDERROR = "net::ERR_ABORTED";

        #endregion

        #region Fields

        private readonly object              _lock = new object();
        private readonly List<ResourceError> _errors;
        private readonly HashSet<string>     _recordedRequests;
        private readonly string?             _excludedUrl;
        private          IPage?              _page;
        private          RequestInterceptor? _interceptor;
        private          bool                _stopped;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a tracker without errors, not yet attached to a tab
        /// </summary>
        /// <param name="excludedUrl">URL of a resource whose error has its own warning, the user style sheet; null for none</param>
        public ResourceErrorTracker(string? excludedUrl)
        {
            _errors           = new List<ResourceError>();
            _recordedRequests = new HashSet<string>(StringComparer.Ordinal);
            _excludedUrl      = excludedUrl;
            _page             = null;
            _interceptor      = null;
            _stopped          = false;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Tells whether the errors of a type of resource are tracked: frames, style sheets, scripts, images, fonts, media and
        /// text tracks
        /// </summary>
        /// <param name="resourceType">Type of the resource</param>
        /// <returns>False for the requests of the scripts (<c>fetch</c>, <c>XMLHttpRequest</c>, event sources, web sockets,
        /// beacons and pings), for the manifests and for the other types, among which Chromium puts the prefetches</returns>
        internal static bool IsTrackedType(ResourceType resourceType)
        {
            bool result;

            switch (resourceType)
            {
                case ResourceType.Document:
                case ResourceType.StyleSheet:
                case ResourceType.Script:
                case ResourceType.Image:
                case ResourceType.Img:
                case ResourceType.ImageSet:
                case ResourceType.Media:
                case ResourceType.Font:
                case ResourceType.TextTrack:
                    result = true;
                    break;

                default:
                    result = false;
                    break;
            }

            return result;
        }

        /// <summary>
        /// Starts tracking the errors of the resources of a tab, before the navigation
        /// </summary>
        /// <param name="page">Tab of the document</param>
        /// <param name="interceptor">Interception of the tab, whose blocked requests are not errors; null if the requests are
        /// not intercepted</param>
        public void Attach(IPage page, RequestInterceptor? interceptor)
        {
            _page        = page;
            _interceptor = interceptor;

            page.RequestFailed += OnRequestFailed;
            page.Response      += OnResponse;
        }

        /// <summary>
        /// Stops the tracking at the end of the preparation of the page: the later requests, such as those of the copies of the
        /// strips of a header or of the lazy images requested by the printing, are not tracked
        /// </summary>
        /// <returns>Resources not loaded, once for each URL, in the order of the errors</returns>
        public IReadOnlyList<ResourceError> Stop()
        {
            var result = new List<ResourceError>();
            var urls   = new HashSet<string>(StringComparer.Ordinal);

            if (_page != null)
            {
                _page.RequestFailed -= OnRequestFailed;
                _page.Response      -= OnResponse;
            }

            lock (_lock)
            {
                _stopped = true;

                foreach (var error in _errors)
                {
                    if (urls.Add(error.Url))
                    {
                        result.Add(error);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Records the network error of a request; a cancelled request is not an error
        /// </summary>
        /// <param name="requestId">Identifier of the request</param>
        /// <param name="url">URL of the request</param>
        /// <param name="resourceType">Type of the resource</param>
        /// <param name="isMainNavigation">The request navigates the main frame</param>
        /// <param name="failureText">Network error of Chromium</param>
        internal void RecordFailure(string requestId, string url, ResourceType resourceType, bool isMainNavigation,
            string? failureText)
        {
            var cause = PageLoader.GetNavigationError(failureText ?? string.Empty);

            if (cause != ABORTEDERROR)
            {
                Record(requestId, url, resourceType, isMainNavigation, cause);
            }
        }

        /// <summary>
        /// Records the response of a request, if its status is an error
        /// </summary>
        /// <param name="requestId">Identifier of the request</param>
        /// <param name="url">URL of the request</param>
        /// <param name="resourceType">Type of the resource</param>
        /// <param name="isMainNavigation">The request navigates the main frame</param>
        /// <param name="status">HTTP status of the response</param>
        internal void RecordResponse(string requestId, string url, ResourceType resourceType, bool isMainNavigation, int status)
        {
            if (status >= FIRSTERRORSTATUS)
            {
                Record(requestId, url, resourceType, isMainNavigation,
                    string.Format(CultureInfo.CurrentCulture, Messages.LoadHttpStatus, status));
            }
        }

        /// <summary>
        /// Records the error of a request, if it is the first of a tracked resource not blocked by the interception and not
        /// excluded
        /// </summary>
        /// <param name="requestId">Identifier of the request</param>
        /// <param name="url">URL of the request</param>
        /// <param name="resourceType">Type of the resource</param>
        /// <param name="isMainNavigation">The request navigates the main frame</param>
        /// <param name="cause">Cause of the error</param>
        private void Record(string requestId, string url, ResourceType resourceType, bool isMainNavigation, string cause)
        {
            var isResource = !isMainNavigation && IsTrackedType(resourceType);
            var isBlocked  = _interceptor != null && _interceptor.IsBlocked(requestId);
            var isExcluded = string.Equals(url, _excludedUrl, StringComparison.Ordinal);

            if (isResource && !isBlocked && !isExcluded)
            {
                lock (_lock)
                {
                    // An error status can be followed by a network error of the same request: only the first one is kept
                    if (!_stopped && _recordedRequests.Add(requestId))
                    {
                        _errors.Add(new ResourceError(url, cause));
                    }
                }
            }
        }

        /// <summary>
        /// Tells whether a request navigates the main frame: the document, or a later navigation of the page
        /// </summary>
        /// <param name="request">Request</param>
        /// <returns>True for a navigation request of the main frame, or of a frame already detached</returns>
        private static bool IsMainNavigation(IRequest request)
            => request.IsNavigationRequest && (request.Frame == null || request.Frame.ParentFrame == null);

        /// <summary>
        /// Handles the network error of a request of the tab
        /// </summary>
        /// <param name="sender">Tab</param>
        /// <param name="e">Failed request</param>
        private void OnRequestFailed(object? sender, RequestEventArgs e)
        {
            try
            {
                var request = e.Request;

                RecordFailure(request.Id, request.Url, request.ResourceType, IsMainNavigation(request), request.FailureText);
            }
            catch (Exception)
            {
                // An exception must not escape the event handler of PuppeteerSharp: the error is not recorded
            }
        }

        /// <summary>
        /// Handles a response received by the tab
        /// </summary>
        /// <param name="sender">Tab</param>
        /// <param name="e">Response</param>
        private void OnResponse(object? sender, ResponseCreatedEventArgs e)
        {
            try
            {
                var request = e.Response.Request;

                RecordResponse(request.Id, request.Url, request.ResourceType, IsMainNavigation(request), (int)e.Response.Status);
            }
            catch (Exception)
            {
                // An exception must not escape the event handler of PuppeteerSharp: the error is not recorded
            }
        }

        #endregion
    }
}
