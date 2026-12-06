using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Xsl;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;

namespace OSKHtmlToPdf.Toc
{
    /// <summary>
    /// Generates the HTML of the tables of contents: reads and compiles the XSL style sheets and transforms the XML of the
    /// outline into HTML with the parameters of the options
    /// </summary>
    /// <remarks>
    /// <para>
    /// The style sheets are compiled with <see cref="XslCompiledTransform"/> (XSLT 1.0) without the function
    /// <c>document()</c> and without scripts, and are read without DTD; <c>xsl:import</c> and <c>xsl:include</c> are resolved
    /// against the file of the style sheet. The default style sheet, an embedded resource of the assembly, is compiled once
    /// for the process; a custom style sheet once for each conversion, before the loading of the pages, so that an error
    /// stops the conversion before the browser does any work.
    /// </para>
    /// <para>
    /// The parameters <c>title</c>, <c>links</c>, <c>dottedLines</c>, <c>textSizeShrink</c> and <c>levelIndentation</c> (in
    /// points) are passed to every style sheet, which can use them or ignore them.
    /// </para>
    /// </remarks>
    internal static class TocGenerator
    {
        #region Constants

        /// <summary>
        /// Name of the embedded resource of the default style sheet
        /// </summary>
        private const string STYLESHEETRESOURCE = "OSKHtmlToPdf.Toc.Toc.xsl";

        /// <summary>
        /// Names of the parameters of the style sheets
        /// </summary>
        internal const string TITLEPARAMETER            = "title";
        internal const string LINKSPARAMETER            = "links";
        internal const string DOTTEDLINESPARAMETER      = "dottedLines";
        internal const string TEXTSIZESHRINKPARAMETER   = "textSizeShrink";
        internal const string LEVELINDENTATIONPARAMETER = "levelIndentation";

        /// <summary>
        /// End of line of the text of the default style sheet, the same on every platform
        /// </summary>
        private const string NEWLINE = "\n";

        #endregion

        #region Fields

        /// <summary>
        /// Default style sheet, compiled on first use and shared by all the conversions: a compiled transformation can run
        /// on more threads at the same time
        /// </summary>
        private static readonly Lazy<XslCompiledTransform> _defaultStyleSheet;

        #endregion

        #region Properties

