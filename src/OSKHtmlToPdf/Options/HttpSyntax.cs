using System.Linq;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Syntax rules of HTTP used by the validation of the options: names of headers and cookies, values of headers and cookies
    /// </summary>
    internal static class HttpSyntax
    {
        #region Constants

        /// <summary>
        /// Symbols allowed in a token besides letters and digits (RFC 9110, section 5.6.2)
        /// </summary>
        private const string TOKENSYMBOLS = "!#$%&'*+-.^_`|~";

        #endregion

        #region Methods

        /// <summary>
        /// Tells whether a text is a token of RFC 9110, the syntax of the names of headers and cookies: not empty, only ASCII
        /// letters, digits and the symbols <c>!#$%&amp;'*+-.^_`|~</c>
        /// </summary>
        /// <param name="value">Text to check</param>
        /// <returns>True if the text is a token</returns>
        internal static bool IsToken(string? value)
            => !string.IsNullOrEmpty(value) && value!.All(IsTokenCharacter);

        /// <summary>
        /// Tells whether a text can be the value of a header: not null and without line breaks or null characters, which would
        /// split the request
        /// </summary>
        /// <param name="value">Text to check</param>
        /// <returns>True if the text can be the value of a header</returns>
        internal static bool IsFieldValue(string? value)
            => value != null && value.All(character => character != '\r' && character != '\n' && character != '\0');

        /// <summary>
        /// Tells whether a text can be the value of a cookie: not null, without control characters and without semicolons,
        /// which separate the cookies in the <c>Cookie</c> header
        /// </summary>
        /// <param name="value">Text to check</param>
        /// <returns>True if the text can be the value of a cookie</returns>
        internal static bool IsCookieValue(string? value)
            => value != null && value.All(character => !char.IsControl(character) && character != ';');

        /// <summary>
        /// Tells whether a character is allowed in a token
        /// </summary>
        /// <param name="character">Character to check</param>
        /// <returns>True for ASCII letters and digits and for the symbols of <see cref="TOKENSYMBOLS"/></returns>
        private static bool IsTokenCharacter(char character)
            => (character >= 'a' && character <= 'z')
               || (character >= 'A' && character <= 'Z')
               || (character >= '0' && character <= '9')
               || TOKENSYMBOLS.IndexOf(character) >= 0;

        #endregion
    }
}
