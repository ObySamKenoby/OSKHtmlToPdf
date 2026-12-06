using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.Commands
{
    /// <summary>
    /// Options of a page shared by the objects of the pdf command and by the image command: loading, appearance and requests.
    /// The page options accepted by both commands change only these parts
    /// </summary>
    internal sealed class CommonPageOptions
    {
        #region Properties

        /// <summary>
        /// Options of the loading of the page
        /// </summary>
        public LoadOptions    Load     { get; }
        /// <summary>
        /// Options of the appearance of the page
        /// </summary>
        public WebOptions     Web      { get; }
        /// <summary>
        /// Options of the requests of the page
        /// </summary>
        public RequestOptions Requests { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the shared parts of a page from the options of an object or of an image
        /// </summary>
        /// <param name="load">Options of the loading</param>
        /// <param name="web">Options of the appearance</param>
        /// <param name="requests">Options of the requests</param>
        public CommonPageOptions(LoadOptions load, WebOptions web, RequestOptions requests)
        {
            Load     = load;
            Web      = web;
            Requests = requests;
        }

        #endregion
    }
}
