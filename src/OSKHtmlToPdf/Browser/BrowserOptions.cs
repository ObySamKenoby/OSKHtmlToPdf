using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Browser
{
    /// <summary>
    /// Options of the browser started by <see cref="BrowserHost"/>: executable, sandbox, access to the local network, additional
    /// arguments and launch timeout
    /// </summary>
    public class BrowserOptions
    {
        #region Constants

        /// <summary>
        /// Environment variable with the path of the browser executable, used when <see cref="ExecutablePath"/> is not set
        /// </summary>
        public const string EXECUTABLEPATHVARIABLE = "OSKHTMLTOPDF_BROWSER";

        /// <summary>
        /// Default time allowed to the browser to start, in seconds
        /// </summary>
        private const int DEFAULTLAUNCHTIMEOUTSECONDS = 30;

        #endregion

        #region Properties

        /// <summary>
        /// Path of the browser executable; null or empty to search it automatically
        /// </summary>
        /// <remarks>
        /// The automatic search looks, in order, at the environment variable <see cref="EXECUTABLEPATHVARIABLE"/>, at the cache of
        /// <see cref="BrowserInstaller"/> and at Chrome, Edge and Chromium installed in the standard locations. A path given here
        /// or in the environment variable must exist: there is no fallback to the other locations.
        /// </remarks>
        public string?       ExecutablePath          { get; set; }
        /// <summary>
        /// Runs the browser in its sandbox; default true. Disable it only where the sandbox cannot work, for example as root on
        /// Linux
        /// </summary>
        public bool          Sandbox                 { get; set; }
        /// <summary>
        /// Lets the documents with a public origin, such as the HTML given as text without base location, load resources from
        /// the loopback addresses and from the local network, which Chromium blocks by default (Local Network Access); it
        /// applies to every conversion of the browser; default false
        /// </summary>
        /// <remarks>
        /// Chromium grants the permission of the local network only to the secure origins, so the option disables the check
        /// in the browser (verified in step 6 of phase 6). It is merged with a <c>--disable-features</c> argument of
        /// <see cref="Arguments"/>.
        /// </remarks>
        public bool          AllowLocalNetworkAccess { get; set; }
        /// <summary>
        /// Additional command line arguments of the browser
        /// </summary>
        public IList<string> Arguments               { get; }
        /// <summary>
        /// Time allowed to the browser to start; default 30 s, <see cref="Timeout.InfiniteTimeSpan"/> for no limit
        /// </summary>
        public TimeSpan      LaunchTimeout           { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the browser options with the default values
        /// </summary>
        public BrowserOptions()
        {
            ExecutablePath          = null;
            Sandbox                 = true;
            AllowLocalNetworkAccess = false;
            Arguments               = new List<string>();
            LaunchTimeout           = TimeSpan.FromSeconds(DEFAULTLAUNCHTIMEOUTSECONDS);
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options
        /// </summary>
        /// <exception cref="ArgumentException">A value is not valid</exception>
        public void Validate()
        {
            if (LaunchTimeout <= TimeSpan.Zero && LaunchTimeout != Timeout.InfiniteTimeSpan)
            {
                throw new ArgumentException(Messages.OptionLaunchTimeoutNotPositive);
            }

            foreach (var argument in Arguments)
            {
                if (argument == null)
                {
                    throw new ArgumentException(
                        string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing, nameof(Arguments)));
                }
            }
        }

        #endregion
    }
}
