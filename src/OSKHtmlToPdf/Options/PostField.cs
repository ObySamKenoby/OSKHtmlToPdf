using System;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Options
{
    /// <summary>
    /// Field of the form sent with the POST method to the URL of an object: a text or the content of a local file
    /// </summary>
    /// <remarks>
    /// Without files the fields are sent as <c>application/x-www-form-urlencoded</c> in UTF-8; with at least one file as
    /// <c>multipart/form-data</c>, with the name of each file and the type <c>application/octet-stream</c>. The files are read at
    /// the start of the conversion.
    /// </remarks>
    public sealed class PostField
    {
        #region Properties

        /// <summary>
        /// Name of the field, not empty
        /// </summary>
        public string Name   { get; }
        /// <summary>
        /// Text of the field, or full path of the file for a file field
        /// </summary>
        public string Value  { get; }
        /// <summary>
        /// True if the field sends the content of the file in <see cref="Value"/>
        /// </summary>
        public bool   IsFile { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a field; the public factory methods validate the arguments
        /// </summary>
        /// <param name="name">Name of the field</param>
        /// <param name="value">Text or full path of the file</param>
        /// <param name="isFile">True for a file field</param>
        private PostField(string name, string value, bool isFile)
        {
            Name   = name;
            Value  = value;
            IsFile = isFile;
        }

        #endregion

        #region Methods

        /// <summary>
        /// Creates a text field
        /// </summary>
        /// <param name="name">Name of the field, not empty</param>
        /// <param name="value">Text of the field, also empty</param>
        /// <returns>Text field</returns>
        /// <exception cref="ArgumentNullException">The name or the value is null</exception>
        /// <exception cref="ArgumentException">The name is empty</exception>
        public static PostField Text(string name, string value)
        {
            CheckName(name);

            return new PostField(name, value ?? throw new ArgumentNullException(nameof(value)), false);
        }

        /// <summary>
        /// Creates a file field; a relative path is resolved against the current directory now
        /// </summary>
        /// <param name="name">Name of the field, not empty</param>
        /// <param name="path">Path of the file; its existence is checked at the start of the conversion</param>
        /// <returns>File field</returns>
        /// <exception cref="ArgumentNullException">The name or the path is null</exception>
        /// <exception cref="ArgumentException">The name is empty, or the path is empty or not valid</exception>
        public static PostField File(string name, string path)
        {
            CheckName(name);

            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException(Messages.PostFieldPathEmpty, nameof(path));
            }

            return new PostField(name, HtmlSource.GetFullPath(path), true);
        }

        /// <summary>
        /// Describes the field for the messages: the name, followed by the path for a file field
        /// </summary>
        /// <returns>Description of the field</returns>
        public override string ToString()
            => IsFile ? Name + " (" + Value + ")" : Name;

        /// <summary>
        /// Checks the name of a field
        /// </summary>
        /// <param name="name">Name of the field</param>
        /// <exception cref="ArgumentNullException">The name is null</exception>
        /// <exception cref="ArgumentException">The name is empty</exception>
        private static void CheckName(string name)
        {
            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (name.Length == 0)
            {
                throw new ArgumentException(Messages.PostFieldNameEmpty, nameof(name));
            }
        }

        #endregion
    }
}
