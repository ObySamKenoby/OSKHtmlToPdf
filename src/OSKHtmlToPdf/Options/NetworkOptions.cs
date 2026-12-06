using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Network options shared by all the documents of a conversion: proxy, initial cookies and certificate errors
    /// </summary>
    /// <remarks>
    /// The options apply to the isolated browser context of the conversion, shared by the tabs of all the objects, of their
    /// headers and footers and of the tables of contents. The options of the requests of a single object are in
    /// <see cref="RequestOptions"/>. The access to the local network is an option of the browser,
    /// <see cref="Browser.BrowserOptions.AllowLocalNetworkAccess"/>.
    /// </remarks>
    public class NetworkOptions
    {
        #region Constants

        /// <summary>
        /// Start of the path of a cookie
        /// </summary>
        private const string COOKIEPATHSTART = "/";

        #endregion

        #region Properties

        /// <summary>
        /// Proxy of the conversion; null for the settings of the system, which the browser reads; <see cref="ProxyOptions.Direct"/>
        /// for a direct connection; default null
        /// </summary>
        public ProxyOptions?  Proxy                   { get; set; }
        /// <summary>
        /// Cookies set before loading the documents; a cookie without <see cref="Cookie.Domain"/> is set for every http and
        /// https host of the documents of the conversion; empty by default
        /// </summary>
        /// <remarks>
        /// The value is sent as it is: a value with special characters must be already encoded (e.g. URL encoding). A domain
        /// without the initial dot is valid only for that host, with the initial dot also for its subdomains; an empty path is
        /// the root path. The cookies of the context at the end of the loading are given by
        /// <see cref="HtmlConverter.CookiesCollected"/>.
        /// </remarks>
        public IList<Cookie>  Cookies                 { get; }
        /// <summary>
        /// Accepts the documents and the resources served with a certificate that is not valid (self-signed, expired, of
        /// another host); default false
        /// </summary>
        public bool           IgnoreCertificateErrors { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the network options with the default values: proxy of the system, no cookies, certificate errors not
        /// ignored
        /// </summary>
        public NetworkOptions()
        {
            Proxy                   = null;
            Cookies                 = new List<Cookie>();
            IgnoreCertificateErrors = false;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options
        /// </summary>
        /// <exception cref="ArgumentException">A value is not valid</exception>
        internal void Validate()
        {
            Proxy?.Validate();

            foreach (var cookie in Cookies)
            {
                if (cookie == null)
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing, nameof(Cookies)));
                }

                // Chromium rejects a path that does not start with a slash (verified in step 5 of phase 6)
                var isPathValid = cookie.Path.Length == 0 || cookie.Path.StartsWith(COOKIEPATHSTART, StringComparison.Ordinal);

                if (!HttpSyntax.IsToken(cookie.Name) || !HttpSyntax.IsCookieValue(cookie.Value) || !isPathValid)
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionCookieInvalid, cookie.Name));
                }
            }
        }

        #endregion
    }
}
