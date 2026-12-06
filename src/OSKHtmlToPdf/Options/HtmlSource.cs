using System;
using System.Globalization;
using System.IO;
using System.Text;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Origin of the HTML of an object: local file, URL or HTML given as text
    /// </summary>
    public sealed class HtmlSource
    {
        #region Properties

        /// <summary>
        /// Kind of origin, which tells the property that holds it
        /// </summary>
        public HtmlSourceKind Kind     { get; }
        /// <summary>
        /// Full path of the local file, for <see cref="HtmlSourceKind.File"/>
        /// </summary>
        public string?        FilePath { get; }
        /// <summary>
        /// Absolute URL, for <see cref="HtmlSourceKind.Url"/>
        /// </summary>
        public Uri?           Url      { get; }
        /// <summary>
        /// HTML text, for <see cref="HtmlSourceKind.Html"/>
        /// </summary>
        public string?        Html     { get; }
        /// <summary>
        /// Encoding used to read the local file; null to let the browser detect it from the document
        /// </summary>
        public Encoding?      Encoding { get; }
        /// <summary>
        /// Location against which the relative resources of <see cref="Html"/> are resolved: a local folder (file URI ending
        /// with "/") or an http or https URL; null if relative resources are not resolved
        /// </summary>
        public Uri?           BaseUri  { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates an origin; the public factory methods validate the arguments
        /// </summary>
        /// <param name="kind">Kind of origin</param>
        /// <param name="filePath">Full path of the local file</param>
        /// <param name="url">Absolute URL</param>
        /// <param name="html">HTML text</param>
        /// <param name="encoding">Encoding of the local file</param>
        /// <param name="baseUri">Location of the relative resources of the HTML text</param>
        private HtmlSource(HtmlSourceKind kind, string? filePath, Uri? url, string? html, Encoding? encoding, Uri? baseUri)
        {
            Kind     = kind;
            FilePath = filePath;
            Url      = url;
            Html     = html;
            Encoding = encoding;
            BaseUri  = baseUri;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Creates the origin of a local file; a relative path is resolved against the current directory now
        /// </summary>
        /// <param name="path">Path of the file; its existence is checked when the page is loaded</param>
        /// <param name="encoding">Encoding used to read the file; null to let the browser detect it from the document</param>
        /// <returns>Origin of the file</returns>
        /// <exception cref="ArgumentNullException">The path is null</exception>
        /// <exception cref="ArgumentException">The path is empty or not valid</exception>
        public static HtmlSource FromFile(string path, Encoding? encoding = null)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException(Messages.HtmlSourcePathEmpty, nameof(path));
            }

            return new HtmlSource(HtmlSourceKind.File, GetFullPath(path), null, null, encoding, null);
        }

        /// <summary>
        /// Creates the origin of a URL
        /// </summary>
        /// <param name="url">Absolute URL with the http, https or file scheme</param>
        /// <returns>Origin of the URL</returns>
        /// <exception cref="ArgumentNullException">The URL is null</exception>
        /// <exception cref="ArgumentException">The URL is not absolute or has another scheme</exception>
        public static HtmlSource FromUrl(string url)
        {
            if (url == null)
            {
                throw new ArgumentNullException(nameof(url));
            }

            var isValid = Uri.TryCreate(url, UriKind.Absolute, out var uri)
                          && (IsWebScheme(uri) || uri.Scheme == Uri.UriSchemeFile);

            if (!isValid)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.HtmlSourceUrlInvalid, url), nameof(url));
            }

            return new HtmlSource(HtmlSourceKind.Url, null, uri, null, null, null);
        }

        /// <summary>
        /// Creates the origin of HTML given as text
        /// </summary>
        /// <param name="html">HTML text</param>
        /// <param name="baseLocation">Location against which the relative resources are resolved: path of a local folder
        /// (relative paths are resolved against the current directory now) or absolute http or https URL; null if the page has
        /// no relative resources</param>
        /// <returns>Origin of the HTML text</returns>
        /// <exception cref="ArgumentNullException">The HTML text is null</exception>
        /// <exception cref="ArgumentException">The base location is not valid</exception>
        public static HtmlSource FromHtml(string html, string? baseLocation = null)
        {
            if (html == null)
            {
                throw new ArgumentNullException(nameof(html));
            }

            Uri? baseUri = null;

            if (baseLocation != null)
            {
                baseUri = GetBaseUri(baseLocation);
            }

            return new HtmlSource(HtmlSourceKind.Html, null, null, html, null, baseUri);
        }

        /// <summary>
        /// Describes the origin for the messages: path of the file, URL, or a localized text for the HTML in memory
        /// </summary>
        /// <returns>Description of the origin</returns>
        public override string ToString()
            => FilePath ?? Url?.ToString() ?? Messages.HtmlSourceInMemory;

        /// <summary>
        /// Gets the location of the relative resources of an HTML text
        /// </summary>
        /// <param name="baseLocation">Path of a local folder or absolute http or https URL</param>
        /// <returns>The http or https URL as given, or the file URI of the folder ending with "/"</returns>
        /// <exception cref="ArgumentException">The base location is empty, a URL with another scheme or an invalid path</exception>
        private static Uri GetBaseUri(string baseLocation)
        {
            Uri result;

            if (string.IsNullOrWhiteSpace(baseLocation))
            {
                throw new ArgumentException(
                    string.Format(CultureInfo.CurrentCulture, Messages.HtmlSourceBaseLocationInvalid, baseLocation),
                    nameof(baseLocation));
            }

            // Absolute paths are parsed as file URIs (C:\folder on Windows, /folder on Linux), relative paths are not URIs
            var isAbsoluteUri = Uri.TryCreate(baseLocation, UriKind.Absolute, out var uri);

            if (isAbsoluteUri && IsWebScheme(uri!))
            {
                result = uri!;
            }
            else if (isAbsoluteUri && !uri!.IsFile)
            {
                throw new ArgumentException(
                    string.Format(CultureInfo.CurrentCulture, Messages.HtmlSourceBaseLocationInvalid, baseLocation),
                    nameof(baseLocation));
            }
            else
            {
                var folderPath = GetFullPath(isAbsoluteUri ? uri!.LocalPath : baseLocation);

                // The final separator makes the URI denote the folder itself, so relative resources resolve inside it
                if (!folderPath.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                {
                    folderPath += Path.DirectorySeparatorChar;
                }

                result = new Uri(folderPath);
            }

            return result;
        }

        /// <summary>
        /// Resolves a path against the current directory
        /// </summary>
        /// <param name="path">Absolute or relative path</param>
        /// <returns>Full path</returns>
        /// <exception cref="ArgumentException">The path is not valid</exception>
        internal static string GetFullPath(string path)
        {
            string result;

            try
            {
                result = Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.HtmlSourcePathInvalid, path), ex);
            }

            return result;
        }

        /// <summary>
        /// Tells whether a URI has the http or https scheme
        /// </summary>
        /// <param name="uri">Absolute URI</param>
        /// <returns>True for http and https</returns>
        private static bool IsWebScheme(Uri uri)
            => uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;

        #endregion
    }
}
