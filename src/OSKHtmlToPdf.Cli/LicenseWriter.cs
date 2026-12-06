using System;
using System.Globalization;
using System.IO;
using System.Text;
using OSKHtmlToPdf.Cli.Resources;

namespace OSKHtmlToPdf.Cli
{
    /// <summary>
    /// Writes the license of the program and the notices of the third party components (--license), embedded in the assembly so
    /// that they are available also when the executable is copied alone or published as a single file
    /// </summary>
    internal static class LicenseWriter
    {
        #region Constants

        /// <summary>
        /// Name of the embedded resource with the LICENSE file of the solution
        /// </summary>
        public const string LICENSERESOURCE = "OSKHtmlToPdf.Cli.LICENSE";

        /// <summary>
        /// Name of the embedded resource with the THIRD-PARTY-NOTICES.txt file of the solution
        /// </summary>
        public const string NOTICESRESOURCE = "OSKHtmlToPdf.Cli.THIRD-PARTY-NOTICES.txt";

        /// <summary>
        /// Name of the embedded resource with the THIRD-PARTY-NOTICES-DOTNET.txt file of the solution (notices of the .NET
        /// runtime and libraries)
        /// </summary>
        public const string DOTNETNOTICESRESOURCE = "OSKHtmlToPdf.Cli.THIRD-PARTY-NOTICES-DOTNET.txt";

        #endregion

        #region Methods

        /// <summary>
        /// Writes the license, the notices of the third party components and the notices of the .NET runtime and libraries,
        /// separated by an empty line
        /// </summary>
        /// <param name="writer">Destination of the text</param>
        /// <exception cref="InvalidOperationException">A text is not embedded in the assembly (error of the build)</exception>
        public static void Write(TextWriter writer)
        {
            writer.WriteLine(ReadResource(LICENSERESOURCE).TrimEnd());
            writer.WriteLine();
            writer.WriteLine(ReadResource(NOTICESRESOURCE).TrimEnd());
            writer.WriteLine();
            writer.WriteLine(ReadResource(DOTNETNOTICESRESOURCE).TrimEnd());
        }

        /// <summary>
        /// Reads a text embedded in the assembly
        /// </summary>
        /// <param name="name">Name of the embedded resource</param>
        /// <returns>Text of the resource, read as UTF-8</returns>
        /// <exception cref="InvalidOperationException">The resource is not embedded in the assembly</exception>
        internal static string ReadResource(string name)
        {
            string result;

            using (var stream = typeof(LicenseWriter).Assembly.GetManifestResourceStream(name))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException(
                        string.Format(CultureInfo.CurrentCulture, CliMessages.EmbeddedResourceMissing, name));
                }

                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    result = reader.ReadToEnd();
                }
            }

            return result;
        }

        #endregion
    }
}
