using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OSKHtmlToPdf.Cli.Commands;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Reads the values of the options from the text of the command line; numbers always use "." as decimal separator,
    /// whatever the language of the system
    /// </summary>
    internal static class OptionValueParser
    {
        #region Constants

        /// <summary>
        /// Value of --proxy for a direct connection, also when the system has a proxy
        /// </summary>
        public const string NOPROXY = "none";

        /// <summary>
        /// Separator of the accepted values in the messages
        /// </summary>
        private const string CHOICESEPARATOR = ", ";

        /// <summary>
        /// Scheme of a proxy written without scheme
        /// </summary>
        private const string DEFAULTPROXYSCHEME = "http";

        /// <summary>
        /// Separator of the credentials from the host of a proxy
        /// </summary>
        private const char CREDENTIALSSEPARATOR = '@';

        /// <summary>
        /// Separator of the user name from the password of a proxy
        /// </summary>
        private const char PASSWORDSEPARATOR = ':';

        /// <summary>
        /// Characters that end the host and port of a URL
        /// </summary>
        private const string AUTHORITYEND = "/?#";

        #endregion

        #region Methods

        /// <summary>
        /// Reads a decimal number
        /// </summary>
        /// <param name="value">Text with "." as decimal separator</param>
        /// <returns>Number read</returns>
        /// <exception cref="FormatException">The text is not a finite number</exception>
        public static double ParseDouble(string value)
        {
            var isNumber = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result);

            // An overflowing number gives false on .NET Framework and infinity on .NET: both are rejected
            if (!isNumber || double.IsInfinity(result) || double.IsNaN(result))
            {
                throw new FormatException(string.Format(CultureInfo.CurrentCulture, CliMessages.ValueNotNumber, value));
            }

            return result;
        }

        /// <summary>
        /// Reads an integer number
        /// </summary>
        /// <param name="value">Text of the number</param>
        /// <returns>Number read</returns>
        /// <exception cref="FormatException">The text is not an integer in the range of <see cref="int"/></exception>
        public static int ParseInteger(string value)
        {
            var isNumber = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result);

            if (!isNumber)
            {
                throw new FormatException(string.Format(CultureInfo.CurrentCulture, CliMessages.ValueNotInteger, value));
            }

            return result;
        }

        /// <summary>
        /// Reads one of a fixed set of values, ignoring case
        /// </summary>
        /// <typeparam name="T">Type of the values</typeparam>
        /// <param name="value">Text of the value</param>
        /// <param name="choices">Accepted texts and the corresponding values, in the order shown in the messages</param>
        /// <returns>Value corresponding to the text</returns>
        /// <exception cref="FormatException">The text is not one of the accepted ones</exception>
        public static T ParseChoice<T>(string value, IReadOnlyList<KeyValuePair<string, T>> choices)
        {
            var matches = choices.Where(choice => string.Equals(choice.Key, value, StringComparison.OrdinalIgnoreCase)).ToList();

            if (matches.Count == 0)
            {
                var accepted = string.Join(CHOICESEPARATOR, choices.Select(choice => choice.Key));

                throw new FormatException(string.Format(CultureInfo.CurrentCulture, CliMessages.ValueNotChoice, value, accepted));
            }

            return matches[0].Value;
        }

        /// <summary>
        /// Reads the name of a text encoding; on .NET the code pages are available after the registration of their provider
        /// at the start of the program
        /// </summary>
        /// <param name="value">Name of the encoding (e.g. "utf-8", "windows-1252", "iso-8859-1")</param>
        /// <returns>Encoding with the given name</returns>
        /// <exception cref="FormatException">The encoding is not supported</exception>
        public static Encoding ParseEncoding(string value)
        {
            Encoding result;

            try
            {
                result = Encoding.GetEncoding(value);
            }
            catch (ArgumentException ex)
            {
                throw new FormatException(string.Format(CultureInfo.CurrentCulture, CliMessages.ValueNotEncoding, value), ex);
            }

            return result;
        }

        /// <summary>
        /// Reads the location of a header or footer document: the path of a file or a URL, not the standard input, which is
        /// reserved for the input of an object and could be read only once
        /// </summary>
        /// <param name="value">Path or URL as written</param>
        /// <returns>The value itself</returns>
        /// <exception cref="FormatException">The value is "-", the standard input</exception>
        public static string ParseDocumentLocation(string value)
        {
            if (value == ConversionCommand.STANDARDSTREAM)
            {
                throw new FormatException(CliMessages.ValueStandardInputNotAccepted);
            }

            return value;
        }

        /// <summary>
        /// Reads the path of a file written besides the PDF (e.g. the outline of --dump-outline): not the standard output,
        /// which is reserved for the PDF
        /// </summary>
        /// <param name="value">Path as written, relative to the current folder or absolute</param>
        /// <returns>Full path of the file</returns>
        /// <exception cref="FormatException">The value is "-", the standard output</exception>
        /// <exception cref="ArgumentException">The value is not a valid path</exception>
        public static string ParseOutputFilePath(string value)
        {
            if (value == ConversionCommand.STANDARDSTREAM)
            {
                throw new FormatException(CliMessages.ValueStandardOutputNotAccepted);
            }

            return Path.GetFullPath(value);
        }

        /// <summary>
        /// Reads a proxy written as <c>[scheme://][user[:password]@]host[:port]</c>, or <c>none</c> for a direct connection
        /// </summary>
        /// <remarks>
        /// Without scheme the proxy is an http proxy; without port it uses the default port of the scheme. User name and
        /// password are decoded from the URL encoding, so they can contain "@" and ":" written as %40 and %3A; the last "@"
        /// before the host ends the credentials. Scheme, path and credentials of a SOCKS proxy are checked by the validation
        /// of the library.
        /// </remarks>
        /// <param name="value">Text of the proxy</param>
        /// <returns>Options of the proxy; <see cref="ProxyOptions.Direct"/> for none, ignoring case</returns>
        /// <exception cref="FormatException">The text is not a proxy: empty user name, or not a URL with a host</exception>
        public static ProxyOptions ParseProxy(string value)
        {
            ProxyOptions result;

            if (string.Equals(value, NOPROXY, StringComparison.OrdinalIgnoreCase))
            {
                result = ProxyOptions.Direct;
            }
            else
            {
                var text           = value.Contains(Uri.SchemeDelimiter) ? value : DEFAULTPROXYSCHEME + Uri.SchemeDelimiter + value;
                var schemeEnd      = text.IndexOf(Uri.SchemeDelimiter, StringComparison.Ordinal) + Uri.SchemeDelimiter.Length;
                var authorityEnd   = text.IndexOfAny(AUTHORITYEND.ToCharArray(), schemeEnd);
                var authority      = authorityEnd >= 0 ? text.Substring(schemeEnd, authorityEnd - schemeEnd) : text.Substring(schemeEnd);
                var credentialsEnd = authority.LastIndexOf(CREDENTIALSSEPARATOR);
                string? userName   = null;
                string? password   = null;

                if (credentialsEnd >= 0)
                {
                    var credentials       = authority.Substring(0, credentialsEnd);
                    var passwordSeparator = credentials.IndexOf(PASSWORDSEPARATOR);

                    if (passwordSeparator >= 0)
                    {
                        userName = Uri.UnescapeDataString(credentials.Substring(0, passwordSeparator));
                        password = Uri.UnescapeDataString(credentials.Substring(passwordSeparator + 1));
                    }
                    else
                    {
                        userName = Uri.UnescapeDataString(credentials);
                    }
                }

                // The server is the text without the credentials, which the URI of the library must not contain
                var serverText = credentialsEnd >= 0 ? text.Remove(schemeEnd, credentialsEnd + 1) : text;
                var isServer   = Uri.TryCreate(serverText, UriKind.Absolute, out var server) && server.Host.Length > 0;

                if (!isServer || userName?.Length == 0)
                {
                    throw new FormatException(string.Format(CultureInfo.CurrentCulture, CliMessages.ValueNotProxy, value, NOPROXY));
                }

                result = new ProxyOptions { Server = server, UserName = userName, Password = password };
            }

            return result;
        }

        /// <summary>
        /// Reads a duration in seconds, where zero means no limit
        /// </summary>
        /// <param name="value">Number of seconds, also decimal</param>
        /// <returns>Duration; <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> for zero</returns>
        /// <exception cref="FormatException">The text is not a number</exception>
        /// <exception cref="OverflowException">The number is too large for a duration</exception>
        public static TimeSpan ParseTimeout(string value)
        {
            var seconds = ParseDouble(value);

            return seconds == 0 ? System.Threading.Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(seconds);
        }

        #endregion
    }
}
