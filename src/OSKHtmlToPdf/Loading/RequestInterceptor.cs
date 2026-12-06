using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Single handler of the intercepted requests of a tab: answers the main request with the HTML in memory, or sends it with
    /// the POST body and the headers of the object, blocks the local files outside the allowed paths and, when the images are
    /// not loaded, the images; answers the authentication challenges of the origin of the document with the credentials of the
    /// object, and those of the proxy with the credentials of the proxy of the conversion
    /// </summary>
    /// <remarks>
    /// A request can be resolved only once: every rule is therefore decided here, by a single handler. The interception uses the
    /// Fetch domain of the DevTools protocol on a session of its own of the tab, instead of the interception of PuppeteerSharp:
    /// with that one active, PuppeteerSharp answers every authentication challenge itself, with the same credentials for every
    /// host, and sends the POST data as UTF-8 text, which alters the bytes of the files. The interception is active only when a
    /// rule needs it (<see cref="Create"/>); the headers propagated to every request are set on the tab without interception.
    /// </remarks>
    internal sealed class RequestInterceptor
    {
        #region Constants

        /// <summary>
        /// Content type of the HTML in memory, always served in UTF-8
        /// </summary>
        private const string HTMLCONTENTTYPE = "text/html; charset=utf-8";

        /// <summary>
        /// Scheme of the local files, at the start of their URL
        /// </summary>
        private const string FILESCHEMEPREFIX = "file:";

        /// <summary>
        /// Status of the answer with the HTML in memory
        /// </summary>
        private const int OKSTATUS = 200;

        /// <summary>
        /// Method of the main request with POST fields
        /// </summary>
        private const string POSTMETHOD = "POST";

        /// <summary>
        /// Header of the type of the body
        /// </summary>
        private const string CONTENTTYPEHEADER = "Content-Type";

        /// <summary>
        /// Methods and events of the Fetch domain of the DevTools protocol
        /// </summary>
        private const string FETCHENABLE           = "Fetch.enable";
        private const string FETCHCONTINUEREQUEST  = "Fetch.continueRequest";
        private const string FETCHFULFILLREQUEST   = "Fetch.fulfillRequest";
        private const string FETCHFAILREQUEST      = "Fetch.failRequest";
        private const string FETCHCONTINUEWITHAUTH = "Fetch.continueWithAuth";
        private const string FETCHREQUESTPAUSED    = "Fetch.requestPaused";
        private const string FETCHAUTHREQUIRED     = "Fetch.authRequired";

        /// <summary>
        /// Values of the Fetch domain: pattern of every URL, reasons of the blocked requests, source of the challenges of a proxy
        /// </summary>
        private const string ALLURLSPATTERN        = "*";
        private const string ACCESSDENIEDREASON    = "AccessDenied";
        private const string BLOCKEDBYCLIENTREASON = "BlockedByClient";
        private const string PROXYCHALLENGESOURCE  = "Proxy";
        private const string SERVERCHALLENGESOURCE = "Server";

        /// <summary>
        /// Separator between the source and the identifier of the request in the keys of the answered challenges
        /// </summary>
        private const string CHALLENGEKEYSEPARATOR = ":";

        #endregion

        #region Fields

        /// <summary>
        /// Serializes the creation of the sessions of the tabs in the process: PuppeteerSharp 25.18.1 records the sessions being
        /// attached in a list of the connection without synchronization, and two sessions created together, in the tabs loaded
        /// at the same time or in conversions running together, corrupt it (<see cref="ArgumentOutOfRangeException"/> from
        /// <c>Connection.CreateSessionAsync</c>, verified in step 2 of intervention 014)
        /// </summary>
        private static readonly SemaphoreSlim _sessionLock = new SemaphoreSlim(1, 1);

        private readonly string?                              _documentHtml;
        private readonly IReadOnlyDictionary<string, string>? _mainHeaders;
        private readonly PostBody?                            _postBody;
        private readonly string?                              _userName;
        private readonly string?                              _password;
        private readonly string?                              _proxyUserName;
        private readonly string?                              _proxyPassword;
        private readonly LocalFileAccess?                     _fileAccess;
        private readonly bool                                 _blockImages;
        private readonly string                               _description;
        private readonly Action<MessageLevel, string>         _report;
        private readonly ConcurrentDictionary<string, bool>   _reportedPaths;
        private readonly ConcurrentDictionary<string, bool>   _blockedRequests;
        private readonly ConcurrentDictionary<string, bool>   _documentOrigins;
        private readonly ConcurrentDictionary<string, bool>   _answeredChallenges;
        private          int                                  _mainRequestSeen;
        private          string?                              _mainNetworkId;
        private          ICDPSession?                         _session;

        #endregion

        #region Constructors

        /// <summary>
        /// Prepares the rules of the interception of a document
        /// </summary>
        /// <param name="documentHtml">HTML with which the main request is answered; null to let the main request go on</param>
        /// <param name="mainHeaders">Headers added to the main request; null for none</param>
        /// <param name="postBody">Body sent with the POST method on the main request; null for the GET method</param>
        /// <param name="userName">User name given to the authentication challenges of the origin of the document; null for none</param>
        /// <param name="password">Password given with the user name; null for an empty password</param>
        /// <param name="proxyUserName">User name given to the authentication challenges of the proxy; null for none</param>
        /// <param name="proxyPassword">Password given with the user name of the proxy; null for an empty password</param>
        /// <param name="fileAccess">Access to the local files; null when every local file can be read</param>
        /// <param name="blockImages">Blocks the requests of the images</param>
        /// <param name="description">Description of the document, for the warnings</param>
        /// <param name="report">Receives the warnings</param>
        internal RequestInterceptor(string? documentHtml, IReadOnlyDictionary<string, string>? mainHeaders, PostBody? postBody,
            string? userName, string? password, string? proxyUserName, string? proxyPassword, LocalFileAccess? fileAccess,
            bool blockImages, string description, Action<MessageLevel, string> report)
        {
            _documentHtml       = documentHtml;
            _mainHeaders        = mainHeaders;
            _postBody           = postBody;
            _userName           = userName;
            _password           = password;
            _proxyUserName      = proxyUserName;
            _proxyPassword      = proxyPassword;
            _fileAccess         = fileAccess;
            _blockImages        = blockImages;
            _description        = description;
            _report             = report;
            _reportedPaths      = new ConcurrentDictionary<string, bool>(LocalFileAccess.PlatformComparison == StringComparison.Ordinal
                                      ? StringComparer.Ordinal
                                      : StringComparer.OrdinalIgnoreCase);
            _blockedRequests    = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
            _documentOrigins    = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            _answeredChallenges = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
            _mainRequestSeen    = 0;
            _mainNetworkId      = null;
            _session            = null;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Creates the interception of a document, if one of its rules is needed: HTML in memory or file with encoding, headers
        /// of the object only on the main request of a web page, POST fields, credentials of the site or of the proxy, local
        /// document with limited access to the local files, images not loaded
        /// </summary>
        /// <param name="source">Origin of the document</param>
        /// <param name="requests">Request options of the document</param>
        /// <param name="postBody">Body of the POST request of the object, prepared at the start of the conversion; null for none</param>
        /// <param name="proxy">Validated proxy of the conversion, with its credentials; null for the settings of the system</param>
        /// <param name="report">Receives the warnings of the requests</param>
        /// <returns>Interception of the document; null if no rule needs it</returns>
        /// <exception cref="IOException">The file with encoding cannot be read</exception>
        /// <exception cref="UnauthorizedAccessException">The file with encoding cannot be read</exception>
        /// <exception cref="ArgumentException">An allowed path is not valid</exception>
        internal static RequestInterceptor? Create(HtmlSource source, RequestOptions requests, PostBody? postBody,
            ProxyOptions? proxy, Action<MessageLevel, string> report)
        {
            RequestInterceptor?         result       = null;
            string?                     documentHtml = null;
            Dictionary<string, string>? mainHeaders  = null;
            LocalFileAccess?            fileAccess   = null;

            // The credentials of a direct connection have no proxy to answer
            var proxyUserName = proxy?.Server != null ? proxy.UserName : null;

            if (IsServedFromMemory(source))
            {
                documentHtml = source.Kind == HtmlSourceKind.File ? File.ReadAllText(source.FilePath!, source.Encoding!) : source.Html!;
            }

            // The POST replaces the main request, so the headers of the object are added to it also when they are propagated
            if (requests.Headers.Count > 0 && (!requests.PropagateHeaders || postBody != null) && IsWebUrl(source))
            {
                mainHeaders = new Dictionary<string, string>(requests.Headers, StringComparer.OrdinalIgnoreCase);
            }

            var isLocalDocument = new Uri(PageLoader.GetDocumentUrl(source)).IsFile;

            if (isLocalDocument && !requests.LocalFileAccess)
            {
                fileAccess = new LocalFileAccess(requests, LocalFileAccess.GetDocumentFolder(source));
            }

            if (documentHtml != null || mainHeaders != null || postBody != null || requests.UserName != null || proxyUserName != null
                || fileAccess != null || !requests.LoadImages)
            {
                result = new RequestInterceptor(documentHtml, mainHeaders, postBody, requests.UserName, requests.Password,
                    proxyUserName, proxyUserName != null ? proxy!.Password : null, fileAccess, !requests.LoadImages,
                    source.ToString(), report);
            }

            return result;
        }

        /// <summary>
        /// Activates the interception on a new session of the tab, before the navigation; the session ends with the tab
        /// </summary>
        /// <param name="page">Tab of the document</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Task completed when the interception is active</returns>
        internal async Task AttachAsync(IPage page, CancellationToken cancellationToken)
        {
            Task<ICDPSession> creation;

            await _sessionLock.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                creation = page.CreateCDPSessionAsync();
            }
            catch (Exception)
            {
                _sessionLock.Release();
                throw;
            }

            // The lock is released when the creation ends, also after the cancellation of the wait, which stays immediate
            _ = creation.ContinueWith(ended => _sessionLock.Release(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

            var session = await creation.WithCancellationAsync(cancellationToken).ConfigureAwait(false);

            _session                 = session;
            session.MessageReceived += OnMessageReceived;

            // The challenges are paused only with credentials: without them Chromium cancels them, as without interception
            var arguments = new
            {
                patterns           = new[] { new { urlPattern = ALLURLSPATTERN } },
                handleAuthRequests = _userName != null || _proxyUserName != null,
            };

            await session.SendAsync(FETCHENABLE, arguments).WithCancellationAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Decides the answer to a request
        /// </summary>
        /// <remarks>
        /// With the images not loaded, an image is blocked before the check of the local files: it would not be loaded in any
        /// case, so a local image outside the allowed paths gives no warning. The other resources outside the allowed paths are
        /// blocked with the warning.
        /// </remarks>
        /// <param name="isMainRequest">The request is the main request of the document: its first document request</param>
        /// <param name="resourceType">Type of the resource requested</param>
        /// <param name="url">URL of the request</param>
        /// <returns>Answer to the request</returns>
        internal InterceptionAction Decide(bool isMainRequest, ResourceType resourceType, string url)
        {
            InterceptionAction result;

            if (isMainRequest)
            {
                if (_documentHtml != null)
                {
                    result = InterceptionAction.RespondWithDocument;
                }
                else if (_postBody != null)
                {
                    result = InterceptionAction.ContinueWithPost;
                }
                else if (_mainHeaders != null)
                {
                    result = InterceptionAction.ContinueWithHeaders;
                }
                else
                {
                    result = InterceptionAction.Continue;
                }
            }
            else if (_blockImages && resourceType == ResourceType.Image)
            {
                result = InterceptionAction.BlockImage;
            }
            else if (_fileAccess != null && !IsFileAllowed(_fileAccess, url))
            {
                result = InterceptionAction.BlockFile;
            }
            else
            {
                result = InterceptionAction.Continue;
            }

            return result;
        }

        /// <summary>
        /// Records the URL of a request of the document itself, the main request or one of its redirections: its origin receives
        /// the credentials of the object
        /// </summary>
        /// <param name="url">URL of the request</param>
        internal void RegisterDocumentUrl(string url)
        {
            var origin = GetOrigin(url);

            if (origin != null)
            {
                _documentOrigins.TryAdd(origin, true);
            }
        }

        /// <summary>
        /// Decides the answer to an authentication challenge: the credentials of the object are given only to a server with the
        /// origin of the document (<see cref="RegisterDocumentUrl"/>), those of the proxy only to the proxy, each only once for
        /// each request, so wrong credentials do not loop; any other challenge is cancelled
        /// </summary>
        /// <param name="requestId">Identifier of the paused request</param>
        /// <param name="isProxy">The challenge comes from a proxy</param>
        /// <param name="origin">Origin of the challenge, for example <c>https://example.com:8443</c></param>
        /// <returns>Answer to the challenge</returns>
        internal AuthenticationAction DecideAuthentication(string requestId, bool isProxy, string origin)
        {
            bool isAllowed;

            if (isProxy)
            {
                isAllowed = _proxyUserName != null;
            }
            else
            {
                var challengeOrigin = GetOrigin(origin);

                isAllowed = _userName != null && challengeOrigin != null && _documentOrigins.ContainsKey(challengeOrigin);
            }

            // The same request can receive the challenge of the proxy and then the one of the server
            var challengeKey = (isProxy ? PROXYCHALLENGESOURCE : SERVERCHALLENGESOURCE) + CHALLENGEKEYSEPARATOR + requestId;

            return isAllowed && _answeredChallenges.TryAdd(challengeKey, true)
                       ? AuthenticationAction.ProvideCredentials
                       : AuthenticationAction.CancelAuth;
        }

        /// <summary>
        /// Records a request blocked by the interception, so that the <see cref="ResourceErrorTracker"/> does not consider it
        /// an error of a resource; it is recorded before the request is aborted, so before its failure is reported
        /// </summary>
        /// <param name="requestId">Identifier of the request in the network events; null if Chromium does not give it</param>
        internal void RegisterBlockedRequest(string? requestId)
        {
            if (requestId != null)
            {
                _blockedRequests.TryAdd(requestId, true);
            }
        }

        /// <summary>
        /// Tells whether a request was blocked by the interception
        /// </summary>
        /// <param name="requestId">Identifier of the request</param>
        /// <returns>True for a local file outside the allowed paths or an image not loaded</returns>
        internal bool IsBlocked(string requestId)
            => _blockedRequests.ContainsKey(requestId);

        /// <summary>
        /// Gets the headers of the main request with the headers of the object added; a header of the object replaces the one
        /// of the browser with the same name
        /// </summary>
        /// <param name="requestHeaders">Headers of the request sent by the browser</param>
        /// <returns>Headers to send</returns>
        internal Dictionary<string, string> GetMainRequestHeaders(IReadOnlyDictionary<string, string>? requestHeaders)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (requestHeaders != null)
            {
                foreach (var header in requestHeaders)
                {
                    result[header.Key] = header.Value;
                }
            }

            if (_mainHeaders != null)
            {
                foreach (var header in _mainHeaders)
                {
                    result[header.Key] = header.Value;
                }
            }

            return result;
        }

        /// <summary>
        /// Gets the origin of an http or https URL: scheme, host and port, without the default port of the scheme
        /// </summary>
        /// <param name="url">Absolute URL, or origin</param>
        /// <returns>Origin; null for another scheme or a URL that is not valid</returns>
        private static string? GetOrigin(string url)
        {
            string? result = null;

            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                result = uri.GetLeftPart(UriPartial.Authority);
            }

            return result;
        }

        /// <summary>
        /// Tells whether the document of an origin is served by the converter instead of the browser: HTML in memory, or a
        /// file decoded with the given encoding
        /// </summary>
        /// <param name="source">Origin of the HTML</param>
        /// <returns>True if the main request is answered with the HTML read by the converter</returns>
        private static bool IsServedFromMemory(HtmlSource source)
            => source.Kind == HtmlSourceKind.Html || (source.Kind == HtmlSourceKind.File && source.Encoding != null);

        /// <summary>
        /// Tells whether the origin is an http or https URL loaded by the browser
        /// </summary>
        /// <param name="source">Origin of the HTML</param>
        /// <returns>True for an origin <see cref="HtmlSourceKind.Url"/> with the http or https scheme</returns>
        private static bool IsWebUrl(HtmlSource source)
            => source.Kind == HtmlSourceKind.Url && (source.Url!.Scheme == Uri.UriSchemeHttp || source.Url.Scheme == Uri.UriSchemeHttps);

        /// <summary>
        /// Tells whether the URL of a request can be read by the document: any URL that is not a local file, or a local file
        /// allowed by the access of the document
        /// </summary>
        /// <param name="fileAccess">Access of the document to the local files</param>
        /// <param name="url">URL of the request</param>
        /// <returns>False for a local file outside the allowed paths, or with a URL that is not valid</returns>
        private static bool IsFileAllowed(LocalFileAccess fileAccess, string url)
        {
            bool result;

            if (url.StartsWith(FILESCHEMEPREFIX, StringComparison.OrdinalIgnoreCase))
            {
                result = Uri.TryCreate(url, UriKind.Absolute, out var uri) && fileAccess.IsAllowed(uri);
            }
            else
            {
                result = true;
            }

            return result;
        }

        /// <summary>
        /// Gets the path of a blocked local file, for the warning
        /// </summary>
        /// <param name="url">URL of the request</param>
        /// <returns>Normalized full path; the URL if it is not a valid path</returns>
        private static string GetBlockedPath(string url)
        {
            string? result = null;

            if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                result = LocalFileAccess.GetLocalPath(uri);
            }

            return result ?? url;
        }

        /// <summary>
        /// Converts headers to the form of the protocol: a list of name and value
        /// </summary>
        /// <param name="headers">Headers, name → value</param>
        /// <returns>Headers of the protocol</returns>
        private static object[] ToProtocolHeaders(IReadOnlyDictionary<string, string> headers)
            => headers.Select(header => (object)new { name = header.Key, value = header.Value }).ToArray();

        /// <summary>
        /// Reports a blocked local file once for the document: the copies of the strips of a header or footer, for example,
        /// request it again
        /// </summary>
        /// <param name="url">URL of the request</param>
        private void ReportBlockedFile(string url)
        {
            var path = GetBlockedPath(url);

            if (_reportedPaths.TryAdd(path, true))
            {
                PageLoader.ReportSafely(_report, MessageLevel.Warning,
                    string.Format(CultureInfo.CurrentCulture, Messages.FileAccessBlocked, _description, path));
            }
        }

        /// <summary>
        /// Receives the events of the session of the interception: paused requests and authentication challenges
        /// </summary>
        /// <param name="sender">Session</param>
        /// <param name="e">Event of the protocol</param>
        private async void OnMessageReceived(object? sender, MessageEventArgs e)
        {
            try
            {
                if (e.MessageData is JsonElement parameters)
                {
                    if (e.MessageID == FETCHREQUESTPAUSED)
                    {
                        await HandleRequestAsync(PausedRequest.FromJson(parameters)).ConfigureAwait(false);
                    }
                    else if (e.MessageID == FETCHAUTHREQUIRED)
                    {
                        await HandleChallengeAsync(parameters).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception)
            {
                // An exception in an async void handler would end the process; a request not resolved because the page was
                // closed in the meantime has no consequences
            }
        }

        /// <summary>
        /// Handles a paused request of the tab, resolving it once with the answer of <see cref="Decide"/>
        /// </summary>
        /// <param name="request">Paused request</param>
        /// <returns>Task completed when the request is resolved</returns>
        private async Task HandleRequestAsync(PausedRequest request)
        {
            var session    = _session!;
            var isDocument = request.ResourceType == ResourceType.Document;

            // The first document request is the document: comparing the URLs would depend on how Chromium escapes them
            var isMainRequest = isDocument && Interlocked.CompareExchange(ref _mainRequestSeen, 1, 0) == 0;

            if (isMainRequest)
            {
                Volatile.Write(ref _mainNetworkId, request.NetworkId);
            }

            // A redirection of the main request keeps its network identifier: its origin is an origin of the document too
            if (isMainRequest || (isDocument && request.NetworkId != null && request.NetworkId == Volatile.Read(ref _mainNetworkId)))
            {
                RegisterDocumentUrl(request.Url);
            }

            switch (Decide(isMainRequest, request.ResourceType, request.Url))
            {
                case InterceptionAction.RespondWithDocument:
                    await session.SendAsync(FETCHFULFILLREQUEST, new
                    {
                        requestId       = request.RequestId,
                        responseCode    = OKSTATUS,
                        responseHeaders = ToProtocolHeaders(new Dictionary<string, string> { [CONTENTTYPEHEADER] = HTMLCONTENTTYPE }),
                        body            = Convert.ToBase64String(Encoding.UTF8.GetBytes(_documentHtml!)),
                    }).ConfigureAwait(false);
                    break;

                case InterceptionAction.ContinueWithPost:
                    await session.SendAsync(FETCHCONTINUEREQUEST, CreatePostArguments(request)).ConfigureAwait(false);
                    break;

                case InterceptionAction.ContinueWithHeaders:
                    await session.SendAsync(FETCHCONTINUEREQUEST, new
                    {
                        requestId = request.RequestId,
                        headers   = ToProtocolHeaders(GetMainRequestHeaders(request.Headers)),
                    }).ConfigureAwait(false);
                    break;

                case InterceptionAction.BlockFile:
                    RegisterBlockedRequest(request.NetworkId);
                    ReportBlockedFile(request.Url);
                    await session.SendAsync(FETCHFAILREQUEST, new { requestId = request.RequestId, errorReason = ACCESSDENIEDREASON })
                        .ConfigureAwait(false);
                    break;

                case InterceptionAction.BlockImage:
                    RegisterBlockedRequest(request.NetworkId);
                    await session.SendAsync(FETCHFAILREQUEST, new { requestId = request.RequestId, errorReason = BLOCKEDBYCLIENTREASON })
                        .ConfigureAwait(false);
                    break;

                default:
                    await session.SendAsync(FETCHCONTINUEREQUEST, new { requestId = request.RequestId }).ConfigureAwait(false);
                    break;
            }
        }

        /// <summary>
        /// Creates the arguments that send the main request with the POST method: the body as bytes encoded in Base64, which
        /// reach the server unchanged also for binary files, its type and the headers of the object
        /// </summary>
        /// <param name="request">Main request</param>
        /// <returns>Arguments of <c>Fetch.continueRequest</c></returns>
        private object CreatePostArguments(PausedRequest request)
        {
            var headers = GetMainRequestHeaders(request.Headers);

            headers[CONTENTTYPEHEADER] = _postBody!.ContentType;

            return new
            {
                requestId = request.RequestId,
                method    = POSTMETHOD,
                postData  = Convert.ToBase64String(_postBody.Content),
                headers   = ToProtocolHeaders(headers),
            };
        }

        /// <summary>
        /// Answers an authentication challenge with the answer of <see cref="DecideAuthentication"/>
        /// </summary>
        /// <param name="parameters">Parameters of the event <c>Fetch.authRequired</c></param>
        /// <returns>Task completed when the challenge is answered</returns>
        private async Task HandleChallengeAsync(JsonElement parameters)
        {
            object answer;
            var    requestId = parameters.GetProperty("requestId").GetString()!;
            var    challenge = parameters.GetProperty("authChallenge");
            var    isProxy   = challenge.TryGetProperty("source", out var source) && source.GetString() == PROXYCHALLENGESOURCE;
            var    origin    = challenge.GetProperty("origin").GetString() ?? string.Empty;

            if (DecideAuthentication(requestId, isProxy, origin) == AuthenticationAction.ProvideCredentials)
            {
                answer = new
                {
                    response = nameof(AuthenticationAction.ProvideCredentials),
                    username = isProxy ? _proxyUserName : _userName,
                    password = (isProxy ? _proxyPassword : _password) ?? string.Empty,
                };
            }
            else
            {
                answer = new { response = nameof(AuthenticationAction.CancelAuth) };
            }

            await _session!.SendAsync(FETCHCONTINUEWITHAUTH, new { requestId, authChallengeResponse = answer }).ConfigureAwait(false);
        }

        #endregion
    }
}
