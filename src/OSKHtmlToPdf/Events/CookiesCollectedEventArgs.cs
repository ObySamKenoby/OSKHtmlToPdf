using System;
using System.Collections.Generic;
using System.Net;

namespace OSKHtmlToPdf.Events
{
    /// <summary>
    /// Cookies of the browser context of a conversion at the end of the loading of its documents
    /// </summary>
    public class CookiesCollectedEventArgs : EventArgs
    {
        #region Properties

        /// <summary>
        /// Cookies of the context: the initial cookies of the options and the ones set by the servers and by the scripts of the
        /// documents, each with its domain (with the initial dot for a cookie valid also for the subdomains); a session cookie
        /// has no expiry (<see cref="DateTime.MinValue"/>)
        /// </summary>
        public IReadOnlyList<Cookie> Cookies { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the data of the cookies of a conversion
        /// </summary>
        /// <param name="cookies">Cookies of the context</param>
        public CookiesCollectedEventArgs(IReadOnlyList<Cookie> cookies)
        {
            Cookies = cookies;
        }

        #endregion
    }
}
