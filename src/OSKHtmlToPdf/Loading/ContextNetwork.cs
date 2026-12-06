using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Network settings of the isolated browser context of a conversion: initial cookies set before the loading and cookies
    /// read at its end
    /// </summary>
    /// <remarks>
    /// Chromium stores the cookies in the context, shared by the tabs of all the documents of the conversion. A cookie set with a
    /// domain without the initial dot is valid only for that host, with the initial dot also for the subdomains, as in
    /// <see cref="Cookie.Domain"/> and in <see cref="CookieFile"/> (verified in step 5 of phase 6).
    /// </remarks>
    internal static class ContextNetwork
    {
        #region Constants

        /// <summary>
        /// Path of a cookie without path
        /// </summary>
        private const string DEFAULTPATH = "/";

        /// <summary>
        /// Milliseconds in a second, for the expiry of the cookies of Chromium, in seconds with decimals
        /// </summary>
        private const double MILLISECONDSPERSECOND = 1000;

        /// <summary>
        /// Proxy server of Chromium for a direct connection
        /// </summary>
        private const string DIRECTPROXY = "direct://";

        #endregion

        #region Methods

        #region Proxy

        /// <summary>
        /// Creates the options of the context of a conversion from its proxy
        /// </summary>
        /// <param name="proxy">Validated proxy of the conversion; null for the settings of the system</param>
        /// <returns>Options of the context; null without proxy options, so the context keeps the settings of the browser</returns>
        internal static BrowserContextOptions? CreateContextOptions(ProxyOptions? proxy)
        {
            BrowserContextOptions? result = null;

            if (proxy != null)
            {
                result = new BrowserContextOptions
                {
                    ProxyServer     = proxy.Server == null ? DIRECTPROXY : GetProxyServer(proxy.Server),
                    ProxyBypassList = proxy.BypassList.ToArray(),
                };
            }

            return result;
        }

        /// <summary>
        /// Returns the proxy server in the form of Chromium
        /// </summary>
        /// <param name="server">Validated URI of the proxy</param>
        /// <returns>scheme://host[:port], without the default port of the scheme and with an IPv6 address within square brackets</returns>
        internal static string GetProxyServer(Uri server)
            => server.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);

        #endregion

        #region Initial cookies

        /// <summary>
        /// Sets the initial cookies of the conversion in the context, before any tab is opened
        /// </summary>
        /// <param name="context">Browser context of the conversion</param>
        /// <param name="cookieOptions">Validated initial cookies (<see cref="NetworkOptions.Cookies"/>)</param>
        /// <param name="hosts">Hosts of the documents of the conversion
        /// (<see cref="GetDocumentHosts(IEnumerable{HtmlSource})"/>)</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Task completed when the cookies are set</returns>
        /// <exception cref="ConversionException">Chromium rejected a cookie (<see cref="ConversionError.LoadFailed"/>)</exception>
        internal static async Task SetCookiesAsync(IBrowserContext context, IEnumerable<Cookie> cookieOptions,
            IReadOnlyList<string> hosts, CancellationToken cancellationToken)
        {
            var cookies = CreateCookieData(cookieOptions, hosts);

            if (cookies.Count > 0)
            {
                try
                {
                    await context.SetCookieAsync(cookies.ToArray()).WithCancellationAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (PuppeteerException ex)
                {
                    throw new ConversionException(ConversionError.LoadFailed,
                        string.Format(CultureInfo.CurrentCulture, Messages.CookiesNotSet, ex.Message), ex);
                }
            }
        }

        /// <summary>
        /// Returns the hosts of the http and https documents of the conversion: URLs of the objects and of the documents of their
        /// headers and footers, base locations of the HTML given as text
        /// </summary>
        /// <param name="document">Validated options of the document</param>
        /// <returns>Hosts without repetitions, in lower case and in the order of the document; the IDN hosts in ASCII</returns>
        internal static IReadOnlyList<string> GetDocumentHosts(PdfDocumentOptions document)
        {
            var sources = document.Objects.SelectMany(documentObject =>
                new[] { documentObject.Source, documentObject.Header.Html, documentObject.Footer.Html });

            return GetDocumentHosts(sources);
        }

        /// <summary>
        /// Returns the hosts of the http and https documents among the given origins: URLs, base locations of the HTML given as
        /// text
        /// </summary>
        /// <param name="sources">Origins of the documents of the conversion; null values are ignored</param>
        /// <returns>Hosts without repetitions, in lower case and in the order of the origins; the IDN hosts in ASCII</returns>
        internal static IReadOnlyList<string> GetDocumentHosts(IEnumerable<HtmlSource?> sources)
        {
            return sources.Select(GetWebLocation)
                          .Where(location => location != null)
                          .Select(location => GetCookieHost(location!))
                          .Distinct(StringComparer.Ordinal)
                          .ToList();
        }

        /// <summary>
        /// Converts the initial cookies into the cookies of PuppeteerSharp: a cookie with a domain is set once, a cookie without
        /// domain once for each host of the documents
        /// </summary>
        /// <param name="cookies">Validated cookies of the options</param>
        /// <param name="hosts">Hosts of the documents (<see cref="GetDocumentHosts(IEnumerable{HtmlSource})"/>)</param>
        /// <returns>Cookies to set; a cookie without domain is left out if no document has a host</returns>
        internal static IReadOnlyList<CookieData> CreateCookieData(IEnumerable<Cookie> cookies, IReadOnlyList<string> hosts)
        {
            var result = new List<CookieData>();

            foreach (var cookie in cookies)
            {
                var domains = string.IsNullOrEmpty(cookie.Domain) ? hosts : new[] { cookie.Domain };

                result.AddRange(domains.Select(domain => CreateCookieData(cookie, domain)));
            }

            return result;
        }

        /// <summary>
        /// Converts a cookie into a cookie of PuppeteerSharp for a domain
        /// </summary>
        /// <param name="cookie">Cookie of the options</param>
        /// <param name="domain">Domain of the cookie: a host, or a domain with the initial dot</param>
        /// <returns>Cookie of PuppeteerSharp; a session cookie without expiry</returns>
        private static CookieData CreateCookieData(Cookie cookie, string domain)
        {
            var result = new CookieData
            {
                Name     = cookie.Name,
                Value    = cookie.Value,
                Domain   = domain,
                Path     = string.IsNullOrEmpty(cookie.Path) ? DEFAULTPATH : cookie.Path,
                Secure   = cookie.Secure,
                HttpOnly = cookie.HttpOnly,
            };

            if (cookie.Expires != DateTime.MinValue)
            {
                result.Expires = new DateTimeOffset(cookie.Expires.ToUniversalTime()).ToUnixTimeSeconds();
            }

            return result;
        }

        /// <summary>
        /// Returns the http or https location of a document
        /// </summary>
        /// <param name="source">Origin of the document; null for a table of contents or without header document</param>
        /// <returns>URL of an origin from a URL, base location of the HTML given as text; null for the other origins and for the
        /// locations that are not http or https</returns>
        private static Uri? GetWebLocation(HtmlSource? source)
        {
            Uri? result = null;

            if (source != null)
            {
                var location = source.Kind == HtmlSourceKind.Url ? source.Url : source.BaseUri;

                if (location != null && (location.Scheme == Uri.UriSchemeHttp || location.Scheme == Uri.UriSchemeHttps))
                {
                    result = location;
                }
            }

            return result;
        }

        /// <summary>
        /// Returns the host of a URL in the form of the domain of a cookie
        /// </summary>
        /// <param name="location">Absolute http or https URL</param>
        /// <returns>Host in lower case: an IDN host in ASCII, an IPv6 address with the square brackets</returns>
        private static string GetCookieHost(Uri location)
            => (location.HostNameType == UriHostNameType.IPv6 ? location.Host : location.IdnHost).ToLowerInvariant();

        #endregion

        #region Collected cookies

        /// <summary>
        /// Reads the cookies of the context at the end of the loading
        /// </summary>
        /// <param name="context">Browser context of the conversion</param>
        /// <param name="report">Receives a warning for each cookie that cannot be represented</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>Cookies of the context, initial cookies included</returns>
        internal static async Task<IReadOnlyList<Cookie>> GetCookiesAsync(IBrowserContext context,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            var cookies = await context.GetCookiesAsync().WithCancellationAsync(cancellationToken).ConfigureAwait(false);

            return ToCookies(cookies, report);
        }

        /// <summary>
        /// Converts the cookies of PuppeteerSharp into cookies of System.Net
        /// </summary>
        /// <param name="cookies">Cookies of the context</param>
        /// <param name="report">Receives a warning for each cookie that cannot be represented</param>
        /// <returns>Converted cookies, in the same order; the cookies that cannot be represented are left out</returns>
        internal static IReadOnlyList<Cookie> ToCookies(IEnumerable<CookieParam> cookies, Action<MessageLevel, string> report)
        {
            var result = new List<Cookie>();

            foreach (var cookie in cookies)
            {
                try
                {
                    result.Add(ToCookie(cookie));
                }
                catch (Exception ex) when (ex is CookieException || ex is ArgumentException)
                {
                    // Chromium accepts names that System.Net.Cookie rejects (e.g. with commas or an initial $), and expiries out
                    // of the range of DateTime: the cookie is left out with a warning, so the other ones are still collected
                    report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.CookieNotCollected,
                        cookie.Name, cookie.Domain));
                }
            }

            return result;
        }

        /// <summary>
        /// Converts a cookie of PuppeteerSharp into a cookie of System.Net
        /// </summary>
        /// <param name="cookie">Cookie of the context</param>
        /// <returns>Converted cookie; a session cookie has no expiry (<see cref="DateTime.MinValue"/>)</returns>
        /// <exception cref="CookieException">The name is not accepted by System.Net.Cookie</exception>
        /// <exception cref="ArgumentException">The expiry is out of the range of DateTime</exception>
        private static Cookie ToCookie(CookieParam cookie)
        {
            // The properties are set one by one: the constructor with the value rejects values that Chromium accepts
            var result = new Cookie
            {
                Name     = cookie.Name,
                Value    = cookie.Value ?? string.Empty,
                Domain   = cookie.Domain ?? string.Empty,
                Path     = string.IsNullOrEmpty(cookie.Path) ? DEFAULTPATH : cookie.Path,
                Secure   = cookie.Secure == true,
                HttpOnly = cookie.HttpOnly == true,
            };

            if (cookie.Session != true && cookie.Expires.HasValue && cookie.Expires.Value > 0)
            {
                result.Expires = DateTimeOffset.FromUnixTimeMilliseconds((long)(cookie.Expires.Value * MILLISECONDSPERSECOND))
                    .UtcDateTime;
            }

            return result;
        }

        #endregion

        #endregion
    }
}
