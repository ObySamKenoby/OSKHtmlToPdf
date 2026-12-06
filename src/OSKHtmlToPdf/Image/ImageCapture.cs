using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Image
{
    /// <summary>
    /// Captures the image of a loaded page: smart width, height of the page, captured area and screenshot, one at a time for the
    /// browser
    /// </summary>
    /// <remarks>
    /// The screenshot uses the command <c>Page.captureScreenshot</c> of the DevTools protocol instead of
    /// <see cref="IPage.ScreenshotDataAsync(ScreenshotOptions)"/>, which in PuppeteerSharp 25.18.1 rejects the quality of WebP
    /// (verified in step 3 of phase 7). The zoom (<see cref="WebOptions.Zoom"/>) is the device scale factor of the window, set
    /// by the loading of the page (<see cref="GetWindow(ImageOptions)"/>): the clip is in CSS pixels with scale 1, and the
    /// browser produces <c>Zoom</c> pixels of the image for each CSS pixel.
    /// </remarks>
    internal static class ImageCapture
    {
        #region Constants

        /// <summary>
        /// Script that reads the height of the document in CSS pixels: the greater between the root element and the body, at
        /// least the height of the window
        /// </summary>
        private const string DOCUMENTHEIGHTSCRIPT =
            "() => Math.max("
            + " document.documentElement ? document.documentElement.scrollHeight : 0,"
            + " document.body ? document.body.scrollHeight : 0,"
            + " window.innerHeight)";

        /// <summary>
        /// Commands of the DevTools protocol: screenshot and default background of the page
        /// </summary>
        private const string CAPTURESCREENSHOT          = "Page.captureScreenshot";
        private const string SETDEFAULTBACKGROUNDCOLOR = "Emulation.setDefaultBackgroundColorOverride";

        /// <summary>
        /// Property of the answer of the screenshot with the image in base64
        /// </summary>
        private const string SCREENSHOTDATAPROPERTY = "data";

        #endregion

        #region Methods

        /// <summary>
        /// Captures the image of the page: with the smart width the window is first widened to the content; for the full page
        /// the whole document beyond the window, without a new layout, otherwise the window from the top of the page; in both
        /// cases intersected with the crop area
        /// </summary>
        /// <param name="host">Browser of the page, which runs one screenshot at a time</param>
        /// <param name="page">Loaded and prepared page, with the window of <see cref="GetWindow(ImageOptions)"/></param>
        /// <param name="options">Validated options of the image</param>
        /// <param name="report">Receives the warnings of the smart width</param>
        /// <param name="cancellationToken">Cancels the capture, also during the wait for the other screenshots</param>
        /// <returns>Content of the image in the format of the options</returns>
        /// <exception cref="ConversionException">The crop area is outside the page, the area is larger than the limit, or the
        /// browser could not widen the window or take the screenshot (<see cref="ConversionError.CaptureFailed"/>)</exception>
        /// <exception cref="OperationCanceledException">The capture was cancelled</exception>
        public static async Task<byte[]> CaptureAsync(BrowserHost host, IPage page, ImageOptions options,
            Action<MessageLevel, string> report, CancellationToken cancellationToken)
        {
            var description = options.Source.ToString();
            var window      = GetWindow(options);
            var width       = options.SmartWidth
                ? await SmartWidth.ApplyAsync(page, window, options, report, cancellationToken).ConfigureAwait(false)
                : options.Width;
            var height      = options.Height
                ?? await GetDocumentHeightAsync(page, window, options, description, cancellationToken).ConfigureAwait(false);
            var area        = CaptureArea.Calculate(width, height, options.Crop, options.Web.Zoom);
            var parameters  = CreateScreenshotParameters(options, area);

            return await host.RunScreenshotAsync(
                () => TakeScreenshotAsync(page, parameters, options.Transparent, description, cancellationToken),
                cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Gets the window of the page of an image in CSS pixels: the width and the height of the window in pixels of the image
        /// (<see cref="ImageOptions.GetWindowHeight"/>) divided by the zoom, rounded up; the page is loaded with this window and
        /// the zoom as device scale factor
        /// </summary>
        /// <param name="options">Validated options of the image</param>
        /// <returns>Size of the window in CSS pixels</returns>
        internal static ViewportSize GetWindow(ImageOptions options)
            => new(CaptureArea.ToCssPixels(options.Width, options.Web.Zoom),
                   CaptureArea.ToCssPixels(options.GetWindowHeight(), options.Web.Zoom));

        /// <summary>
        /// Creates the parameters of the command of the screenshot of an area
        /// </summary>
        /// <param name="options">Validated options of the image</param>
        /// <param name="area">Captured area</param>
        /// <returns>Parameters of <c>Page.captureScreenshot</c>: format, quality only for the lossy formats, clip in CSS pixels
        /// and capture always beyond the window, so the area is in coordinates of the document also when the page scrolled
        /// (without it, the screenshot of a scrolled page gets no answer from the browser)</returns>
        internal static IDictionary<string, object> CreateScreenshotParameters(ImageOptions options, CaptureArea area)
        {
            var result = new Dictionary<string, object>
            {
                ["format"]                = options.Format.Name,
                ["captureBeyondViewport"] = true,
                ["clip"]                  = new Dictionary<string, object>
                {
                    ["x"]      = area.CssX,
                    ["y"]      = area.CssY,
                    ["width"]  = area.CssWidth,
                    ["height"] = area.CssHeight,
                    ["scale"]  = 1,
                },
            };

            if (options.Format.SupportsQuality)
            {
                result["quality"] = options.Quality;
            }

            return result;
        }

        /// <summary>
        /// Reads the height of the document, in pixels of the image
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="window">Window of the page in CSS pixels</param>
        /// <param name="options">Validated options of the image: height of the window and zoom</param>
        /// <param name="description">Description of the origin, for the messages</param>
        /// <param name="cancellationToken">Cancels the reading</param>
        /// <returns>Height of the document in pixels of the image; a document not higher than the window gives the height of the
        /// window in pixels of the image, without the rounding of the window to whole CSS pixels</returns>
        /// <exception cref="ConversionException">The height could not be read (<see cref="ConversionError.CaptureFailed"/>)</exception>
        private static async Task<int> GetDocumentHeightAsync(IPage page, ViewportSize window, ImageOptions options,
            string description, CancellationToken cancellationToken)
        {
            int    result;
            double cssHeight;

            try
            {
                cssHeight = await page.EvaluateFunctionAsync<double>(DOCUMENTHEIGHTSCRIPT).WithCancellationAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (PuppeteerException ex)
            {
                throw CreateCaptureFailed(description, ex);
            }

            if (cssHeight <= window.Height)
            {
                result = options.GetWindowHeight();
            }
            else
            {
                result = CaptureArea.ToImagePixels(cssHeight, options.Web.Zoom);
            }

            return result;
        }

        /// <summary>
        /// Brings the tab of the page to the front, makes the default background transparent if requested and takes the
        /// screenshot; called while holding the screenshot lock of the browser
        /// </summary>
        /// <param name="page">Loaded page</param>
        /// <param name="parameters">Parameters of the screenshot</param>
        /// <param name="transparent">Makes the default background of the page transparent; the tab is closed after the capture,
        /// so the background is not restored</param>
        /// <param name="description">Description of the origin, for the messages</param>
        /// <param name="cancellationToken">Cancels the screenshot</param>
        /// <returns>Content of the image</returns>
        /// <exception cref="ConversionException">The browser could not take the screenshot
        /// (<see cref="ConversionError.CaptureFailed"/>)</exception>
        private static async Task<byte[]> TakeScreenshotAsync(IPage page, IDictionary<string, object> parameters, bool transparent,
            string description, CancellationToken cancellationToken)
        {
            byte[] result;

            try
            {
                // With Edge and Chrome the screenshot of a tab that is not in front gets no answer (prototype P1)
                await page.BringToFrontAsync().WithCancellationAsync(cancellationToken).ConfigureAwait(false);

                if (transparent)
                {
                    var color = new { r = 0, g = 0, b = 0, a = 0 };

                    await page.Client.SendAsync(SETDEFAULTBACKGROUNDCOLOR, new { color }).WithCancellationAsync(cancellationToken)
                        .ConfigureAwait(false);
                }

                var answer = await page.Client.SendAsync<JsonElement>(CAPTURESCREENSHOT, parameters)
                    .WithCancellationAsync(cancellationToken).ConfigureAwait(false);

                result = System.Convert.FromBase64String(answer.GetProperty(SCREENSHOTDATAPROPERTY).GetString()!);
            }
            catch (PuppeteerException ex)
            {
                throw CreateCaptureFailed(description, ex);
            }

            return result;
        }

        /// <summary>
        /// Creates the error of a screenshot that the browser could not take
        /// </summary>
        /// <param name="description">Description of the origin</param>
        /// <param name="exception">Error of the browser</param>
        /// <returns>Error of the conversion</returns>
        internal static ConversionException CreateCaptureFailed(string description, Exception exception)
            => new(ConversionError.CaptureFailed,
                   string.Format(CultureInfo.CurrentCulture, Messages.CaptureFailed, description, exception.Message), exception);

        #endregion
    }
}
