using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Proxy of a conversion: server, hosts reached without the proxy and credentials
    /// </summary>
    /// <remarks>
    /// Chromium never uses the proxy for <c>localhost</c> and the loopback addresses, unless <see cref="BypassList"/> contains
    /// <c>&lt;-loopback&gt;</c>.
    /// </remarks>
    /// <example>
    /// <code>
    /// document.Network.Proxy = new ProxyOptions { Server = new Uri("socks5://proxy.example.com:1080") };
    /// document.Network.Proxy.BypassList.Add("*.example.com");
    /// </code>
    /// </example>
    public class ProxyOptions
    {
        #region Constants

        /// <summary>
        /// Scheme of a SOCKS version 4 proxy
        /// </summary>
        public const string SOCKS4SCHEME = "socks4";

        /// <summary>
        /// Scheme of a SOCKS version 5 proxy
        /// </summary>
        public const string SOCKS5SCHEME = "socks5";

        /// <summary>
        /// Highest TCP port
        /// </summary>
        private const int MAXIMUMPORT = 65535;

        /// <summary>
        /// Characters not allowed in a rule of <see cref="BypassList"/>: Chromium separates the rules with commas and
        /// semicolons
        /// </summary>
        private const string BYPASSSEPARATORS = ",;";

        #endregion

        #region Properties

        /// <summary>
        /// Options of a direct connection, without proxy also when the system has one: a new instance at every access
        /// </summary>
        public static ProxyOptions Direct => new ProxyOptions();

        /// <summary>
        /// Proxy server as <c>scheme://host[:port]</c>, with the scheme <c>http</c>, <c>https</c>, <c>socks4</c> or
        /// <c>socks5</c>, without path, query or credentials; without port the default port of the scheme; null for a direct
        /// connection; default null
        /// </summary>
        public Uri?          Server     { get; set; }
        /// <summary>
        /// Hosts reached without the proxy, with the syntax of Chromium: host name or address, optionally with the port,
        /// <c>*.domain</c>, <c>&lt;local&gt;</c> (names without dots), <c>&lt;-loopback&gt;</c> (uses the proxy also for the
        /// loopback addresses); empty by default
        /// </summary>
        public IList<string> BypassList { get; }
        /// <summary>
        /// User name of the authentication of an http or https proxy, given only to the challenges of the proxy; null for
        /// none; default null
        /// </summary>
        /// <remarks>
        /// Chromium cannot authenticate with a SOCKS proxy: the credentials are rejected with the schemes <c>socks4</c> and
        /// <c>socks5</c>.
        /// </remarks>
        public string?       UserName   { get; set; }
        /// <summary>
        /// Password of the authentication of the proxy, set only with <see cref="UserName"/>; default null
        /// </summary>
        public string?       Password   { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the options of a direct connection: no server, no exceptions, no credentials
        /// </summary>
        public ProxyOptions()
        {
            Server     = null;
            BypassList = new List<string>();
            UserName   = null;
            Password   = null;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options
        /// </summary>
        /// <exception cref="ArgumentException">A value is not valid</exception>
        internal void Validate()
        {
            if (Server != null && !IsValidServer(Server))
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionProxyServerInvalid, Server));
            }

            foreach (var rule in BypassList)
            {
                var isValid = !string.IsNullOrEmpty(rule)
                              && !rule.Any(character => char.IsWhiteSpace(character) || BYPASSSEPARATORS.IndexOf(character) >= 0);

                if (!isValid)
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionProxyBypassInvalid, rule));
                }
            }

            RequestOptions.ValidateCredentials(
                UserName, Password, nameof(PdfDocumentOptions.Network) + "." + nameof(NetworkOptions.Proxy) + "." + nameof(Password));

            if (UserName != null && Server != null && (Server.Scheme == SOCKS4SCHEME || Server.Scheme == SOCKS5SCHEME))
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionProxyCredentialsNotSupported, Server));
            }
        }

        /// <summary>
        /// Tells whether the URI of a server is valid: absolute, with an allowed scheme and a host, without credentials, path,
        /// query or fragment, with the default port or a port between 1 and 65535
        /// </summary>
        /// <param name="server">URI of the server</param>
        /// <returns>True if the URI is valid</returns>
        private static bool IsValidServer(Uri server)
        {
            var result = server.IsAbsoluteUri;

            if (result)
            {
                var scheme = server.Scheme;

                // Port -1 is the default port of a scheme that .NET does not know (socks4, socks5); for these schemes .NET
                // Framework drops an explicit port 0, which then becomes the default port
                var isPortValid = server.Port == -1 || (server.Port > 0 && server.Port <= MAXIMUMPORT);

                result = (scheme == Uri.UriSchemeHttp || scheme == Uri.UriSchemeHttps || scheme == SOCKS4SCHEME || scheme == SOCKS5SCHEME)
                         && server.Host.Length > 0
                         && server.UserInfo.Length == 0
                         && (server.AbsolutePath == "/" || server.AbsolutePath.Length == 0)
                         && server.Query.Length == 0
                         && server.Fragment.Length == 0
                         && isPortValid;
            }

            return result;
        }

        #endregion
    }
}
