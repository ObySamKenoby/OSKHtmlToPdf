using System;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using PuppeteerSharp;

namespace OSKHtmlToPdf.HeaderFooter
{
    /// <summary>
    /// Single tab of a conversion that shows, one at a time, the text models of all the headers and footers: each distinct
    /// model is a variant, shown in the tab to be measured and shown again to be printed
    /// </summary>
    /// <remarks>
    /// <para>
    /// The text models are always loaded with the same options (<see cref="HeaderFooterRenderer.CreateLoadOptions"/>,
    /// <see cref="HeaderFooterRenderer.CreateWebOptions"/>, <see cref="HeaderFooterRenderer.CreateRequestOptions"/>) and the
    /// same viewport, and have no resources, scripts or base location: they differ only in their HTML, so a single tab can host
    /// all of them instead of a tab for each model open until the printing (intervention 016). The first variant opens the tab
    /// with <see cref="PageLoader"/>, as any other document; the next ones replace the whole document of the tab, style
    /// included, with <see cref="IPage.SetContentAsync(string, NavigationOptions)"/>.
    /// </para>
    /// <para>
    /// The tab shows one variant at a time: <see cref="AcquireAsync"/> waits for the tab, shows the variant and gives the
    /// tab to the caller until <see cref="Release"/>, so the variants loaded together by <see cref="OrderedLoader"/> wait for
    /// each other while the HTML documents go on.
    /// </para>
    /// </remarks>
    internal sealed class TemplateTab
    {
        #region Fields

        private readonly IBrowserContext    _context;
        private readonly PdfDocumentOptions _document;
        private readonly SemaphoreSlim      _lock;
        private          IPage?             _page;
        private          string?            _shownHtml;

        #endregion

        #region Constructors

        /// <summary>
        /// Prepares the tab of the text models of a conversion; the tab is opened by the first variant
        /// </summary>
        /// <param name="context">Browser context of the conversion, closed by the caller</param>
        /// <param name="document">Options of the document: page size, margins, viewport and network options</param>
        public TemplateTab(IBrowserContext context, PdfDocumentOptions document)
        {
            _context   = context;
            _document  = document;
            _lock      = new SemaphoreSlim(1, 1);
            _page      = null;
            _shownHtml = null;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Waits for the tab and shows a variant in it: the first variant opens the tab, the next ones replace its document if
        /// it shows another variant; the caller has the tab until <see cref="Release"/>
        /// </summary>
        /// <param name="key">Key of the text model: its HTML is the variant</param>
        /// <param name="report">Receives the messages of the opening of the tab</param>
        /// <param name="cancellationToken">Cancels the wait and the showing</param>
        /// <returns>Tab with the variant; null if the tab could not be opened because of a load error, with a warning. In both
        /// cases the caller must call <see cref="Release"/></returns>
        /// <exception cref="ConversionException">The tab could not be opened and the load error handling of the text model is
        /// <see cref="LoadErrorHandling.Abort"/> (<see cref="ConversionError.LoadFailed"/>); the tab is not acquired</exception>
        /// <exception cref="OperationCanceledException">The operation was cancelled; the tab is not acquired</exception>
        /// <exception cref="Exception">The document could not be replaced (exceptions of PuppeteerSharp); the tab is not
        /// acquired</exception>
        public async Task<IPage?> AcquireAsync(HeaderFooterKey key, Action<MessageLevel, string> report,
            CancellationToken cancellationToken)
        {
            var html = key.Source.Html!;

            await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                if (_page == null)
                {
                    var viewport = new ViewportSize(HeaderFooterRenderer.GetViewportWidth(_document, key.Web.Zoom),
                        _document.ViewportSize.Height);

                    _page = await PageLoader.LoadAsync(_context, key.Source, key.Load, key.Web, key.Requests, null,
                        _document.Network, viewport, PageLoader.DEFAULTDEVICESCALEFACTOR, report, cancellationToken).ConfigureAwait(false);
                    _shownHtml = _page != null ? html : null;
                }
                else if (!string.Equals(_shownHtml, html, StringComparison.Ordinal))
                {
                    // A replacement interrupted halfway leaves an unknown document: the next variant replaces it in any case
                    _shownHtml = null;

                    await _page.SetContentAsync(html).WithCancellationAsync(cancellationToken).ConfigureAwait(false);

                    _shownHtml = html;
                }
            }
            catch (Exception)
            {
                _lock.Release();
                throw;
            }

            return _page;
        }

        /// <summary>
        /// Gives back the tab acquired with <see cref="AcquireAsync"/>
        /// </summary>
        public void Release()
            => _lock.Release();

        /// <summary>
        /// Closes the tab, if it was opened, after the printing of all the variants
        /// </summary>
        /// <returns>Task completed when the tab is closed</returns>
        public async Task CloseAsync()
        {
            if (_page != null)
            {
                await PageLoader.CloseAsync(_page).ConfigureAwait(false);

                _page      = null;
                _shownHtml = null;
            }
        }

        #endregion
    }
}
