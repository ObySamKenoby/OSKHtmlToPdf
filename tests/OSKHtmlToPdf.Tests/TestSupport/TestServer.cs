using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// HTTP server on the loopback interface for the tests of integration: serves the test pages and the routes with an error
    /// status, without a response, with redirects, authentication and cookies, and records every request it receives (method,
    /// URL, headers, body). A single server is shared by the whole assembly and started on first use
    /// </summary>
    internal sealed class TestServer : IDisposable
    {
        #region Constants

        /// <summary>
        /// Route that answers with the status in its last segment, for example status/404
        /// </summary>
        public const string STATUSROUTE = "status/";

        /// <summary>
        /// Route that never answers, until the server is closed
        /// </summary>
        public const string NORESPONSEROUTE = "no-response";

        /// <summary>
        /// Route that redirects to the path that follows it, for example redirect/Links/second.html to /Links/second.html
        /// </summary>
        public const string REDIRECTROUTE = "redirect/";

        /// <summary>
        /// Route that redirects with the status 303 (See Other) to the path that follows it, for example
        /// see-other/Links/second.html to /Links/second.html
        /// </summary>
        public const string SEEOTHERROUTE = "see-other/";

        /// <summary>
        /// Route with basic authentication, auth/user/password/path: without the credentials in the Authorization header it
        /// answers with the status 401 and a WWW-Authenticate challenge, with them it serves the path that follows
        /// </summary>
        public const string AUTHROUTE = "auth/";

        /// <summary>
        /// Route that sets a session cookie, set-cookie/name/value/path: it adds the header Set-Cookie with name=value, path /
        /// and HttpOnly, then serves the path that follows
        /// </summary>
        public const string SETCOOKIEROUTE = "set-cookie/";

        /// <summary>
        /// Realm of the authentication challenge
        /// </summary>
        public const string AUTHREALM = "OSKHtmlToPdf";

        /// <summary>
        /// Text of the page served with an error status, followed by the status
        /// </summary>
        public const string STATUSTEXT = "STATUS-";

        /// <summary>
        /// Folder of the test pages in the output of the tests
        /// </summary>
        public const string PAGESFOLDER = "Pages";

        private const string HTMLCONTENTTYPE    = "text/html; charset=utf-8";
        private const string DEFAULTCONTENTTYPE = "application/octet-stream";

        /// <summary>
        /// Longest wait of the route without response, in case the server is not closed
        /// </summary>
        private const int NORESPONSEMAXIMUMMILLISECONDS = 120000;

        /// <summary>
        /// Prefix of the value of the Authorization header with basic authentication
        /// </summary>
        private const string BASICPREFIX = "Basic ";

        #endregion

        #region Fields

        private static readonly object      _lock = new object();
        private static          TestServer? _instance;

        private readonly HttpListener                     _listener;
        private readonly ManualResetEventSlim             _stopped;
        private readonly Dictionary<string, string>       _contentTypes;
        private readonly ConcurrentQueue<RecordedRequest> _requests;

        #endregion

        #region Properties

        /// <summary>
        /// Base URL of the server, with the final slash
        /// </summary>
        public string BaseUrl        { get; }
        /// <summary>
        /// Folder of the test pages served by the server
        /// </summary>
        public string PagesDirectory { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Prepares the server on a free port
        /// </summary>
        /// <param name="pagesDirectory">Folder of the pages to serve</param>
        private TestServer(string pagesDirectory)
        {
            var port = GetFreePort();

            PagesDirectory = pagesDirectory;
            BaseUrl        = $"http://localhost:{port}/";
            _stopped       = new ManualResetEventSlim(false);
            _contentTypes  = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [".html"] = HTMLCONTENTTYPE,
                [".css"]  = "text/css; charset=utf-8",
                [".js"]   = "text/javascript; charset=utf-8",
                [".svg"]  = "image/svg+xml",
            };
            _listener      = new HttpListener();
            _requests      = new ConcurrentQueue<RecordedRequest>();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Returns the shared server, starting it on first use
        /// </summary>
        /// <returns>Shared server; the tests must not dispose it</returns>
        public static TestServer GetInstance()
        {
            lock (_lock)
            {
                if (_instance == null)
                {
                    var server = new TestServer(Path.Combine(AppContext.BaseDirectory, PAGESFOLDER));
                    server.Start();
                    _instance = server;
                }

                return _instance;
            }
        }

        /// <summary>
        /// Closes the shared server at the end of the tests of the assembly
        /// </summary>
        public static void CloseInstance()
        {
            lock (_lock)
            {
                _instance?.Dispose();
                _instance = null;
            }
        }

        /// <summary>
        /// Returns the URL of a path relative to the server
        /// </summary>
        /// <param name="relativePath">Path relative to the base URL, without the initial slash</param>
        /// <returns>Absolute URL</returns>
        public string GetUrl(string relativePath)
            => BaseUrl + relativePath;

        /// <summary>
        /// Returns the requests received for a URL, in the order of arrival; the tests use paths or queries of their own,
        /// because the server is shared
        /// </summary>
        /// <param name="relativeUrl">Path and query relative to the base URL, without the initial slash, as sent</param>
        /// <returns>Requests received for the URL</returns>
        public IReadOnlyList<RecordedRequest> GetRequests(string relativeUrl)
            => _requests.Where(request => request.RelativeUrl == relativeUrl).ToList();

        /// <summary>
        /// Returns the requests of the resources of a page, recognized by the Referer header that Chromium sends with the
        /// requests of the same origin: the tests give the page a query of their own, because the server is shared
        /// </summary>
        /// <param name="pageUrl">Absolute URL of the page, with its query</param>
        /// <returns>Requests whose Referer is the page, in the order of arrival</returns>
        public IReadOnlyList<RecordedRequest> GetRequestsFrom(string pageUrl)
            => _requests.Where(request => request.GetHeader("Referer") == pageUrl).ToList();

        /// <summary>
        /// Stops the server and releases the requests without response
        /// </summary>
        public void Dispose()
        {
            _stopped.Set();
            _listener.Close();
        }

        /// <summary>
        /// Starts listening and serving the requests in the background
        /// </summary>
        private void Start()
        {
            _listener.Prefixes.Add(BaseUrl);
            _listener.Start();
            _ = Task.Run(ServeAsync);
        }

        /// <summary>
        /// Returns a free port of the loopback interface
        /// </summary>
        /// <returns>Port number</returns>
        private static int GetFreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);

            listener.Start();
            var result = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            return result;
        }

        /// <summary>
        /// Accepts the requests until the server is closed, answering each on its own thread
        /// </summary>
        /// <returns>Task completed when the server is closed</returns>
        private async Task ServeAsync()
        {
            var listening = true;

            while (listening)
            {
                try
                {
                    var context = await _listener.GetContextAsync().ConfigureAwait(false);

                    _ = Task.Run(() => Respond(context));
                }
                catch (Exception)
                {
                    // The listener was closed
                    listening = false;
                }
            }
        }

        /// <summary>
        /// Records and answers a request
        /// </summary>
        /// <param name="context">Request and response</param>
        private void Respond(HttpListenerContext context)
        {
            try
            {
                Record(context.Request);
                Dispatch(context, Uri.UnescapeDataString(context.Request.Url!.AbsolutePath.TrimStart('/')));
            }
            catch (Exception)
            {
                // The client closed the connection: nothing to answer
            }
            finally
            {
                try
                {
                    context.Response.Close();
                }
                catch (Exception)
                {
                    // Already closed together with the listener
                }
            }
        }

        /// <summary>
        /// Records method, URL, headers and body of a request
        /// </summary>
        /// <param name="request">Request received</param>
        private void Record(HttpListenerRequest request)
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var body    = new MemoryStream();

            foreach (var name in request.Headers.AllKeys)
            {
                headers[name!] = string.Join(",", request.Headers.GetValues(name!) ?? new string[0]);
            }

            if (request.HasEntityBody)
            {
                request.InputStream.CopyTo(body);
            }

            _requests.Enqueue(new RecordedRequest(request.HttpMethod, request.Url!.PathAndQuery.TrimStart('/'), headers, body.ToArray()));
        }

        /// <summary>
        /// Answers a request for a path: dynamic routes, otherwise the file of the test pages; the routes that serve a path
        /// call it again with the rest of the path, so they can be combined
        /// </summary>
        /// <param name="context">Request and response</param>
        /// <param name="path">Decoded path, without the initial slash</param>
        private void Dispatch(HttpListenerContext context, string path)
        {
            if (path.StartsWith(STATUSROUTE, StringComparison.Ordinal))
            {
                var status = int.Parse(path.Substring(STATUSROUTE.Length));
                WriteStatusPage(context, status);
            }
            else if (path == NORESPONSEROUTE)
            {
                _stopped.Wait(NORESPONSEMAXIMUMMILLISECONDS);
            }
            else if (path.StartsWith(REDIRECTROUTE, StringComparison.Ordinal))
            {
                context.Response.Redirect("/" + path.Substring(REDIRECTROUTE.Length));
            }
            else if (path.StartsWith(SEEOTHERROUTE, StringComparison.Ordinal))
            {
                context.Response.StatusCode = (int)HttpStatusCode.SeeOther;
                context.Response.AddHeader("Location", "/" + path.Substring(SEEOTHERROUTE.Length));
            }
            else if (path.StartsWith(AUTHROUTE, StringComparison.Ordinal))
            {
                RespondAuthenticated(context, path.Substring(AUTHROUTE.Length));
            }
            else if (path.StartsWith(SETCOOKIEROUTE, StringComparison.Ordinal))
            {
                var segments = path.Substring(SETCOOKIEROUTE.Length).Split(new[] { '/' }, 3);

                context.Response.AddHeader("Set-Cookie", segments[0] + "=" + segments[1] + "; Path=/; HttpOnly");
                Dispatch(context, segments[2]);
            }
            else
            {
                ServeFile(context, path);
            }
        }

        /// <summary>
        /// Answers a request of the route with basic authentication
        /// </summary>
        /// <param name="context">Request and response</param>
        /// <param name="route">Rest of the path after the route: user/password/path</param>
        private void RespondAuthenticated(HttpListenerContext context, string route)
        {
            var segments      = route.Split(new[] { '/' }, 3);
            var expected      = BASICPREFIX + Convert.ToBase64String(Encoding.UTF8.GetBytes(segments[0] + ":" + segments[1]));
            var authorization = context.Request.Headers["Authorization"];

            if (authorization == expected)
            {
                Dispatch(context, segments[2]);
            }
            else
            {
                context.Response.AddHeader("WWW-Authenticate", BASICPREFIX + "realm=\"" + AUTHREALM + "\"");
                WriteStatusPage(context, (int)HttpStatusCode.Unauthorized);
            }
        }

        /// <summary>
        /// Writes the page of an error status, with the text of the status
        /// </summary>
        /// <param name="context">Request and response</param>
        /// <param name="status">HTTP status</param>
        private static void WriteStatusPage(HttpListenerContext context, int status)
            => Write(context, status, HTMLCONTENTTYPE, Encoding.UTF8.GetBytes("<!DOCTYPE html><p>" + STATUSTEXT + status + "</p>"));

        /// <summary>
        /// Serves a file of the test pages, or the status 404 if it does not exist
        /// </summary>
        /// <param name="context">Request and response</param>
        /// <param name="relativePath">Path of the file relative to the pages</param>
        private void ServeFile(HttpListenerContext context, string relativePath)
        {
            var root = Path.GetFullPath(PagesDirectory) + Path.DirectorySeparatorChar;
            var path = Path.GetFullPath(Path.Combine(root, relativePath));

            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                var contentType = _contentTypes.TryGetValue(Path.GetExtension(path), out var type) ? type : DEFAULTCONTENTTYPE;
                Write(context, (int)HttpStatusCode.OK, contentType, File.ReadAllBytes(path));
            }
            else
            {
                context.Response.StatusCode = (int)HttpStatusCode.NotFound;
            }
        }

        /// <summary>
        /// Writes the response
        /// </summary>
        /// <param name="context">Request and response</param>
        /// <param name="status">HTTP status</param>
        /// <param name="contentType">Type of the content</param>
        /// <param name="content">Body of the response</param>
        private static void Write(HttpListenerContext context, int status, string contentType, byte[] content)
        {
            context.Response.StatusCode      = status;
            context.Response.ContentType     = contentType;
            context.Response.ContentLength64 = content.Length;
            context.Response.OutputStream.Write(content, 0, content.Length);
        }

        #endregion
    }
}
