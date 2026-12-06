using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Browser;
using OSKHtmlToPdf.Events;
using OSKHtmlToPdf.Image;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf
{
    /// <summary>
    /// Converts an HTML page to an image (PNG, JPEG or WebP) with a running browser; each conversion works in its own isolated
    /// browser context, so the same converter can run several conversions, also at the same time
    /// </summary>
    /// <remarks>
    /// The page is loaded as the pages of a PDF, with the same load, request and network options. The screenshots of the same
    /// browser are taken one at a time, also by different converters, because the tab of a screenshot must be in front; the
    /// loading of the pages and the printing of the PDFs go on in the meantime. The events and their threads are described in
    /// <see cref="HtmlConverter"/>: the phases are <see cref="ConversionPhase.LoadingPages"/> and
    /// <see cref="ConversionPhase.CapturingImage"/>.
    /// </remarks>
    /// <example>
    /// <code>
    /// using (var host = BrowserHost.Launch(new BrowserOptions()))
    /// {
    ///     var converter = new ImageConverter(host);
    ///     var options   = new ImageOptions(HtmlSource.FromUrl("https://example.com"));
    ///     options.Format = ImageFormat.Jpeg;
    ///     converter.Convert(options, "page.jpg");
    /// }
    /// </code>
    /// </example>
    public sealed class ImageConverter : HtmlConverter
    {
        #region Constants

        /// <summary>
        /// Objects of the phases of the conversion to image: a single page, loaded and captured
        /// </summary>
        private const int PAGECOUNT = 1;

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a converter that uses the given browser
        /// </summary>
        /// <param name="host">Running browser; it stays owned by the caller, who disposes it after the conversions</param>
        /// <exception cref="ArgumentNullException"><paramref name="host"/> is null</exception>
        public ImageConverter(BrowserHost host)
            : base(host)
        {
        }

        #endregion

        #region Methods

        #region Conversion

        /// <summary>
        /// Converts the page to an image
        /// </summary>
        /// <param name="options">Options of the image</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Content of the image, in the format of the options</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null</exception>
        /// <exception cref="ArgumentException">An option is not valid; the message is localized</exception>
        /// <exception cref="ConversionException">
        /// The conversion failed: page not loaded, file of the POST fields not read, or initial cookies rejected by the browser
        /// (<see cref="ConversionError.LoadFailed"/>), page skipped because of a load error
        /// (<see cref="ConversionError.NoPageToPrint"/>), crop area outside the page, image larger than the limit or screenshot
        /// not taken (<see cref="ConversionError.CaptureFailed"/>) or timeout expired (<see cref="ConversionError.Timeout"/>)
        /// </exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        /// <exception cref="ObjectDisposedException">The browser host was disposed</exception>
        public Task<byte[]> ConvertAsync(ImageOptions options, CancellationToken cancellationToken = default)
        {
            ValidateOptions(options);

            return RunConversionAsync(options, cancellationToken);
        }

        /// <inheritdoc cref="ConvertAsync(ImageOptions, CancellationToken)"/>
        public byte[] Convert(ImageOptions options, CancellationToken cancellationToken = default)
            => ConvertAsync(options, cancellationToken).ConfigureAwait(false).GetAwaiter().GetResult();

        /// <summary>
        /// Converts the page to an image and writes it to a stream
        /// </summary>
        /// <param name="options">Options of the image</param>
        /// <param name="output">Writable stream that receives the image; it is not closed</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Task completed when the image is written</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="output"/> is null</exception>
        /// <exception cref="ArgumentException">An option is not valid; the message is localized</exception>
        /// <exception cref="ConversionException">
        /// The conversion failed (see <see cref="ConvertAsync(ImageOptions, CancellationToken)"/>), or the image could not be
        /// written (<see cref="ConversionError.OutputFailed"/>)
        /// </exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        /// <exception cref="ObjectDisposedException">The browser host was disposed</exception>
        public Task ConvertAsync(ImageOptions options, Stream output, CancellationToken cancellationToken = default)
        {
            ValidateOptions(options);

            if (output == null)
            {
                throw new ArgumentNullException(nameof(output));
            }

            return ConvertToStreamAsync(options, output, cancellationToken);
        }

        /// <inheritdoc cref="ConvertAsync(ImageOptions, Stream, CancellationToken)"/>
        public void Convert(ImageOptions options, Stream output, CancellationToken cancellationToken = default)
            => ConvertAsync(options, output, cancellationToken).ConfigureAwait(false).GetAwaiter().GetResult();

        /// <summary>
        /// Converts the page to an image and writes it to a file, only if the conversion succeeds
        /// </summary>
        /// <param name="options">Options of the image</param>
        /// <param name="outputPath">Path of the image file, relative to the current folder or absolute; an existing file is
        /// replaced. The format is the one of the options, whatever the extension of the file</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Task completed when the file is written</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="outputPath"/> is null</exception>
        /// <exception cref="ArgumentException">An option is not valid, or the path is empty; the message is localized</exception>
        /// <exception cref="ConversionException">
        /// The conversion failed (see <see cref="ConvertAsync(ImageOptions, CancellationToken)"/>), or the file could not be
        /// written (<see cref="ConversionError.OutputFailed"/>)
        /// </exception>
        /// <exception cref="OperationCanceledException">The conversion was cancelled</exception>
        /// <exception cref="ObjectDisposedException">The browser host was disposed</exception>
        public Task ConvertAsync(ImageOptions options, string outputPath, CancellationToken cancellationToken = default)
        {
            ValidateOptions(options);
            ValidateOutputPath(outputPath);

            return ConvertToFileAsync(options, outputPath, cancellationToken);
        }

        /// <inheritdoc cref="ConvertAsync(ImageOptions, string, CancellationToken)"/>
        public void Convert(ImageOptions options, string outputPath, CancellationToken cancellationToken = default)
            => ConvertAsync(options, outputPath, cancellationToken).ConfigureAwait(false).GetAwaiter().GetResult();

        /// <summary>
        /// Checks the options before starting the conversion
        /// </summary>
        /// <param name="options">Options of the image</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null</exception>
        /// <exception cref="ArgumentException">An option is not valid</exception>
        private static void ValidateOptions(ImageOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            options.Validate();
        }

        /// <summary>
        /// Runs the conversion of validated options within their timeout
        /// </summary>
        /// <param name="options">Validated options of the image</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Content of the image</returns>
        private Task<byte[]> RunConversionAsync(ImageOptions options, CancellationToken cancellationToken)
            => RunWithinTimeoutAsync(options.Timeout, token => ConvertPageAsync(options, token), cancellationToken);

        /// <summary>
        /// Prepares the POST body, loads the page in a new browser context with the proxy and the initial cookies, collects the
        /// cookies and captures the image; the context is closed at the end in any case, with its tab
        /// </summary>
        /// <param name="options">Validated options of the image</param>
        /// <param name="cancellationToken">Cancels the conversion, also at the end of the timeout</param>
        /// <returns>Content of the image</returns>
        /// <exception cref="ConversionException">The page or a file of the POST fields could not be loaded, the initial cookies
        /// could not be set, the page was skipped (<see cref="ConversionError.NoPageToPrint"/>) or the image could not be
        /// captured (<see cref="ConversionError.CaptureFailed"/>)</exception>
        private async Task<byte[]> ConvertPageAsync(ImageOptions options, CancellationToken cancellationToken)
        {
            byte[] result;

            // An error of a file of the POST fields stops the conversion before the browser does any work
            var postBody = await PostRequest.CreateBodyAsync(options.Source, options.Requests).ConfigureAwait(false);
            var context  = await CreateContextAsync(options.Network, ContextNetwork.GetDocumentHosts(new[] { options.Source }),
                cancellationToken).ConfigureAwait(false);

            try
            {
                OnPhaseChanged(ConversionPhase.LoadingPages, PAGECOUNT);

                // The zoom is the device scale factor of the window, set before the navigation
                var window = ImageCapture.GetWindow(options);
                var page   = await PageLoader.LoadAsync(context, options.Source, options.Load, options.Web, options.Requests,
                    postBody, options.Network, window, options.Web.Zoom, OnMessage, cancellationToken).ConfigureAwait(false);

                // With the page skipped because of a load error there is nothing to capture
                if (page == null)
                {
                    throw new ConversionException(ConversionError.NoPageToPrint, Messages.ErrorNoImageToCapture);
                }

                OnProgressChanged(ConversionPhase.LoadingPages, PAGECOUNT, PAGECOUNT);

                await CollectCookiesAsync(context, cancellationToken).ConfigureAwait(false);

                OnPhaseChanged(ConversionPhase.CapturingImage, PAGECOUNT);

                result = await ImageCapture.CaptureAsync(Host, page, options, OnMessage, cancellationToken).ConfigureAwait(false);

                OnProgressChanged(ConversionPhase.CapturingImage, PAGECOUNT, PAGECOUNT);
            }
            finally
            {
                await CloseContextAsync(context).ConfigureAwait(false);
            }

            return result;
        }

        #endregion

        #region Output

        /// <summary>
        /// Converts the page and writes the image to the stream
        /// </summary>
        /// <param name="options">Validated options of the image</param>
        /// <param name="output">Stream that receives the image</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Task completed when the image is written</returns>
        private async Task ConvertToStreamAsync(ImageOptions options, Stream output, CancellationToken cancellationToken)
        {
            var image = await RunConversionAsync(options, cancellationToken).ConfigureAwait(false);

            await WriteToStreamAsync(image, output, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Converts the page and writes the image to the file; a file partially written because of an error is deleted
        /// </summary>
        /// <param name="options">Validated options of the image</param>
        /// <param name="outputPath">Path of the image file</param>
        /// <param name="cancellationToken">Cancels the conversion</param>
        /// <returns>Task completed when the file is written</returns>
        private async Task ConvertToFileAsync(ImageOptions options, string outputPath, CancellationToken cancellationToken)
        {
            var image = await RunConversionAsync(options, cancellationToken).ConfigureAwait(false);

            await WriteToFileAsync(image, outputPath).ConfigureAwait(false);
        }

        #endregion

        #endregion
    }
}
