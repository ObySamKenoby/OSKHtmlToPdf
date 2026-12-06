using System;
using System.Linq;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the image formats: values, properties, lookup by identifier and by extension
    /// </summary>
    [TestClass]
    public class ImageFormatTests
    {
        #region Constants

        /// <summary>
        /// Number of formats: PNG, JPEG, WebP
        /// </summary>
        private const int FORMATCOUNT = 3;

        #endregion

        #region Methods

        /// <summary>
        /// All the declared formats are collected, ordered by identifier and with distinct names
        /// </summary>
        [TestMethod]
        public void Values_AllFormats_AreCollectedWithDistinctNames()
        {
            // Act
            var values = ImageFormat.Values;

            // Assert
            Assert.HasCount(FORMATCOUNT, values);
            CollectionAssert.AreEqual(Enumerable.Range(0, FORMATCOUNT).ToList(), values.Select(format => format.Id).ToList());
            Assert.HasCount(FORMATCOUNT, values.Select(format => format.Name).Distinct());
        }

        /// <summary>
        /// Each format has its MIME type and the options it supports: quality only for the lossy
        /// formats, transparency only for the formats with alpha channel
        /// </summary>
        [TestMethod]
        [DataRow(0, "png", "image/png", false, true)]
        [DataRow(1, "jpeg", "image/jpeg", true, false)]
        [DataRow(2, "webp", "image/webp", true, true)]
        public void Properties_Format_AreExpected(int id, string name, string mimeType, bool supportsQuality,
            bool supportsTransparency)
        {
            // Act
            var format = ImageFormat.FromId(id);

            // Assert
            Assert.AreEqual(name, format.Name);
            Assert.AreEqual(mimeType, format.MimeType);
            Assert.AreEqual(supportsQuality, format.SupportsQuality);
            Assert.AreEqual(supportsTransparency, format.SupportsTransparency);
            Assert.AreEqual(name, format.ToString());
        }

        /// <summary>
        /// The extensions are found ignoring case, with or without the leading dot; JPEG has two extensions, "jpg" preferred
        /// </summary>
        [TestMethod]
        [DataRow("png", 0)]
        [DataRow(".PNG", 0)]
        [DataRow("jpg", 1)]
        [DataRow("JPEG", 1)]
        [DataRow(".jpeg", 1)]
        [DataRow("webp", 2)]
        [DataRow("WebP", 2)]
        public void FromExtension_KnownExtension_ReturnsFormat(string extension, int expectedId)
        {
            // Act
            var format = ImageFormat.FromExtension(extension);

            // Assert
            Assert.AreSame(ImageFormat.FromId(expectedId), format);
        }

        /// <summary>
        /// The preferred extension of each format is the first one
        /// </summary>
        [TestMethod]
        public void Extensions_Formats_StartWithPreferredExtension()
        {
            // Act
            var preferred = ImageFormat.Values.Select(format => format.Extensions[0]).ToList();

            // Assert
            CollectionAssert.AreEqual(new[] { "png", "jpg", "webp" }, preferred);
        }

        /// <summary>
        /// Unknown extensions, the empty text, the dot alone and null give no format
        /// </summary>
        [TestMethod]
        [DataRow("bmp")]
        [DataRow("svg")]
        [DataRow("pdf")]
        [DataRow("")]
        [DataRow(".")]
        [DataRow("..png")]
        [DataRow(null)]
        public void FromExtension_UnknownExtension_ReturnsNull(string? extension)
        {
            // Act
            var format = ImageFormat.FromExtension(extension);

            // Assert
            Assert.IsNull(format);
        }

        /// <summary>
        /// A format converts to its identifier and back
        /// </summary>
        [TestMethod]
        public void ImplicitConversion_Identifier_RoundTrips()
        {
            // Act
            int id             = ImageFormat.WebP;
            ImageFormat format = id;

            // Assert
            Assert.AreSame(ImageFormat.WebP, format);
        }

        /// <summary>
        /// An unknown identifier is rejected
        /// </summary>
        [TestMethod]
        public void FromId_UnknownIdentifier_ThrowsArgumentOutOfRangeException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageFormat.FromId(FORMATCOUNT));
        }

        /// <summary>
        /// The safe lookup of an unknown identifier returns false
        /// </summary>
        [TestMethod]
        public void TryFromId_UnknownIdentifier_ReturnsFalse()
        {
            // Act
            var found = ImageFormat.TryFromId(-1, out var format);

            // Assert
            Assert.IsFalse(found);
            Assert.IsNull(format);
        }

        #endregion
    }
}
