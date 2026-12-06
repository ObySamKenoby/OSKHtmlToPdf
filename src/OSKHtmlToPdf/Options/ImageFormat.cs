using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Format of an image produced by <see cref="ImageOptions"/>, with its file extensions, its MIME type and the options it
    /// supports
    /// </summary>
    /// <remarks>
    /// Only the formats encoded by Chromium are available: PNG, JPEG and WebP.
    /// </remarks>
    public sealed record ImageFormat
    {
        #region Values

        /// <summary>
        /// PNG: lossless compression, with alpha channel; the quality is ignored
        /// </summary>
        public static readonly ImageFormat Png = new(0, "png", "image/png", false, true, "png");

        /// <summary>
        /// JPEG: lossy compression with the quality, without alpha channel
        /// </summary>
        public static readonly ImageFormat Jpeg = new(1, "jpeg", "image/jpeg", true, false, "jpg", "jpeg");

        /// <summary>
        /// WebP: lossy compression with the quality, with alpha channel
        /// </summary>
        public static readonly ImageFormat WebP = new(2, "webp", "image/webp", true, true, "webp");

        #endregion

        #region Constants

        /// <summary>
        /// Separator between the name and the extension of a file
        /// </summary>
        private const char EXTENSIONSEPARATOR = '.';

        #endregion

        #region Properties

        /// <summary>
        /// Identifier of the format
        /// </summary>
        public int                   Id                   { get; init; }
        /// <summary>
        /// Name of the format, in lower case (e.g. "png"); also the format of the screenshot in the DevTools protocol
        /// </summary>
        public string                Name                 { get; init; }
        /// <summary>
        /// MIME type of the format (e.g. "image/png")
        /// </summary>
        public string                MimeType             { get; init; }
        /// <summary>
        /// The format uses <see cref="ImageOptions.Quality"/>: true for a lossy compression
        /// </summary>
        public bool                  SupportsQuality      { get; init; }
        /// <summary>
        /// The format has an alpha channel, so it accepts <see cref="ImageOptions.Transparent"/>
        /// </summary>
        public bool                  SupportsTransparency { get; init; }
        /// <summary>
        /// File extensions of the format, in lower case and without the dot; the first one is the preferred extension
        /// </summary>
        public IReadOnlyList<string> Extensions           { get; init; }

        /// <summary>
        /// Formats by identifier
        /// </summary>
        public static IReadOnlyDictionary<int, ImageFormat> ValuesDictionary { get; }

        /// <summary>
        /// Available formats, ordered by identifier
        /// </summary>
        public static IReadOnlyList<ImageFormat> Values { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Collects the formats declared as public static fields
        /// </summary>
        static ImageFormat()
        {
            var dictionary = new Dictionary<int, ImageFormat>();
            var fields     = typeof(ImageFormat).GetFields(BindingFlags.Public | BindingFlags.Static);

            foreach (var field in fields)
            {
                if (field.FieldType == typeof(ImageFormat))
                {
                    var value = (ImageFormat)field.GetValue(null)!;
                    dictionary[value.Id] = value;
                }
            }

            ValuesDictionary = dictionary;
            Values           = dictionary.Values.OrderBy(value => value.Id).ToList();
        }

        /// <summary>
        /// Creates a format
        /// </summary>
        /// <param name="id">Identifier of the format</param>
        /// <param name="name">Name of the format, in lower case</param>
        /// <param name="mimeType">MIME type of the format</param>
        /// <param name="supportsQuality">The format uses the quality</param>
        /// <param name="supportsTransparency">The format has an alpha channel</param>
        /// <param name="extensions">File extensions, in lower case and without the dot, the preferred one first</param>
        private ImageFormat(int id, string name, string mimeType, bool supportsQuality, bool supportsTransparency,
            params string[] extensions)
        {
            Id                   = id;
            Name                 = name;
            MimeType             = mimeType;
            SupportsQuality      = supportsQuality;
            SupportsTransparency = supportsTransparency;
            Extensions           = extensions;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Gets the format with the given identifier
        /// </summary>
        /// <param name="id">Identifier of the format</param>
        /// <returns>Format with the given identifier</returns>
        /// <exception cref="ArgumentOutOfRangeException">No format has the given identifier</exception>
        public static ImageFormat FromId(int id)
            => ValuesDictionary.TryGetValue(id, out var value)
                ? value
                : throw new ArgumentOutOfRangeException(
                    nameof(id), id, string.Format(CultureInfo.CurrentCulture, Messages.ImageFormatIdUnknown, id));

        /// <summary>
        /// Gets the format with the given identifier, if it exists
        /// </summary>
        /// <param name="id">Identifier of the format</param>
        /// <param name="value">Format with the given identifier; null if it does not exist</param>
        /// <returns>True if the format exists</returns>
        public static bool TryFromId(int id, [NotNullWhen(true)] out ImageFormat? value)
            => ValuesDictionary.TryGetValue(id, out value);

        /// <summary>
        /// Gets the format of a file extension, ignoring case
        /// </summary>
        /// <param name="extension">Extension, with or without the leading dot (e.g. "png", ".JPG", "jpeg"); also the value of
        /// the option <c>--format</c> of the command line</param>
        /// <returns>Format with the given extension; null if the extension is not of a supported format</returns>
        public static ImageFormat? FromExtension(string? extension)
        {
            ImageFormat? result = null;

            if (extension != null)
            {
                var name = extension.Length > 0 && extension[0] == EXTENSIONSEPARATOR ? extension.Substring(1) : extension;

                result = Values.FirstOrDefault(format => format.Extensions.Any(
                    formatExtension => string.Equals(formatExtension, name, StringComparison.OrdinalIgnoreCase)));
            }

            return result;
        }

        /// <summary>
        /// Converts a format to its identifier
        /// </summary>
        /// <param name="value">Format to convert</param>
        public static implicit operator int(ImageFormat value)
            => value.Id;

        /// <summary>
        /// Converts an identifier to its format
        /// </summary>
        /// <param name="id">Identifier of the format</param>
        /// <exception cref="ArgumentOutOfRangeException">No format has the given identifier</exception>
        public static implicit operator ImageFormat(int id)
            => FromId(id);

        /// <summary>
        /// Returns the name of the format
        /// </summary>
        /// <returns>Name of the format</returns>
        public override string ToString()
            => Name;

        #endregion
    }
}
