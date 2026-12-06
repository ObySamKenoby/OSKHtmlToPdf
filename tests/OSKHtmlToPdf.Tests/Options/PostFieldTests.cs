using System;
using System.IO;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Tests.Options
{
    /// <summary>
    /// Tests on the fields of a POST: creation of text and file fields and checks of the arguments
    /// </summary>
    [TestClass]
    public class PostFieldTests
    {
        #region Methods

        /// <summary>
        /// A text field keeps name and value, also empty
        /// </summary>
        [TestMethod]
        public void Text_NameAndValue_IsTextField()
        {
            // Act
            var field = PostField.Text("name", string.Empty);

            // Assert
            Assert.AreEqual("name", field.Name);
            Assert.AreEqual(string.Empty, field.Value);
            Assert.IsFalse(field.IsFile);
            Assert.AreEqual("name", field.ToString());
        }

        /// <summary>
        /// A file field resolves the relative path against the current directory at the creation
        /// </summary>
        [TestMethod]
        public void File_RelativePath_IsFileFieldWithFullPath()
        {
            // Act
            var field = PostField.File("upload", "data.bin");

            // Assert
            Assert.AreEqual("upload", field.Name);
            Assert.AreEqual(Path.GetFullPath("data.bin"), field.Value);
            Assert.IsTrue(field.IsFile);
            Assert.AreEqual("upload (" + field.Value + ")", field.ToString());
        }

        /// <summary>
        /// Null arguments are rejected
        /// </summary>
        [TestMethod]
        public void TextAndFile_NullArguments_ThrowArgumentNullException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentNullException>(() => PostField.Text(null!, "value"));
            Assert.ThrowsExactly<ArgumentNullException>(() => PostField.Text("name", null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => PostField.File(null!, "data.bin"));
            Assert.ThrowsExactly<ArgumentNullException>(() => PostField.File("name", null!));
        }

        /// <summary>
        /// An empty name and an empty path are rejected
        /// </summary>
        [TestMethod]
        public void TextAndFile_EmptyNameOrPath_ThrowArgumentException()
        {
            // Act and assert
            Assert.ThrowsExactly<ArgumentException>(() => PostField.Text(string.Empty, "value"));
            Assert.ThrowsExactly<ArgumentException>(() => PostField.File(string.Empty, "data.bin"));
            Assert.ThrowsExactly<ArgumentException>(() => PostField.File("name", "  "));
        }

        #endregion
    }
}
