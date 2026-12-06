using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Reading and writing of a cookie file in the Netscape format, the format of the <c>cookies.txt</c> files of curl and wget
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every cookie is a line with seven fields separated by tabs: domain, <c>TRUE</c> if the cookie is valid also for the
    /// subdomains, path, <c>TRUE</c> if the cookie is sent only over secure connections, expiry in seconds since 1/1/1970 UTC
    /// (0 for a session cookie), name and value. The domain of an <c>HttpOnly</c> cookie has the prefix <c>#HttpOnly_</c>; the
    /// other lines that start with <c>#</c> and the empty lines are comments.
    /// </para>
    /// <para>
    /// A domain cookie (valid also for the subdomains) has the domain with the initial dot, both in the file and in
    /// <see cref="Cookie.Domain"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// foreach (var cookie in CookieFile.Read("cookies.txt"))
    /// {
    ///     document.Network.Cookies.Add(cookie);
    /// }
    /// </code>
    /// </example>
    public static class CookieFile
    {
        #region Constants

        /// <summary>
        /// First line of the files written, which identifies the format
        /// </summary>
        private const string HEADERLINE = "# Netscape HTTP Cookie File";

        /// <summary>
        /// Prefix of the domain of an HttpOnly cookie
        /// </summary>
        private const string HTTPONLYPREFIX = "#HttpOnly_";

        /// <summary>
        /// Start of a comment line
        /// </summary>
        private const string COMMENTPREFIX = "#";

        /// <summary>
        /// Value of a true flag
        /// </summary>
        private const string TRUEFLAG = "TRUE";

        /// <summary>
        /// Value of a false flag
        /// </summary>
        private const string FALSEFLAG = "FALSE";

        /// <summary>
        /// Separator of the fields
        /// </summary>
        private const char FIELDSEPARATOR = '\t';

        /// <summary>
        /// Separator of the lines of the files written, the one used by curl on every platform
        /// </summary>
        private const string LINESEPARATOR = "\n";

        /// <summary>
        /// Number of fields of a line
        /// </summary>
        private const int FIELDCOUNT = 7;

        /// <summary>
        /// Positions of the fields of a line
        /// </summary>
        private const int DOMAINFIELD     = 0;
        private const int SUBDOMAINSFIELD = 1;
        private const int PATHFIELD       = 2;
        private const int SECUREFIELD     = 3;
        private const int EXPIRESFIELD    = 4;
        private const int NAMEFIELD       = 5;
        private const int VALUEFIELD      = 6;

        /// <summary>
        /// Expiry of a session cookie
        /// </summary>
        private const long SESSIONEXPIRES = 0;

        /// <summary>
        /// Path of a cookie without path
        /// </summary>
        private const string DEFAULTPATH = "/";

        /// <summary>
        /// Initial dot of the domain of a domain cookie
        /// </summary>
        private const string DOMAINDOT = ".";

        #endregion

        #region Methods

        /// <summary>
        /// Reads the cookies of a file
        /// </summary>
        /// <param name="path">Path of the file, in UTF-8</param>
        /// <returns>Cookies of the file in order; empty if the file does not exist</returns>
        /// <exception cref="ArgumentNullException">The path is null</exception>
        /// <exception cref="FormatException">A line is not valid; the message is localized and has the number of the line</exception>
        /// <exception cref="IOException">The file cannot be read</exception>
        /// <exception cref="UnauthorizedAccessException">The file cannot be read</exception>
        public static IList<Cookie> Read(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            IList<Cookie> result;

            if (File.Exists(path))
            {
                result = Parse(File.ReadAllText(path, Encoding.UTF8), path);
            }
            else
            {
                result = new List<Cookie>();
            }

            return result;
        }

        /// <summary>
        /// Writes the cookies to a file, replacing it, in UTF-8 with the lines separated by <c>\n</c>
        /// </summary>
        /// <param name="path">Path of the file</param>
        /// <param name="cookies">Cookies to write, each with its domain</param>
        /// <exception cref="ArgumentNullException">The path or the cookies are null</exception>
        /// <exception cref="ArgumentException">A cookie is null, has no domain or has a field with tabs or line breaks</exception>
        /// <exception cref="IOException">The file cannot be written</exception>
        /// <exception cref="UnauthorizedAccessException">The file cannot be written</exception>
        public static void Write(string path, IEnumerable<Cookie> cookies)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            // The text is prepared before opening the file, so a cookie not valid leaves the file unchanged
            var text = Format(cookies ?? throw new ArgumentNullException(nameof(cookies)));

            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        /// <summary>
        /// Reads the cookies of the text of a file
        /// </summary>
        /// <param name="text">Text of the file, with the lines separated by <c>\n</c> or <c>\r\n</c></param>
        /// <param name="fileName">Name of the file, for the messages</param>
        /// <returns>Cookies in order</returns>
        /// <exception cref="FormatException">A line is not valid</exception>
        internal static IList<Cookie> Parse(string text, string fileName)
        {
            var result = new List<Cookie>();
            var lines  = text.Split('\n');

            for (var index = 0; index < lines.Length; index++)
            {
                var line   = lines[index].TrimEnd('\r');
                var cookie = ParseLine(line);

                if (cookie != null)
                {
                    result.Add(cookie);
                }
                else if (!IsComment(line))
                {
                    throw new FormatException(string.Format(CultureInfo.CurrentCulture, Messages.CookieFileLineInvalid, index + 1, fileName));
                }
            }

            return result;
        }

        /// <summary>
        /// Writes the text of a file with the cookies
        /// </summary>
        /// <param name="cookies">Cookies to write</param>
        /// <returns>Text of the file, with the header line and a line per cookie, each ended by <c>\n</c></returns>
        /// <exception cref="ArgumentException">A cookie is null, has no domain or has a field with tabs or line breaks</exception>
        internal static string Format(IEnumerable<Cookie> cookies)
        {
            var text = new StringBuilder();

            text.Append(HEADERLINE).Append(LINESEPARATOR).Append(LINESEPARATOR);

            foreach (var cookie in cookies)
            {
                text.Append(FormatLine(cookie)).Append(LINESEPARATOR);
            }

            return text.ToString();
        }

        /// <summary>
        /// Tells whether a line is a comment or empty, so it has no cookie
        /// </summary>
        /// <param name="line">Line of the file</param>
        /// <returns>True for an empty line and for a line that starts with # and is not an HttpOnly cookie</returns>
        private static bool IsComment(string line)
            => line.Trim().Length == 0
               || (line.StartsWith(COMMENTPREFIX, StringComparison.Ordinal) && !line.StartsWith(HTTPONLYPREFIX, StringComparison.Ordinal));

        /// <summary>
        /// Reads the cookie of a line
        /// </summary>
        /// <param name="line">Line without the line separator</param>
        /// <returns>Cookie of the line; null for a comment, an empty line or a line not valid</returns>
        private static Cookie? ParseLine(string line)
        {
            Cookie? result = null;

            var isHttpOnly = line.StartsWith(HTTPONLYPREFIX, StringComparison.Ordinal);
            var fields     = (isHttpOnly ? line.Substring(HTTPONLYPREFIX.Length) : line).Split(FIELDSEPARATOR);

            // Some programs omit the separator of an empty value at the end of the line
            if (fields.Length == FIELDCOUNT - 1)
            {
                fields = fields.Concat(new[] { string.Empty }).ToArray();
            }

            if (!IsComment(line) && fields.Length == FIELDCOUNT)
            {
                result = CreateCookie(fields, isHttpOnly);
            }

            return result;
        }

        /// <summary>
        /// Creates the cookie of the fields of a line
        /// </summary>
        /// <param name="fields">Seven fields of the line</param>
        /// <param name="isHttpOnly">True if the domain had the HttpOnly prefix</param>
        /// <returns>Cookie; null if a field is not valid</returns>
        private static Cookie? CreateCookie(string[] fields, bool isHttpOnly)
        {
            Cookie? result = null;

            var domain         = fields[DOMAINFIELD];
            var hasSubdomains  = ParseFlag(fields[SUBDOMAINSFIELD]);
            var isSecure       = ParseFlag(fields[SECUREFIELD]);
            var isExpiresValid = long.TryParse(fields[EXPIRESFIELD], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expires);

            if (domain.Length > 0 && hasSubdomains != null && isSecure != null && isExpiresValid)
            {
                // The initial dot makes the cookie valid also for the subdomains, as in System.Net.Cookie
                if (hasSubdomains.Value && !domain.StartsWith(DOMAINDOT, StringComparison.Ordinal))
                {
                    domain = DOMAINDOT + domain;
                }
                else if (!hasSubdomains.Value && domain.StartsWith(DOMAINDOT, StringComparison.Ordinal))
                {
                    domain = domain.Substring(DOMAINDOT.Length);
                }

                try
                {
                    var path   = fields[PATHFIELD].Length > 0 ? fields[PATHFIELD] : DEFAULTPATH;
                    var cookie = new Cookie(fields[NAMEFIELD], fields[VALUEFIELD], path, domain);

                    cookie.Secure   = isSecure.Value;
                    cookie.HttpOnly = isHttpOnly;

                    if (expires != SESSIONEXPIRES)
                    {
                        cookie.Expires = DateTimeOffset.FromUnixTimeSeconds(expires).UtcDateTime;
                    }

                    result = cookie;
                }
                catch (Exception ex) when (ex is CookieException || ex is ArgumentOutOfRangeException)
                {
                    // Name or value not accepted by System.Net.Cookie, or expiry out of the range of DateTime: line not valid
                    result = null;
                }
            }

            return result;
        }

        /// <summary>
        /// Reads a flag of a line
        /// </summary>
        /// <param name="field">Field of the line</param>
        /// <returns>True for TRUE, false for FALSE, without distinction between upper and lower case; null otherwise</returns>
        private static bool? ParseFlag(string field)
        {
            bool? result = null;

            if (string.Equals(field, TRUEFLAG, StringComparison.OrdinalIgnoreCase))
            {
                result = true;
            }
            else if (string.Equals(field, FALSEFLAG, StringComparison.OrdinalIgnoreCase))
            {
                result = false;
            }

            return result;
        }

        /// <summary>
        /// Writes the line of a cookie
        /// </summary>
        /// <param name="cookie">Cookie to write</param>
        /// <returns>Line without the line separator</returns>
        /// <exception cref="ArgumentException">The cookie is null, has no domain or has a field with tabs or line breaks</exception>
        private static string FormatLine(Cookie cookie)
        {
            if (cookie == null)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.OptionValueMissing, "cookies"));
            }

            var path    = string.IsNullOrEmpty(cookie.Path) ? DEFAULTPATH : cookie.Path;
            var expires = cookie.Expires == DateTime.MinValue
                              ? SESSIONEXPIRES
                              : new DateTimeOffset(cookie.Expires.ToUniversalTime()).ToUnixTimeSeconds();
            var fields  = new[]
            {
                cookie.Domain,
                FormatFlag(cookie.Domain.StartsWith(DOMAINDOT, StringComparison.Ordinal)),
                path,
                FormatFlag(cookie.Secure),
                expires.ToString(CultureInfo.InvariantCulture),
                cookie.Name,
                cookie.Value,
            };

            var isValid = cookie.Domain.Length > 0
                          && fields.All(field => field.IndexOfAny(new[] { FIELDSEPARATOR, '\r', '\n' }) < 0);

            if (!isValid)
            {
                throw new ArgumentException(string.Format(CultureInfo.CurrentCulture, Messages.CookieFileCookieInvalid, cookie.Name));
            }

            return (cookie.HttpOnly ? HTTPONLYPREFIX : string.Empty) + string.Join(FIELDSEPARATOR.ToString(), fields);
        }

        /// <summary>
        /// Writes a flag
        /// </summary>
        /// <param name="value">Value of the flag</param>
        /// <returns>TRUE or FALSE</returns>
        private static string FormatFlag(bool value)
            => value ? TRUEFLAG : FALSEFLAG;

        #endregion
    }
}
