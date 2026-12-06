using System;
using System.IO;

namespace OSKHtmlToPdf.Cli.Tests.TestSupport
{
    /// <summary>
    /// Empty folder of a test, deleted with its content at the disposal
    /// </summary>
    internal sealed class TemporaryFolder : IDisposable
    {
        #region Constants

        private const string ROOTFOLDER = "OSKHtmlToPdf.Cli.Tests";

        #endregion

        #region Properties

        /// <summary>
        /// Full path of the folder
        /// </summary>
        public string Path { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates a new empty folder in the temporary folder of the user
        /// </summary>
        public TemporaryFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), ROOTFOLDER, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        #endregion

        #region Methods

        /// <summary>
        /// Gets the full path of a file in the folder
        /// </summary>
        /// <param name="name">Name of the file</param>
        /// <returns>Full path</returns>
        public string GetFilePath(string name)
            => System.IO.Path.Combine(Path, name);

        /// <summary>
        /// Deletes the folder; a file still in use is left to the cleanup of the system
        /// </summary>
        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        #endregion
    }
}