        /// <summary>
        /// Text of the default style sheet, with the line ends <c>\n</c> on every platform
        /// </summary>
        public static string DefaultStyleSheetText { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Reads the default style sheet from the resources of the assembly; it is compiled on first use
        /// </summary>
        static TocGenerator()
        {
            DefaultStyleSheetText = ReadDefaultStyleSheet();
            _defaultStyleSheet    = new Lazy<XslCompiledTransform>(CompileDefaultStyleSheet);
        }

        #endregion

        #region Methods

        /// <summary>
        /// Reads and compiles the custom style sheets of the tables of contents of a document, once for each path
        /// </summary>
        /// <param name="document">Validated options of the document</param>
        /// <returns>Compiled style sheet by path, as written in the options; empty without custom style sheets</returns>
        /// <exception cref="ConversionException">A style sheet is missing, cannot be read or is not valid
        /// (<see cref="ConversionError.LoadFailed"/>)</exception>
        public static IReadOnlyDictionary<string, XslCompiledTransform> LoadStyleSheets(PdfDocumentOptions document)
        {
            var result = new Dictionary<string, XslCompiledTransform>(StringComparer.Ordinal);

            foreach (var documentObject in document.Objects)
            {
                var path = documentObject.TableOfContentsOptions?.StyleSheet;

                if (path != null && !result.ContainsKey(path))
                {
                    result[path] = LoadStyleSheet(path);
                }
            }

            return result;
        }

        /// <summary>
        /// Reads and compiles a style sheet
        /// </summary>
        /// <param name="path">Path of the style sheet, relative to the current directory or absolute</param>
        /// <returns>Compiled style sheet</returns>
        /// <exception cref="ConversionException">The style sheet is missing, cannot be read or is not valid
        /// (<see cref="ConversionError.LoadFailed"/>), with the position of the error if known</exception>
        public static XslCompiledTransform LoadStyleSheet(string path)
        {
            var result = new XslCompiledTransform();

            try
            {
                var fullPath = Path.GetFullPath(path);

                // The base URI of the reader resolves xsl:import and xsl:include against the file of the style sheet
                using (var stream = File.OpenRead(fullPath))
                using (var reader = XmlReader.Create(stream, CreateReaderSettings(), new Uri(fullPath).AbsoluteUri))
                {
                    result.Load(reader, new XsltSettings(false, false), new XmlUrlResolver());
                }
            }
            catch (Exception ex)
            {
                throw new ConversionException(ConversionError.LoadFailed,
                    string.Format(CultureInfo.CurrentCulture, Messages.TocStyleSheetFailed, path, DescribeError(ex)), ex);
            }

            return result;
        }

        /// <summary>
        /// Gets the title of a table of contents: the title of the options, or the default title in the language of the user
        /// interface of the caller
        /// </summary>
        /// <param name="options">Options of the table of contents</param>
        /// <param name="uiCulture">User interface culture of the caller, read at the start of the conversion</param>
        /// <returns>Title of the table of contents</returns>
        public static string GetTitle(TableOfContentsOptions options, CultureInfo uiCulture)
            => options.Title ?? Messages.ResourceManager.GetString(nameof(Messages.TableOfContentsTitle), uiCulture)!;

        /// <summary>
        /// Generates the HTML of a table of contents from the XML of the outline
        /// </summary>
        /// <param name="options">Options of the table of contents: style sheet and parameters</param>
        /// <param name="styleSheets">Custom style sheets of the document (<see cref="LoadStyleSheets"/>)</param>
        /// <param name="outlineXml">XML of the outline, with the page numbers of the current pass</param>
        /// <param name="title">Title of the table of contents (<see cref="GetTitle"/>)</param>
        /// <returns>HTML in memory; for a custom style sheet, its relative resources are resolved against the folder of the
        /// style sheet</returns>
        /// <exception cref="ConversionException">The transformation failed (<see cref="ConversionError.LoadFailed"/>)</exception>
        public static HtmlSource Generate(TableOfContentsOptions options, IReadOnlyDictionary<string, XslCompiledTransform> styleSheets,
            string outlineXml, string title)
        {
            HtmlSource result;
            var        path = options.StyleSheet;

            if (path != null)
            {
                var html = Transform(styleSheets[path], outlineXml, options, title, path);

                result = HtmlSource.FromHtml(html, Path.GetDirectoryName(Path.GetFullPath(path)));
            }
            else
            {
                result = HtmlSource.FromHtml(Transform(_defaultStyleSheet.Value, outlineXml, options, title,
                    Messages.TocDefaultStyleSheet));
            }

            return result;
        }

        /// <summary>
        /// Transforms the XML of the outline with a style sheet
        /// </summary>
        /// <param name="styleSheet">Compiled style sheet</param>
        /// <param name="outlineXml">XML of the outline</param>
        /// <param name="options">Options of the table of contents: values of the parameters</param>
        /// <param name="title">Title of the table of contents</param>
        /// <param name="description">Description of the style sheet, for the messages</param>
        /// <returns>Output of the style sheet, encoded as UTF-8 in its declarations</returns>
        /// <exception cref="ConversionException">The transformation failed (<see cref="ConversionError.LoadFailed"/>)</exception>
        internal static string Transform(XslCompiledTransform styleSheet, string outlineXml, TableOfContentsOptions options,
            string title, string description)
        {
            string result;
            var    arguments = new XsltArgumentList();
            var    encoding  = new UTF8Encoding(false);

            arguments.AddParam(TITLEPARAMETER,            string.Empty, title);
            arguments.AddParam(LINKSPARAMETER,            string.Empty, options.Links);
            arguments.AddParam(DOTTEDLINESPARAMETER,      string.Empty, options.DottedLines);
            arguments.AddParam(TEXTSIZESHRINKPARAMETER,   string.Empty, options.TextSizeShrink);
            arguments.AddParam(LEVELINDENTATIONPARAMETER, string.Empty, options.LevelIndentation.ToPoints());

            // The output settings of the style sheet (method, doctype) with the encoding UTF-8, the one of the HTML in memory:
            // the html method writes it also in a meta element
            var settings = styleSheet.OutputSettings!.Clone();
            settings.Encoding = encoding;

            try
            {
                using (var input = XmlReader.Create(new StringReader(outlineXml), CreateReaderSettings()))
                using (var output = new MemoryStream())
                {
                    using (var writer = XmlWriter.Create(output, settings))
                    {
                        styleSheet.Transform(input, arguments, writer);
                    }

                    result = encoding.GetString(output.ToArray());
                }
            }
            catch (Exception ex)
            {
                throw new ConversionException(ConversionError.LoadFailed,
                    string.Format(CultureInfo.CurrentCulture, Messages.TocTransformFailed, description, DescribeError(ex)), ex);
            }

            return result;
        }

        /// <summary>
        /// Creates the settings of the readers of the style sheets and of the outline: DTD prohibited
        /// </summary>
        /// <returns>Reader settings</returns>
        private static XmlReaderSettings CreateReaderSettings()
            => new() { DtdProcessing = DtdProcessing.Prohibit };

        /// <summary>
        /// Describes the error of a style sheet: the message, followed by the message of the cause of an XSLT error (e.g. the
        /// XML error of a style sheet that does not compile) and by line and column, if the exception has them and the message
        /// does not already contain them
        /// </summary>
        /// <remarks>
        /// The errors of the transformation already contain file and position, written by .NET Framework as <c>(6,20)</c> and
        /// by .NET as <c>(6, 20)</c>; the errors of the compilation only the text of the error. A style sheet that is not well
        /// formed gives a compilation error caused by an <see cref="XmlException"/>, whose message already contains the same
        /// position in the localized form of the reader (e.g. <c>Line 2, position 30.</c>): the position is compared through
        /// the properties of the two exceptions, not through the text.
        /// </remarks>
        /// <param name="error">Exception of the reading, compilation or transformation</param>
        /// <returns>Description of the error</returns>
        private static string DescribeError(Exception error)
        {
            var result = error.Message;

            if (error is XsltException xsltError)
            {
                var xmlError        = xsltError.InnerException as XmlException;
                var positionInCause = xmlError != null
                                        && xmlError.LineNumber == xsltError.LineNumber
                                        && xmlError.LinePosition == xsltError.LinePosition;

                if (xsltError.InnerException != null)
                {
                    result += " " + xsltError.InnerException.Message;
                }

                if (xsltError.LineNumber > 0 && !positionInCause)
                {
                    var line   = xsltError.LineNumber.ToString(CultureInfo.InvariantCulture);
                    var column = xsltError.LinePosition.ToString(CultureInfo.InvariantCulture);

                    if (result.IndexOf("(" + line + "," + column + ")", StringComparison.Ordinal) < 0
                        && result.IndexOf("(" + line + ", " + column + ")", StringComparison.Ordinal) < 0)
                    {
                        result += " (" + line + "," + column + ")";
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Compiles the default style sheet
        /// </summary>
        /// <returns>Compiled style sheet</returns>
        private static XslCompiledTransform CompileDefaultStyleSheet()
        {
            var result = new XslCompiledTransform();

            using (var reader = XmlReader.Create(new StringReader(DefaultStyleSheetText), CreateReaderSettings()))
            {
                result.Load(reader, new XsltSettings(false, false), null);
            }

            return result;
        }

        /// <summary>
        /// Reads the default style sheet from the resources of the assembly
        /// </summary>
        /// <returns>Text of the style sheet, with the line ends <c>\n</c></returns>
        private static string ReadDefaultStyleSheet()
        {
            string result;

            using (var stream = typeof(TocGenerator).Assembly.GetManifestResourceStream(STYLESHEETRESOURCE)!)
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                // The working copy has the line ends of its platform: the text is the same everywhere
                result = reader.ReadToEnd().Replace("\r\n", NEWLINE);
            }

            return result;
        }

        #endregion
    }
}
