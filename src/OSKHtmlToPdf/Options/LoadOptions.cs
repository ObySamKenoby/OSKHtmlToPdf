using System;
using System.Collections.Generic;
using System.Globalization;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Options of the loading of the page of an object: waits after the load event, scripts and handling of the load errors of
    /// the page and of its resources
    /// </summary>
    public class LoadOptions
    {
        #region Constants

        /// <summary>
        /// Default delay after the load event, in milliseconds, as in wkhtmltopdf
        /// </summary>
        private const int DEFAULTJAVASCRIPTDELAYMILLISECONDS = 200;

        #endregion

        #region Properties

        /// <summary>
        /// Time to wait after the load event and the scripts, to let the scripts of the page complete; default 200 ms
        /// </summary>
        public TimeSpan          JavaScriptDelay       { get; set; }
        /// <summary>
        /// Value of <c>window.status</c> that the page sets when it is ready to be printed; null not to wait
        /// </summary>
        public string?           WindowStatus          { get; set; }
        /// <summary>
        /// Scripts run in order after the load event; their errors become warnings
        /// </summary>
        public IList<string>     RunScripts            { get; }
        /// <summary>
        /// Reports the console messages and the unhandled errors of the page as warnings; default false
        /// </summary>
        public bool              DebugJavaScript       { get; set; }
        /// <summary>
        /// What to do when the page cannot be loaded; default <see cref="LoadErrorHandling.Abort"/>
        /// </summary>
        public LoadErrorHandling ErrorHandling         { get; set; }
        /// <summary>
        /// What to do when a resource of the page cannot be loaded (frame, style sheet, script, image, font, media, text track),
        /// with a network error or an HTTP error status, until the end of the JavaScript delay; the requests of the scripts
        /// (<c>fetch</c>, <c>XMLHttpRequest</c>, event sources, web sockets, beacons) are handled by the page and are excluded,
        /// as the prefetches and the files blocked by the request options; default <see cref="LoadErrorHandling.Ignore"/>, with
        /// a warning for each resource
        /// </summary>
        public LoadErrorHandling ResourceErrorHandling { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the load options with the default values
        /// </summary>
        public LoadOptions()
        {
            JavaScriptDelay       = TimeSpan.FromMilliseconds(DEFAULTJAVASCRIPTDELAYMILLISECONDS);
            WindowStatus          = null;
            RunScripts            = new List<string>();
            DebugJavaScript       = false;
            ErrorHandling         = LoadErrorHandling.Abort;
            ResourceErrorHandling = LoadErrorHandling.Ignore;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options
        /// </summary>
        /// <exception cref="ArgumentException">A value is not valid</exception>
        internal void Validate()
        {
            if (JavaScriptDelay < TimeSpan.Zero)
            {
                throw new ArgumentException(Messages.OptionJavaScriptDelayNegative);
            }

            foreach (var script in RunScripts)
            {
                if (script == null)
                {
                    throw new ArgumentException(
                        string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing, nameof(RunScripts)));
                }
            }
        }

        #endregion
    }
}
