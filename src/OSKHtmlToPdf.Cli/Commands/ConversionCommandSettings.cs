using System;
using System.Collections.Generic;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// Settings shared by the conversion commands (pdf and image), changed by the global options that both accept: browser,
    /// network, timeout and cookie file
    /// </summary>
    internal abstract class ConversionCommandSettings
    {
        #region Properties

        /// <summary>
        /// Options of the browser
        /// </summary>
        public BrowserOptions Browser         { get; }
        /// <summary>
        /// Full path of the cookie file in the Netscape format (--cookie-jar): read before the conversion, if it exists, and
        /// replaced with the cookies of the conversion after a successful conversion; null for no cookie file
        /// </summary>
        public string?        CookieJar       { get; set; }
        /// <summary>
        /// Hosts reached without the proxy (--bypass-proxy-for), collected apart and added to the proxy after all the
        /// options, so that they do not depend on the position of --proxy
        /// </summary>
        public List<string>   ProxyBypassList { get; }

        /// <summary>
        /// Network options of the conversion (proxy, cookies, certificates)
        /// </summary>
        public abstract NetworkOptions Network { get; }
        /// <summary>
        /// Maximum duration of the conversion
        /// </summary>
        public abstract TimeSpan       Timeout { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the settings with the default options of the browser and without cookie file
        /// </summary>
        protected ConversionCommandSettings()
        {
            Browser         = new BrowserOptions();
            CookieJar       = null;
            ProxyBypassList = new List<string>();
        }

        #endregion
    }
}
