using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Loading
{
    /// <summary>
    /// Access of a local document to the local files: the folder of the document with its subfolders and the allowed paths of
    /// the object, or every file with <see cref="RequestOptions.LocalFileAccess"/>
    /// </summary>
    /// <remarks>
    /// The paths are compared after resolving <c>.</c> and <c>..</c> and decoding the URL, without distinction between upper
    /// and lower case on Windows, and only on whole names: the folder <c>C:\data</c> does not allow <c>C:\data2</c>. Symbolic
    /// links, junctions and short names of Windows are not resolved: a link inside an allowed folder reaches its target.
    /// </remarks>
    internal sealed class LocalFileAccess
    {
        #region Fields

        private readonly bool             _allowAll;
        private readonly List<string>     _allowedRoots;
        private readonly StringComparison _comparison;

        #endregion

        #region Properties

        /// <summary>
        /// Comparison of the paths of the current platform: without distinction between upper and lower case on Windows
        /// </summary>
        internal static StringComparison PlatformComparison
            => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        #endregion

        #region Constructors

        /// <summary>
        /// Prepares the access of a document with the request options of its object
        /// </summary>
        /// <param name="requests">Request options of the object: access to every file and allowed paths</param>
        /// <param name="documentFolder">Folder of the document; null for a document without a local folder</param>
        /// <exception cref="ArgumentException">A path is not valid</exception>
        internal LocalFileAccess(RequestOptions requests, string? documentFolder)
        {
            _allowAll     = requests.LocalFileAccess;
            _allowedRoots = new List<string>();
            _comparison   = PlatformComparison;

            if (documentFolder != null)
            {
                _allowedRoots.Add(NormalizePath(documentFolder));
            }

            foreach (var path in requests.AllowedPaths)
            {
                _allowedRoots.Add(NormalizePath(path));
            }
        }

        #endregion

        #region Methods

        /// <summary>
        /// Tells whether the document can read a URL
        /// </summary>
        /// <param name="url">Absolute URL requested by the document</param>
        /// <returns>True for a URL that is not a local file, and for a local file inside an allowed path or with access to every
        /// file; false for a local file outside the allowed paths or with a path that is not valid</returns>
        internal bool IsAllowed(Uri url)
        {
            bool result;

            if (_allowAll || !url.IsFile)
            {
                result = true;
            }
            else
            {
                var path = GetLocalPath(url);

                result = path != null && _allowedRoots.Any(root => IsWithin(path, root, _comparison));
            }

            return result;
        }

        /// <summary>
        /// Gets the folder of a local document, whose files and subfolders the document can read
        /// </summary>
        /// <param name="source">Origin of the document</param>
        /// <returns>Folder of the file, for a local file or a file URL; local base folder, for HTML in memory (the folder of the
        /// custom style sheet, for a table of contents); null for a document that is not local</returns>
        internal static string? GetDocumentFolder(HtmlSource source)
        {
            string? result = null;

            if (source.Kind == HtmlSourceKind.File)
            {
                result = Path.GetDirectoryName(source.FilePath!);
            }
            else if (source.Kind == HtmlSourceKind.Url && source.Url!.IsFile)
            {
                var path = GetLocalPath(source.Url);

                if (path != null)
                {
                    result = Path.GetDirectoryName(path);
                }
            }
            else if (source.Kind == HtmlSourceKind.Html && source.BaseUri != null && source.BaseUri.IsFile)
            {
                result = GetLocalPath(source.BaseUri);
            }

            return result;
        }

        /// <summary>
        /// Gets the normalized path of a file URL
        /// </summary>
        /// <param name="url">Absolute file URL</param>
        /// <returns>Full path with the URL decoded and <c>.</c> and <c>..</c> resolved; null if the path is not valid</returns>
        internal static string? GetLocalPath(Uri url)
        {
            string? result;

            try
            {
                result = NormalizePath(url.LocalPath);
            }
            catch (ArgumentException)
            {
                result = null;
            }

            return result;
        }

        /// <summary>
        /// Tells whether a path is a root or is inside it, on whole names
        /// </summary>
        /// <param name="path">Normalized full path</param>
        /// <param name="root">Normalized full path of an allowed file or folder</param>
        /// <param name="comparison">Comparison of the names</param>
        /// <returns>True if the path is the root or is in the root folder or in one of its subfolders</returns>
        internal static bool IsWithin(string path, string root, StringComparison comparison)
        {
            // A root of a volume ("C:\", "/") already ends with the separator
            var folderPrefix = root.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                                   ? root
                                   : root + Path.DirectorySeparatorChar;

            return string.Equals(path, root, comparison) || path.StartsWith(folderPrefix, comparison);
        }

        /// <summary>
        /// Normalizes a path: full path against the current directory, <c>.</c> and <c>..</c> resolved, without the final
        /// separators except for the root of a volume
        /// </summary>
        /// <param name="path">Absolute or relative path</param>
        /// <returns>Normalized path</returns>
        /// <exception cref="ArgumentException">The path is not valid</exception>
        internal static string NormalizePath(string path)
        {
            var result = HtmlSource.GetFullPath(path);
            var root   = Path.GetPathRoot(result) ?? string.Empty;

            if (result.Length > root.Length)
            {
                result = result.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }

            return result;
        }

        #endregion
    }
}
