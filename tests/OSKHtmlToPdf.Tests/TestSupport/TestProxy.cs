using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Minimal proxy on the loopback interface for the tests of integration: HTTP proxy (requests with an absolute URL and
    /// tunnels with CONNECT), SOCKS5 and SOCKS4 on the same port, optionally with basic authentication for the HTTP proxy; it
    /// records every request it receives. Each test creates its own proxy and disposes it
    /// </summary>
    internal sealed class TestProxy : IDisposable
    {
        #region Constants

        /// <summary>
        /// Kinds of the recorded requests
        /// </summary>
        public const string HTTPKIND    = "HTTP";
        public const string CONNECTKIND = "CONNECT";
        public const string SOCKS5KIND  = "SOCKS5";
        public const string SOCKS4KIND  = "SOCKS4";

        /// <summary>
        /// Realm of the authentication challenge of the proxy
        /// </summary>
        public const string AUTHREALM = "OSKHtmlToPdf proxy";

        /// <summary>
        /// First byte of the SOCKS requests, the version of the protocol
        /// </summary>
        private const int SOCKS5VERSION = 5;
        private const int SOCKS4VERSION = 4;

        /// <summary>
        /// Values of the SOCKS protocols: no authentication, IPv4, domain name and IPv6 addresses, request granted
        /// </summary>
        private const byte SOCKS5NOAUTHENTICATION = 0;
        private const byte SOCKS5IPV4ADDRESS      = 1;
        private const byte SOCKS5DOMAINADDRESS    = 3;
        private const byte SOCKS5IPV6ADDRESS      = 4;
        private const byte SOCKS4GRANTED          = 0x5A;

        /// <summary>
        /// Prefix of the value of the Proxy-Authorization header with basic authentication
        /// </summary>
        private const string BASICPREFIX = "Basic ";

        /// <summary>
        /// End of the head of an HTTP message
        /// </summary>
        private const string HEADEND = "\r\n\r\n";

        /// <summary>
        /// Headers of the client that are not forwarded to the server
        /// </summary>
        private static readonly string[] _hopHeaders = { "Proxy-Authorization", "Proxy-Connection", "Connection", "Keep-Alive" };

        #endregion

        #region Fields

        private readonly TcpListener                      _listener;
        private readonly string?                          _expectedAuthorization;
        private readonly ConcurrentQueue<ProxyRequest>    _requests;
        private readonly ConcurrentBag<TcpClient>         _clients;

        #endregion

        #region Properties

        /// <summary>
        /// Port of the proxy on the loopback interface
        /// </summary>
        public int                          Port     { get; }
        /// <summary>
        /// Requests received, in the order of arrival
        /// </summary>
        public IReadOnlyList<ProxyRequest>  Requests => _requests.ToList();

        #endregion

        #region Constructors

        /// <summary>
        /// Starts the proxy on a free port
        /// </summary>
        /// <param name="userName">User name required by the HTTP proxy; null for no authentication</param>
        /// <param name="password">Password required with the user name</param>
        public TestProxy(string? userName = null, string? password = null)
        {
            _listener              = new TcpListener(IPAddress.Loopback, 0);
            _expectedAuthorization = userName == null
                ? null
                : BASICPREFIX + Convert.ToBase64String(Encoding.UTF8.GetBytes(userName + ":" + password));
            _requests              = new ConcurrentQueue<ProxyRequest>();
            _clients               = new ConcurrentBag<TcpClient>();

            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptAsync);
        }

        #endregion

        #region Methods

        /// <summary>
        /// Returns the URI of the proxy for an option of the conversion
        /// </summary>
        /// <param name="scheme">Scheme of the proxy: http, socks4 or socks5</param>
        /// <returns>URI of the proxy, for example socks5://127.0.0.1:1080</returns>
        public Uri GetServer(string scheme)
            => new Uri(scheme + "://127.0.0.1:" + Port);

        /// <summary>
        /// Stops the proxy and closes the open connections
        /// </summary>
        public void Dispose()
        {
            _listener.Stop();

            foreach (var client in _clients)
            {
                client.Dispose();
            }
        }

        /// <summary>
        /// Accepts the connections until the proxy is stopped, serving each on its own thread
        /// </summary>
        /// <returns>Task completed when the proxy is stopped</returns>
        private async Task AcceptAsync()
        {
            var listening = true;

            while (listening)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);

                    _clients.Add(client);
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
        /// Serves a connection with the protocol given by its first byte
        /// </summary>
        /// <param name="client">Connection of the browser</param>
        /// <returns>Task completed when the connection is closed</returns>
        private async Task ServeAsync(TcpClient client)
        {
            try
            {
                using (client)
                {
                    var stream = client.GetStream();
                    var first  = stream.ReadByte();

                    if (first == SOCKS5VERSION)
                    {
                        await ServeSocks5Async(stream).ConfigureAwait(false);
                    }
                    else if (first == SOCKS4VERSION)
                    {
                        await ServeSocks4Async(stream).ConfigureAwait(false);
                    }
                    else if (first >= 0)
                    {
                        await ServeHttpAsync(stream, (char)first).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception)
            {
                // A side closed the connection: nothing else to do
            }
        }

        /// <summary>
        /// Serves the HTTP requests of a connection: a tunnel with CONNECT, a request with an absolute URL forwarded with a
        /// connection closed at the end of the response, or the authentication challenge, after which the connection is kept
        /// </summary>
        /// <param name="stream">Stream of the connection</param>
        /// <param name="first">First character of the first request, already read</param>
        /// <returns>Task completed when the connection can be closed</returns>
        private async Task ServeHttpAsync(NetworkStream stream, char first)
        {
            var head = ReadHead(stream, first.ToString());

            while (head != null)
            {
                var lines         = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
                var requestLine   = lines[0].Split(' ');
                var headers       = lines.Skip(1).Where(line => line.Length > 0).ToList();
                var authorization = GetHeader(headers, "Proxy-Authorization");
                var isConnect     = requestLine[0] == "CONNECT";
                var authorized    = _expectedAuthorization == null || authorization == _expectedAuthorization;

                _requests.Enqueue(new ProxyRequest(isConnect ? CONNECTKIND : HTTPKIND, requestLine[1], authorization));

                if (!authorized)
                {
                    WriteText(stream, "HTTP/1.1 407 Proxy Authentication Required\r\nProxy-Authenticate: Basic realm=\"" + AUTHREALM
                        + "\"\r\nContent-Length: 0\r\n\r\n");
                    head = ReadHead(stream, string.Empty);
                }
                else if (isConnect)
                {
                    var target = SplitHostAndPort(requestLine[1]);

                    using (var upstream = await ConnectAsync(target.Host, target.Port).ConfigureAwait(false))
                    {
                        WriteText(stream, "HTTP/1.1 200 Connection Established\r\n\r\n");
                        await TunnelAsync(stream, upstream.GetStream()).ConfigureAwait(false);
                    }

                    head = null;
                }
                else
                {
                    await ForwardAsync(stream, requestLine, headers).ConfigureAwait(false);
                    head = null;
                }
            }
        }

        /// <summary>
        /// Forwards a request with an absolute URL to its server and copies the response, with the connection closed at its end
        /// </summary>
        /// <param name="stream">Stream of the browser</param>
        /// <param name="requestLine">Method, absolute URL and version</param>
        /// <param name="headers">Header lines of the request</param>
        /// <returns>Task completed when the response is copied</returns>
        private static async Task ForwardAsync(NetworkStream stream, string[] requestLine, List<string> headers)
        {
            var url           = new Uri(requestLine[1]);
            var contentLength = int.TryParse(GetHeader(headers, "Content-Length"), out var length) ? length : 0;
            var forwarded     = headers.Where(line => !_hopHeaders.Any(name => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)));
            var request       = requestLine[0] + " " + url.PathAndQuery + " " + requestLine[2] + "\r\n"
                                + string.Join("\r\n", forwarded) + "\r\nConnection: close" + HEADEND;

            using (var upstream = await ConnectAsync(url.Host, url.Port).ConfigureAwait(false))
            {
                var upstreamStream = upstream.GetStream();

                WriteText(upstreamStream, request);
                upstreamStream.Write(ReadExactly(stream, contentLength), 0, contentLength);

                // The response is sent with the connection closed at its end, so its length never depends on the connection
                var responseHead  = ReadHead(upstreamStream, string.Empty) ?? string.Empty;
                var responseLines = responseHead.Split(new[] { "\r\n" }, StringSplitOptions.None)
                    .Where(line => line.Length > 0 && !_hopHeaders.Any(name => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)));

                WriteText(stream, string.Join("\r\n", responseLines) + "\r\nConnection: close" + HEADEND);
                await upstreamStream.CopyToAsync(stream).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Serves a SOCKS5 tunnel without authentication
        /// </summary>
        /// <param name="stream">Stream of the connection, after the version byte</param>
        /// <returns>Task completed when the tunnel is closed</returns>
        private async Task ServeSocks5Async(NetworkStream stream)
        {
            var methodCount = stream.ReadByte();

            ReadExactly(stream, methodCount);
            stream.Write(new byte[] { SOCKS5VERSION, SOCKS5NOAUTHENTICATION }, 0, 2);

            // Version, command, reserved byte, type of the address
            var request = ReadExactly(stream, 4);
            string host;

            if (request[3] == SOCKS5IPV4ADDRESS)
            {
                host = new IPAddress(ReadExactly(stream, 4)).ToString();
            }
            else if (request[3] == SOCKS5IPV6ADDRESS)
            {
                host = new IPAddress(ReadExactly(stream, 16)).ToString();
            }
            else if (request[3] == SOCKS5DOMAINADDRESS)
            {
                host = Encoding.ASCII.GetString(ReadExactly(stream, stream.ReadByte()));
            }
            else
            {
                throw new InvalidDataException("SOCKS5 address type not supported");
            }

            var port = ReadPort(stream);

            _requests.Enqueue(new ProxyRequest(SOCKS5KIND, host + ":" + port, null));

            using (var upstream = await ConnectAsync(host, port).ConfigureAwait(false))
            {
                stream.Write(new byte[] { SOCKS5VERSION, 0, 0, SOCKS5IPV4ADDRESS, 0, 0, 0, 0, 0, 0 }, 0, 10);
                await TunnelAsync(stream, upstream.GetStream()).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Serves a SOCKS4 tunnel, also with the host name of SOCKS4a
        /// </summary>
        /// <param name="stream">Stream of the connection, after the version byte</param>
        /// <returns>Task completed when the tunnel is closed</returns>
        private async Task ServeSocks4Async(NetworkStream stream)
        {
            // Command, port and IPv4 address, then the user identifier ended by zero
            stream.ReadByte();

            var port    = ReadPort(stream);
            var address = ReadExactly(stream, 4);
            var host    = new IPAddress(address).ToString();

            ReadZeroTerminated(stream);

            // SOCKS4a: address 0.0.0.x with x not zero, followed by the host name
            if (address[0] == 0 && address[1] == 0 && address[2] == 0 && address[3] != 0)
            {
                host = ReadZeroTerminated(stream);
            }

            _requests.Enqueue(new ProxyRequest(SOCKS4KIND, host + ":" + port, null));

            using (var upstream = await ConnectAsync(host, port).ConfigureAwait(false))
            {
                stream.Write(new byte[] { 0, SOCKS4GRANTED, 0, 0, 0, 0, 0, 0 }, 0, 8);
                await TunnelAsync(stream, upstream.GetStream()).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Opens a connection to a server
        /// </summary>
        /// <param name="host">Host name or address</param>
        /// <param name="port">Port</param>
        /// <returns>Open connection</returns>
        private static async Task<TcpClient> ConnectAsync(string host, int port)
        {
            var client = new TcpClient(AddressFamily.InterNetworkV6) { Client = { DualMode = true } };

            await client.ConnectAsync(host, port).ConfigureAwait(false);

            return client;
        }

        /// <summary>
        /// Copies the data in both directions until one of the sides closes the connection
        /// </summary>
        /// <param name="client">Stream of the browser</param>
        /// <param name="server">Stream of the server</param>
        /// <returns>Task completed when a side is closed</returns>
        private static async Task TunnelAsync(Stream client, Stream server)
        {
            await Task.WhenAny(client.CopyToAsync(server), server.CopyToAsync(client)).ConfigureAwait(false);
        }

        /// <summary>
        /// Reads the head of an HTTP message, up to the empty line
        /// </summary>
        /// <param name="stream">Stream to read</param>
        /// <param name="start">Characters of the head already read</param>
        /// <returns>Head without the final empty line; null if the connection is closed before a head</returns>
        private static string? ReadHead(Stream stream, string start)
        {
            var builder = new StringBuilder(start);
            var ended   = false;

            while (!ended)
            {
                var value = stream.ReadByte();

                if (value < 0)
                {
                    ended = true;
                }
                else
                {
                    builder.Append((char)value);
                    ended = builder.Length >= HEADEND.Length && builder.ToString(builder.Length - HEADEND.Length, HEADEND.Length) == HEADEND;
                }
            }

            var text = builder.ToString();

            return text.EndsWith(HEADEND, StringComparison.Ordinal) ? text.Substring(0, text.Length - HEADEND.Length) : null;
        }

        /// <summary>
        /// Returns the value of a header of a list of header lines
        /// </summary>
        /// <param name="headers">Header lines, name: value</param>
        /// <param name="name">Name of the header</param>
        /// <returns>Value; null if missing</returns>
        private static string? GetHeader(IEnumerable<string> headers, string name)
            => headers.Where(line => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
                      .Select(line => line.Substring(name.Length + 1).Trim())
                      .FirstOrDefault();

        /// <summary>
        /// Splits the target of a CONNECT request
        /// </summary>
        /// <param name="target">host:port, with an IPv6 address within square brackets</param>
        /// <returns>Host and port</returns>
        private static (string Host, int Port) SplitHostAndPort(string target)
        {
            var separator = target.LastIndexOf(':');

            return (target.Substring(0, separator).Trim('[', ']'), int.Parse(target.Substring(separator + 1)));
        }

        /// <summary>
        /// Reads a port in network order
        /// </summary>
        /// <param name="stream">Stream to read</param>
        /// <returns>Port</returns>
        private static int ReadPort(Stream stream)
        {
            var bytes = ReadExactly(stream, 2);

            return (bytes[0] << 8) | bytes[1];
        }

        /// <summary>
        /// Reads an ASCII text ended by a zero byte
        /// </summary>
        /// <param name="stream">Stream to read</param>
        /// <returns>Text without the zero</returns>
        private static string ReadZeroTerminated(Stream stream)
        {
            var builder = new StringBuilder();
            var value   = stream.ReadByte();

            while (value > 0)
            {
                builder.Append((char)value);
                value = stream.ReadByte();
            }

            return builder.ToString();
        }

        /// <summary>
        /// Reads an exact number of bytes
        /// </summary>
        /// <param name="stream">Stream to read</param>
        /// <param name="count">Number of bytes</param>
        /// <returns>Bytes read</returns>
        /// <exception cref="EndOfStreamException">The connection was closed before</exception>
        private static byte[] ReadExactly(Stream stream, int count)
        {
            var result = new byte[count];
            var offset = 0;

            while (offset < count)
            {
                var read = stream.Read(result, offset, count - offset);

                if (read == 0)
                {
                    throw new EndOfStreamException();
                }

                offset += read;
            }

            return result;
        }

        /// <summary>
        /// Writes an ASCII text
        /// </summary>
        /// <param name="stream">Stream to write</param>
        /// <param name="text">Text</param>
        private static void WriteText(Stream stream, string text)
        {
            var bytes = Encoding.ASCII.GetBytes(text);

            stream.Write(bytes, 0, bytes.Length);
        }

        #endregion
    }
}
