using System;
using System.Collections.Generic;
using System.Globalization;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Options of the requests of an object: HTTP headers, POST fields, credentials of the site, access to the local files and
    /// loading of the images
    /// </summary>
    /// <remarks>
    /// The options apply to the tab of the object; the documents of its header and of its footer inherit them, except the POST
    /// fields. The options shared by the whole conversion (proxy, cookies, certificates) are in <see cref="NetworkOptions"/>.
    /// </remarks>
    public class RequestOptions
    {
        #region Properties

        /// <summary>
        /// HTTP headers added to the main request of the object, name → value; names are compared without distinction
        /// between upper and lower case; empty by default
        /// </summary>
        public IDictionary<string, string> Headers          { get; }
        /// <summary>
        /// Adds <see cref="Headers"/> also to every other request of the object (resources, frames, scripts), to any host;
        /// default false
        /// </summary>
        public bool                        PropagateHeaders { get; set; }
        /// <summary>
        /// Fields sent with the POST method on the main request; allowed only for an object loaded from an http or https URL;
        /// empty by default, which loads the object with the GET method
        /// </summary>
        public IList<PostField>            PostFields       { get; }
        /// <summary>
        /// User name of the HTTP authentication of the site of the object; null for none; default null
        /// </summary>
        public string?                     UserName         { get; set; }
        /// <summary>
        /// Password of the HTTP authentication of the site of the object, set only with <see cref="UserName"/>; default null
        /// </summary>
        public string?                     Password         { get; set; }
        /// <summary>
        /// Lets a local document read every local file; when false it reads only the files of its folder and of its subfolders
        /// and those of <see cref="AllowedPaths"/>; default false
        /// </summary>
        public bool                        LocalFileAccess  { get; set; }
        /// <summary>
        /// Files and folders, with their subfolders, that a local document can read besides its folder; relative paths are
        /// resolved against the current directory at the start of the conversion; empty by default
        /// </summary>
        public IList<string>               AllowedPaths     { get; }
        /// <summary>
        /// Loads the images of the object; when false they are not requested; default true
        /// </summary>
        public bool                        LoadImages       { get; set; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the request options with the default values: no headers, no POST fields, no credentials, access limited to
        /// the folder of the document, images loaded
        /// </summary>
        public RequestOptions()
        {
            Headers          = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            PropagateHeaders = false;
            PostFields       = new List<PostField>();
            UserName         = null;
            Password         = null;
            LocalFileAccess  = false;
            AllowedPaths     = new List<string>();
            LoadImages       = true;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Checks the values of the options for an object
        /// </summary>
        /// <param name="source">Origin of the object; null for a table of contents</param>
        /// <param name="description">Description of the object, for the messages</param>
        /// <exception cref="ArgumentException">A value is not valid</exception>
        internal void Validate(HtmlSource? source, string description)
        {
            ValidateHeaders();
            ValidatePostFields(source, description);
            ValidateCredentials(UserName, Password, nameof(PdfObjectOptions.Requests) + "." + nameof(Password));
            ValidateAllowedPaths();
        }

        /// <summary>
        /// Checks that a password is set only together with a user name; shared by the credentials of the site and of the proxy
        /// </summary>
        /// <param name="userName">User name</param>
        /// <param name="password">Password</param>
        /// <param name="passwordOption">Name of the option of the password, for the message</param>
        /// <exception cref="ArgumentException">The password is set without the user name</exception>
        internal static void ValidateCredentials(string? userName, string? password, string passwordOption)
        {
            if (password != null && string.IsNullOrEmpty(userName))
            {
                throw new ArgumentException(
                    string.Format(CultureInfo.CurrentCulture, Messages.OptionPasswordWithoutUserName, passwordOption));
            }
        }

        /// <summary>
        /// Checks the names and the values of the headers
        /// </summary>
        /// <exception cref="ArgumentException">A name is not a token, or a value is null or contains line breaks</exception>
        private void ValidateHeaders()
        {
            foreach (var header in Headers)
            {
                if (!HttpSyntax.IsToken(header.Key))
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionHeaderNameInvalid, header.Key));
                }

                if (!HttpSyntax.IsFieldValue(header.Value))
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionHeaderValueInvalid, header.Key));
                }
            }
        }

        /// <summary>
        /// Checks the POST fields: set and allowed only for an object loaded from an http or https URL
        /// </summary>
        /// <param name="source">Origin of the object; null for a table of contents</param>
        /// <param name="description">Description of the object, for the message</param>
        /// <exception cref="ArgumentException">A field is null, or the object has fields and another origin</exception>
        private void ValidatePostFields(HtmlSource? source, string description)
        {
            foreach (var field in PostFields)
            {
                if (field == null)
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing, nameof(PostFields)));
                }
            }

            var isWebUrl = source?.Url != null
                           && (source.Url.Scheme == Uri.UriSchemeHttp || source.Url.Scheme == Uri.UriSchemeHttps);

            if (PostFields.Count > 0 && !isWebUrl)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionPostNotAllowed, description));
            }
        }

        /// <summary>
        /// Checks that the allowed paths are not empty and are valid paths
        /// </summary>
        /// <exception cref="ArgumentException">A path is null, empty or not valid</exception>
        private void ValidateAllowedPaths()
        {
            foreach (var path in AllowedPaths)
            {
                if (string.IsNullOrWhiteSpace(path))
                {
                    throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionAllowedPathInvalid, path));
                }

                // The path is resolved again when the object is loaded: here only its syntax is checked
                HtmlSource.GetFullPath(path);
            }
        }

        #endregion
    }
}
