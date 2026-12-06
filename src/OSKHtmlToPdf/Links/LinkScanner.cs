using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Links
{
    /// <summary>
    /// Finds the URLs and the links of a loaded object, from which <see cref="ObjectLinks"/> finds the links between objects
    /// </summary>
    /// <remarks>
    /// The links are the HTML <c>a</c> elements with <c>href</c> of the main document, with the URL resolved by the browser;
    /// the links in frames are not examined, so they stay links to their URL.
    /// </remarks>
    internal static class LinkScanner
    {
        #region Constants

        /// <summary>
        /// Function that returns the absolute URLs of the HTML links of the document, in document order; the <c>a</c>
        /// elements of SVG have a <c>href</c> that is not a string, and are left out
        /// </summary>
        private const string LINKSFUNCTION =
            "() => Array.from(document.querySelectorAll('a[href]'), link => link.href)"
            + ".filter(href => typeof href === 'string' && href.length > 0)";

        #endregion

        #region Methods

        /// <summary>
        /// Finds the URLs of the document and the links of a loaded object
        /// </summary>
        /// <param name="page">Loaded page of the object</param>
        /// <param name="requestedUrl">URL requested for the document of the object</param>
        /// <param name="source">Description of the origin of the object, for the messages</param>
        /// <param name="report">Receives the warning if the links cannot be found</param>
        /// <param name="cancellationToken">Cancels the operation</param>
        /// <returns>URLs and links of the object; without links if they cannot be found</returns>
        /// <exception cref="OperationCanceledException">The operation was cancelled</exception>
        public static async Task<ScannedObject> ScanAsync(IPage page, string requestedUrl, string source,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            var      documentUrls = new List<string> { requestedUrl };
            string[] links;

            // After a redirection the document has another URL, which the links of the other objects may use
            if (!string.IsNullOrEmpty(page.Url) && page.Url != requestedUrl)
            {
                documentUrls.Add(page.Url);
            }

            try
            {
                links = await page.EvaluateFunctionAsync<string[]>(LINKSFUNCTION).WithCancellationAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                // Without the links of the object the document is still printed: its links stay links to their URL
                report(MessageLevel.Warning, string.Format(CultureInfo.CurrentCulture, Messages.LinksFailed, source, ex.Message));
                links = Array.Empty<string>();
            }

            return new ScannedObject(documentUrls, links);
        }

        #endregion
    }
}
