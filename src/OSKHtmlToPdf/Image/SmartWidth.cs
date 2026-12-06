using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Image
{
    /// <summary>
    /// Smart width of the image (<see cref="ImageOptions.SmartWidth"/>): widens the window of a loaded page until the page has
    /// no horizontal scrolling, with a new layout at each step
    /// </summary>
    /// <remarks>
    /// The window is widened to the width of the content (<c>scrollWidth</c> of the root element) and the width is read again,
    /// because the new layout can change it; layouts that follow the window, such as an element <c>100vw</c> wide with a margin,
    /// can grow at each step, so the widenings are at most <see cref="MAXIMUMWIDENINGS"/>, with a warning when the width does
    /// not become stable. The window never exceeds <see cref="ImageOptions.MAXIMUMSIZE"/> pixels of the image.
    /// </remarks>
    internal static class SmartWidth
    {
        #region Constants

        /// <summary>
        /// Maximum number of widenings of the window
        /// </summary>
        internal const int MAXIMUMWIDENINGS = 5;

        /// <summary>
        /// Script that reads the width of the content in CSS pixels: the scrolling width of the root element
        /// </summary>
        private const string CONTENTWIDTHSCRIPT = "() => document.documentElement ? document.documentElement.scrollWidth : 0";

        #endregion

        #region Methods

        /// <summary>
        /// Widens the window of the page to its content
        /// </summary>
        /// <param name="page">Loaded and prepared page, with the window of the options</param>
        /// <param name="window">Window of the page in CSS pixels (<see cref="ImageCapture.GetWindow(ImageOptions)"/>)</param>
        /// <param name="options">Validated options of the image: width and zoom</param>
        /// <param name="report">Receives the warnings: width not stable, or content wider than the limit</param>
        /// <param name="cancellationToken">Cancels the widening</param>
        /// <returns>Width of the image in pixels of the image: <see cref="ImageOptions.Width"/> if the window was not widened</returns>
        /// <exception cref="ConversionException">The width of the content could not be read, or the window could not be
        /// widened (<see cref="ConversionError.CaptureFailed"/>)</exception>
        public static async Task<int> ApplyAsync(IPage page, ViewportSize window, ImageOptions options,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            var result       = options.Width;
            var description  = options.Source.ToString();
            var scale        = options.Web.Zoom;
            var maximumWidth = CaptureArea.GetMaximumCssPixels(scale);
            var windowWidth  = window.Width;
            var widenings    = 0;

            try
            {
                var contentWidth = await ReadContentWidthAsync(page, cancellationToken).ConfigureAwait(false);
                var nextWidth    = GetNextWidth(windowWidth, contentWidth, maximumWidth);

                while (nextWidth.HasValue && widenings < MAXIMUMWIDENINGS)
                {
                    windowWidth = nextWidth.Value;
                    widenings++;

                    await page.SetViewportAsync(PageLoader.CreateViewport(windowWidth, window.Height, scale))
                        .WithCancellationAsync(cancellationToken).ConfigureAwait(false);

                    contentWidth = await ReadContentWidthAsync(page, cancellationToken).ConfigureAwait(false);
                    nextWidth    = GetNextWidth(windowWidth, contentWidth, maximumWidth);
                }

                if (widenings > 0)
                {
                    result = Math.Min(ImageOptions.MAXIMUMSIZE, CaptureArea.ToImagePixels(windowWidth, scale));
                }

                // The content beyond the window is cut: at the limit of the size, or because the width did not become stable
                if (contentWidth > windowWidth)
                {
                    var message = windowWidth >= maximumWidth
                        ? string.Format(CultureInfo.CurrentCulture, Messages.SmartWidthLimitReached, description,
                                        ImageOptions.MAXIMUMSIZE)
                        : string.Format(CultureInfo.CurrentCulture, Messages.SmartWidthNotStable, description, widenings, result);

                    report(MessageLevel.Warning, message);
                }
            }
            catch (PuppeteerException ex)
            {
                throw ImageCapture.CreateCaptureFailed(description, ex);
            }

            return result;
        }

        /// <summary>
        /// Gets the width of the next widening of the window
        /// </summary>
        /// <param name="windowWidth">Current width of the window in CSS pixels</param>
        /// <param name="contentWidth">Width of the content in CSS pixels</param>
        /// <param name="maximumWidth">Maximum width of the window in CSS pixels</param>
        /// <returns>Width of the content, limited to the maximum; null if the content fits in the window, or if the window is
        /// already at the maximum</returns>
        internal static int? GetNextWidth(int windowWidth, int contentWidth, int maximumWidth)
        {
            int? result = null;

            if (contentWidth > windowWidth && windowWidth < maximumWidth)
            {
                result = Math.Min(contentWidth, maximumWidth);
            }

            return result;
        }

        /// <summary>
        /// Reads the width of the content of the page; the reading lays out the page with the current window
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="cancellationToken">Cancels the reading</param>
        /// <returns>Width of the content in CSS pixels</returns>
        private static Task<int> ReadContentWidthAsync(IPage page, CancellationToken cancellationToken)
            => page.EvaluateFunctionAsync<int>(CONTENTWIDTHSCRIPT).WithCancellationAsync(cancellationToken);

        #endregion
    }
}
