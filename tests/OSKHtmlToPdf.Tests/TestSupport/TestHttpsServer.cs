using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// HTTPS server on the loopback interface for the tests of integration, with a self-signed certificate for localhost
    /// created at the start: serves the test pages, one request for each connection, and records the path and query of every
    /// request received after a successful handshake. A single server is shared by the whole assembly and started on first use
    /// </summary>
    internal sealed class TestHttpsServer : IDisposable
    {
        #region Constants

        /// <summary>
        /// Host of the certificate and of the URLs of the server
        /// </summary>
        private const string HOST = "localhost";

        /// <summary>
        /// End of the head of an HTTP message
        /// </summary>
        private const string HEADEND = "\r\n\r\n";

        /// <summary>
        /// Validity of the certificate, in days
        /// </summary>
        private const int CERTIFICATEDAYS = 2;

        /// <summary>
        /// Size of the RSA key of the certificate
        /// </summary>
        private const int KEYSIZE = 2048;

        #endregion

        #region Fields

        private static readonly object           _lock = new object();
        private static          TestHttpsServer? _instance;

        private readonly TcpListener                _listener;
        private readonly X509Certificate2           _certificate;
        private readonly ConcurrentQueue<string>    _requests;
        private readonly Dictionary<string, string> _contentTypes;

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
        /// Creates the certificate and starts the server on a free port
        /// </summary>
        /// <param name="pagesDirectory">Folder of the pages to serve</param>
        private TestHttpsServer(string pagesDirectory)
        {
            PagesDirectory = pagesDirectory;
            _certificate   = CreateCertificate();
            _requests      = new ConcurrentQueue<string>();
            _contentTypes  = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [".html"] = "text/html; charset=utf-8",
                [".css"]  = "text/css; charset=utf-8",
                [".js"]   = "text/javascript; charset=utf-8",
                [".svg"]  = "image/svg+xml",
            };
            _listener      = new TcpListener(IPAddress.Loopback, 0);

            _listener.Start();
            BaseUrl = "https://" + HOST + ":" + ((IPEndPoint)_listener.LocalEndpoint).Port + "/";
            _ = Task.Run(AcceptAsync);
        }

        #endregion

        #region Methods

        /// <summary>
        /// Returns the shared server, starting it on first use
        /// </summary>
        /// <returns>Shared server; the tests must not dispose it</returns>
        public static TestHttpsServer GetInstance()
        {
            lock (_lock)
            {
                if (_instance == null)
                {
                    _instance = new TestHttpsServer(Path.Combine(AppContext.BaseDirectory, TestServer.PAGESFOLDER));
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
        /// Returns the number of requests received for a URL after a successful handshake; the tests use queries of their own,
        /// because the server is shared
        /// </summary>
        /// <param name="relativeUrl">Path and query relative to the base URL, without the initial slash, as sent</param>
        /// <returns>Number of requests</returns>
        public int CountRequests(string relativeUrl)
            => _requests.Count(request => request == relativeUrl);

        /// <summary>
        /// Stops the server and deletes the key of the certificate
        /// </summary>
        public void Dispose()
        {
            _listener.Stop();
            DeleteKey(_certificate);
            _certificate.Dispose();
        }

        /// <summary>
        /// Creates the self-signed certificate of the server, for localhost and 127.0.0.1
        /// </summary>
        /// <returns>Certificate with its private key, usable by <see cref="SslStream"/></returns>
        private static X509Certificate2 CreateCertificate()
        {
            X509Certificate2 result;

            using (var key = RSA.Create(KEYSIZE))
            {
                var request  = new CertificateRequest("CN=" + HOST, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                var names    = new SubjectAlternativeNameBuilder();
                var now      = DateTimeOffset.UtcNow;

                names.AddDnsName(HOST);
                names.AddIpAddress(IPAddress.Loopback);
                request.CertificateExtensions.Add(names.Build());
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
                    new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));

                using (var created = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(CERTIFICATEDAYS)))
                {
                    // On Windows SslStream needs a key stored by the system, not the ephemeral key of CreateSelfSigned
                    var pfx = created.Export(X509ContentType.Pfx);
#if NET
                    result = X509CertificateLoader.LoadPkcs12(pfx, null);
#else
                    result = new X509Certificate2(pfx, (string?)null, X509KeyStorageFlags.DefaultKeySet);
#endif
                }
            }

            return result;
        }

        /// <summary>
        /// Deletes the key of the certificate stored by Windows when the certificate was loaded
        /// </summary>
        /// <param name="certificate">Certificate of the server</param>
        private static void DeleteKey(X509Certificate2 certificate)
        {
            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    using (var key = certificate.GetRSAPrivateKey())
                    {
                        if (key is RSACng cng)
                        {
                            cng.Key.Delete();
                        }
                        else if (key is RSACryptoServiceProvider provider)
                        {
                            provider.PersistKeyInCsp = false;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // The key stays in the store of the user: no effect on the tests
            }
        }

        /// <summary>
        /// Accepts the connections until the server is stopped, serving each on its own thread
        /// </summary>
        /// <returns>Task completed when the server is stopped</returns>
        private async Task AcceptAsync()
        {
            var listening = true;

            while (listening)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);

                    _ = Task.Run(() => ServeAsync(client));
                }
                catch (Exception)
                {
                    // The listener was stopped
                    listening = false;
                }
            }
        }

        /// <summary>
        /// Completes the handshake and answers one request; a browser that rejects the certificate closes the connection during
        /// the handshake
        /// </summary>
        /// <param name="client">Connection of the browser</param>
        /// <returns>Task completed when the connection is closed</returns>
        private async Task ServeAsync(TcpClient client)
        {
            try
            {
                using (client)
                using (var stream = new SslStream(client.GetStream(), false))
                {
                    await stream.AuthenticateAsServerAsync(_certificate, false, SslProtocols.None, false).ConfigureAwait(false);

                    var head = ReadHead(stream);

                    if (head != null)
                    {
                        var target = head.Split(new[] { "\r\n" }, StringSplitOptions.None)[0].Split(' ')[1].TrimStart('/');

                        _requests.Enqueue(target);
                        Respond(stream, Uri.UnescapeDataString(target.Split('?')[0]));
                    }
                }
            }
            catch (Exception)
            {
                // Handshake rejected by the browser, or connection closed
            }
        }

        /// <summary>
        /// Answers with a file of the test pages, or with the status 404 if it does not exist
        /// </summary>
        /// <param name="stream">Stream of the connection</param>
        /// <param name="relativePath">Path of the file relative to the pages</param>
        private void Respond(Stream stream, string relativePath)
        {
            var    root   = Path.GetFullPath(PagesDirectory) + Path.DirectorySeparatorChar;
            var    path   = Path.GetFullPath(Path.Combine(root, relativePath));
            var    status = "404 Not Found";
            var    type   = "text/plain";
            byte[] body   = new byte[0];

            if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                status = "200 OK";
                type   = _contentTypes.TryGetValue(Path.GetExtension(path), out var contentType) ? contentType : "application/octet-stream";
                body   = File.ReadAllBytes(path);
            }

            var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length
                + "\r\nConnection: close" + HEADEND);

            stream.Write(head, 0, head.Length);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        /// <summary>
        /// Reads the head of the request, up to the empty line
        /// </summary>
        /// <param name="stream">Stream to read</param>
        /// <returns>Head; null if the connection is closed before</returns>
        private static string? ReadHead(Stream stream)
        {
            var builder = new StringBuilder();
            var ended   = false;
            var closed  = false;

            while (!ended && !closed)
            {
                var value = stream.ReadByte();

                if (value < 0)
                {
                    closed = true;
                }
                else
                {
                    builder.Append((char)value);
                    ended = builder.Length >= HEADEND.Length && builder.ToString(builder.Length - HEADEND.Length, HEADEND.Length) == HEADEND;
                }
            }

            return ended ? builder.ToString() : null;
        }

        #endregion
    }
}
