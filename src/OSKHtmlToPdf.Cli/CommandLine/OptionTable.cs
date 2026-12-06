using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using OSKHelpers.Logging;
using OSKHtmlToPdf.Cli.Commands;
using OSKHtmlToPdf.Cli.Resources;
using OSKHtmlToPdf.Options;

namespace OSKHtmlToPdf.Cli.CommandLine
{
    /// <summary>
    /// Explicit table of the options of the command line: each definition links the names of an option to the setting it
    /// changes, without reflection. The parser and the help are derived from this table
    /// </summary>
    internal static class OptionTable
    {
        #region Constants

        private const string LANGUAGEENGLISH = "en";
        private const string LANGUAGEITALIAN = "it";

        /// <summary>
        /// Left text of --default-header: the URL or the path of the input
        /// </summary>
        private const string DEFAULTHEADERLEFT = "[webpage]";

        /// <summary>
        /// Right text of --default-header: page number and number of pages of the document
        /// </summary>
        private const string DEFAULTHEADERRIGHT = "[page]/[topage]";

        #endregion

        #region Properties

        /// <summary>
        /// The --language option, also read before the rest of the command line so that every message, including the errors
        /// of the command line, is in the chosen language
        /// </summary>
        public static OptionDefinition                Language                       { get; }
        /// <summary>
        /// The --read-args-from-stdin option of the pdf and image commands, which runs the batch mode
        /// </summary>
        public static OptionDefinition                ReadArgumentsFromStandardInput { get; }
        /// <summary>
        /// The --dump-default-toc-xsl option of the pdf command, which replaces the conversion also in the batch mode
        /// </summary>
        public static OptionDefinition                DumpDefaultTocStyleSheet       { get; }
        /// <summary>
        /// Options accepted by every command, in the order of the help
        /// </summary>
        public static IReadOnlyList<OptionDefinition> CommonOptions                  { get; }
        /// <summary>
        /// Global, page and table of contents options of the pdf command, also those accepted by the image command, in the
        /// order of the help
        /// </summary>
        public static IReadOnlyList<OptionDefinition> PdfOptions                     { get; }
        /// <summary>
        /// Options of the image command only, in the order of the help
        /// </summary>
        public static IReadOnlyList<OptionDefinition> ImageCommandOptions            { get; }
        /// <summary>
        /// Every option of the table
        /// </summary>
        public static IReadOnlyList<OptionDefinition> AllOptions                     { get; }

        #endregion

        #region Constructors

        /// <summary>
        /// Creates the definitions of the options
        /// </summary>
        static OptionTable()
        {
            var languages = new List<KeyValuePair<string, CultureInfo>>
            {
                new KeyValuePair<string, CultureInfo>(LANGUAGEENGLISH, new CultureInfo(LANGUAGEENGLISH)),
                new KeyValuePair<string, CultureInfo>(LANGUAGEITALIAN, new CultureInfo(LANGUAGEITALIAN)),
            };

            Language = OptionDefinition.Common("language", null, nameof(CliMessages.ArgumentLanguage), nameof(CliMessages.OptionLanguage),
                (settings, value) => settings.Language = OptionValueParser.ParseChoice(value, languages));

            // The batch mode is read from the command line by Program, before the settings: the option changes no setting
            ReadArgumentsFromStandardInput = OptionDefinition.SharedGlobal("read-args-from-stdin", null, null,
                nameof(CliMessages.OptionReadArgumentsFromStandardInput), ChangeNoSetting).OnlyOnCommandLine();
            DumpDefaultTocStyleSheet       = OptionDefinition.Global("dump-default-toc-xsl", null, null, nameof(CliMessages.OptionDumpDefaultTocXsl),
                (settings, value) => settings.DumpDefaultTocStyleSheet = true).OnlyOnCommandLine();

            CommonOptions       = CreateCommonOptions();
            PdfOptions          = CreatePdfOptions();
            ImageCommandOptions = CreateImageOptions();
            AllOptions          = CommonOptions.Concat(PdfOptions).Concat(ImageCommandOptions).ToList();
        }

        #endregion

        #region Methods

        /// <summary>
        /// Creates the options accepted by every command
        /// </summary>
        /// <returns>Common options, in the order of the help</returns>
        private static List<OptionDefinition> CreateCommonOptions()
        {
            var logLevels = new List<KeyValuePair<string, LogLevel>>
            {
                new KeyValuePair<string, LogLevel>("none",  LogLevel.None),
                new KeyValuePair<string, LogLevel>("error", LogLevel.Error),
                new KeyValuePair<string, LogLevel>("warn",  LogLevel.Warning),
                new KeyValuePair<string, LogLevel>("info",  LogLevel.Info),
                new KeyValuePair<string, LogLevel>("debug", LogLevel.Debug),
            };

            return new List<OptionDefinition>
            {
                OptionDefinition.Common("help",      "h",  null,                                nameof(CliMessages.OptionHelp),
                    (settings, value) => settings.ShowHelp = true),
                OptionDefinition.Common("version",   "V",  null,                                nameof(CliMessages.OptionVersion),
                    (settings, value) => settings.ShowVersion = true),
                OptionDefinition.Common("license",   null, null,                                nameof(CliMessages.OptionLicense),
                    (settings, value) => settings.ShowLicense = true),
                OptionDefinition.Common("log-level", null, nameof(CliMessages.ArgumentLogLevel), nameof(CliMessages.OptionLogLevel),
                    (settings, value) => settings.LogLevel = OptionValueParser.ParseChoice(value, logLevels)),
                OptionDefinition.Common("quiet",     "q",  null,                                nameof(CliMessages.OptionQuiet),
                    (settings, value) => settings.LogLevel = LogLevel.None),
                OptionDefinition.Common("log-path",  null, nameof(CliMessages.ArgumentFolder),   nameof(CliMessages.OptionLogPath),
                    (settings, value) => settings.LogPath = Path.GetFullPath(value)),
                Language,
            };
        }

        /// <summary>
        /// Creates the global, page and table of contents options of the pdf command; the shared ones are accepted also by the
        /// image command
        /// </summary>
        /// <returns>Options of the pdf command, global first, in the order of the help</returns>
        private static List<OptionDefinition> CreatePdfOptions()
        {
            var orientations = new List<KeyValuePair<string, Orientation>>
            {
                new KeyValuePair<string, Orientation>(nameof(Orientation.Portrait),  Orientation.Portrait),
                new KeyValuePair<string, Orientation>(nameof(Orientation.Landscape), Orientation.Landscape),
            };
            var loadErrorHandlings = new List<KeyValuePair<string, LoadErrorHandling>>
            {
                new KeyValuePair<string, LoadErrorHandling>("abort",  LoadErrorHandling.Abort),
                new KeyValuePair<string, LoadErrorHandling>("skip",   LoadErrorHandling.Skip),
                new KeyValuePair<string, LoadErrorHandling>("ignore", LoadErrorHandling.Ignore),
            };

            return new List<OptionDefinition>
            {
                // Global options: page size and margins, metadata, compression, copies and page numbers of the document,
                // bookmarks and outline, conversion and browser
                OptionDefinition.Global("page-size",          "s",  nameof(CliMessages.ArgumentName),        nameof(CliMessages.OptionPageSize),
                    (settings, value) => settings.Document.PaperSize = PaperSize.FromName(value)),
                OptionDefinition.Global("page-width",         null, nameof(CliMessages.ArgumentLength),      nameof(CliMessages.OptionPageWidth),
                    (settings, value) => settings.Document.PageWidth = Length.Parse(value)),
                OptionDefinition.Global("page-height",        null, nameof(CliMessages.ArgumentLength),      nameof(CliMessages.OptionPageHeight),
                    (settings, value) => settings.Document.PageHeight = Length.Parse(value)),
                OptionDefinition.Global("orientation",        "O",  nameof(CliMessages.ArgumentOrientation), nameof(CliMessages.OptionOrientation),
                    (settings, value) => settings.Document.Orientation = OptionValueParser.ParseChoice(value, orientations)),
                OptionDefinition.Global("margin-top",         "T",  nameof(CliMessages.ArgumentLength),      nameof(CliMessages.OptionMarginTop),
                    (settings, value) => settings.Document.Margins.Top = Length.Parse(value)),
                OptionDefinition.Global("margin-bottom",      "B",  nameof(CliMessages.ArgumentLength),      nameof(CliMessages.OptionMarginBottom),
                    (settings, value) => settings.Document.Margins.Bottom = Length.Parse(value)),
                OptionDefinition.Global("margin-left",        "L",  nameof(CliMessages.ArgumentLength),      nameof(CliMessages.OptionMarginLeft),
                    (settings, value) => settings.Document.Margins.Left = Length.Parse(value)),
                OptionDefinition.Global("margin-right",       "R",  nameof(CliMessages.ArgumentLength),      nameof(CliMessages.OptionMarginRight),
                    (settings, value) => settings.Document.Margins.Right = Length.Parse(value)),
                OptionDefinition.Global("viewport-size",      null, nameof(CliMessages.ArgumentSize),        nameof(CliMessages.OptionViewportSize),
                    (settings, value) => settings.Document.ViewportSize = ViewportSize.Parse(value)),
                OptionDefinition.Global("title",              null, nameof(CliMessages.ArgumentText),        nameof(CliMessages.OptionTitle),
                    (settings, value) => settings.Document.Title = value),
                OptionDefinition.Global("no-pdf-compression", null, null,                                    nameof(CliMessages.OptionNoPdfCompression),
                    (settings, value) => settings.Document.Compression = false),
                OptionDefinition.Global("copies",             null, nameof(CliMessages.ArgumentNumber),      nameof(CliMessages.OptionCopies),
                    (settings, value) => settings.Document.Copies = OptionValueParser.ParseInteger(value)),
                OptionDefinition.Global("collate",            null, null,                                    nameof(CliMessages.OptionCollate),
                    (settings, value) => settings.Document.Collate = true),
                OptionDefinition.Global("no-collate",         null, null,                                    nameof(CliMessages.OptionNoCollate),
                    (settings, value) => settings.Document.Collate = false),
                OptionDefinition.Global("grayscale",          "g",  null,                                    nameof(CliMessages.OptionGrayscale),
                    (settings, value) => settings.Document.Grayscale = true),
                OptionDefinition.Global("page-offset",        null, nameof(CliMessages.ArgumentNumber),      nameof(CliMessages.OptionPageOffset),
                    (settings, value) => settings.Document.PageOffset = OptionValueParser.ParseInteger(value)),
                OptionDefinition.Global("outline",            null, null,                                    nameof(CliMessages.OptionOutline),
                    (settings, value) => settings.Document.Outline = true),
                OptionDefinition.Global("no-outline",         null, null,                                    nameof(CliMessages.OptionNoOutline),
                    (settings, value) => settings.Document.Outline = false),
                OptionDefinition.Global("outline-depth",      null, nameof(CliMessages.ArgumentNumber),      nameof(CliMessages.OptionOutlineDepth),
                    (settings, value) => settings.Document.OutlineDepth = OptionValueParser.ParseInteger(value)),
                OptionDefinition.Global("dump-outline",       null, nameof(CliMessages.ArgumentPath),        nameof(CliMessages.OptionDumpOutline),
                    (settings, value) => settings.DumpOutline = OptionValueParser.ParseOutputFilePath(value)),
                DumpDefaultTocStyleSheet,
                OptionDefinition.Global("load-concurrency",   null, nameof(CliMessages.ArgumentNumber),      nameof(CliMessages.OptionLoadConcurrency),
                    (settings, value) => settings.Document.LoadConcurrency = OptionValueParser.ParseInteger(value)),
                OptionDefinition.SharedGlobal("timeout",    null, nameof(CliMessages.ArgumentSeconds), nameof(CliMessages.OptionTimeout),
                    (settings, value) => settings.Timeout = OptionValueParser.ParseTimeout(value)),
                OptionDefinition.SharedGlobal("browser",    null, nameof(CliMessages.ArgumentPath),    nameof(CliMessages.OptionBrowser),
                    (settings, value) => settings.Browser.ExecutablePath = value).OnlyOnCommandLine(),
                OptionDefinition.SharedGlobal("no-sandbox", null, null,                                nameof(CliMessages.OptionNoSandbox),
                    (settings, value) => settings.Browser.Sandbox = false).OnlyOnCommandLine(),
                ReadArgumentsFromStandardInput,

                // Global options: network of the conversion, shared by every object
                OptionDefinition.SharedGlobal("proxy",                      "p",  nameof(CliMessages.ArgumentProxy), nameof(CliMessages.OptionProxy),
                    (settings, value) => settings.Network.Proxy = OptionValueParser.ParseProxy(value)),
                OptionDefinition.SharedGlobal("bypass-proxy-for",           null, nameof(CliMessages.ArgumentHost),  nameof(CliMessages.OptionBypassProxyFor),
                    (settings, value) => settings.ProxyBypassList.Add(value)),
                OptionDefinition.SharedGlobalWithTwoArguments("cookie",      nameof(CliMessages.ArgumentName),  nameof(CliMessages.ArgumentValue),
                    nameof(CliMessages.OptionCookie),
                    (settings, name, value) => settings.Network.Cookies.Add(new Cookie { Name = name, Value = value })),
                OptionDefinition.SharedGlobal("cookie-jar",                 null, nameof(CliMessages.ArgumentPath),  nameof(CliMessages.OptionCookieJar),
                    (settings, value) => settings.CookieJar = OptionValueParser.ParseOutputFilePath(value)),
                OptionDefinition.SharedGlobal("ignore-certificate-errors",  null, null,                              nameof(CliMessages.OptionIgnoreCertificateErrors),
                    (settings, value) => settings.Network.IgnoreCertificateErrors = true),
                OptionDefinition.SharedGlobal("allow-local-network-access", null, null,                              nameof(CliMessages.OptionAllowLocalNetworkAccess),
                    (settings, value) => settings.Browser.AllowLocalNetworkAccess = true).OnlyOnCommandLine(),

                // Page options: loading and appearance of each page object
                OptionDefinition.Page("background",                      null, null,                                     nameof(CliMessages.OptionBackground),
                    (page, value) => page.Web.Background = true),
                OptionDefinition.Page("no-background",                   null, null,                                     nameof(CliMessages.OptionNoBackground),
                    (page, value) => page.Web.Background = false),
                OptionDefinition.SharedPage("print-media-type",          null, null,                                     nameof(CliMessages.OptionPrintMediaType),
                    (page, value) => page.Web.MediaType = MediaType.Print),
                OptionDefinition.SharedPage("no-print-media-type",       null, null,                                     nameof(CliMessages.OptionNoPrintMediaType),
                    (page, value) => page.Web.MediaType = MediaType.Screen),
                OptionDefinition.SharedPage("zoom",                      null, nameof(CliMessages.ArgumentFactor),       nameof(CliMessages.OptionZoom),
                    (page, value) => page.Web.Zoom = OptionValueParser.ParseDouble(value)),
                OptionDefinition.SharedPage("user-style-sheet",          null, nameof(CliMessages.ArgumentLocation),     nameof(CliMessages.OptionUserStyleSheet),
                    (page, value) => page.Web.UserStyleSheet = value),
                OptionDefinition.SharedPage("enable-javascript",         null, null,                                     nameof(CliMessages.OptionEnableJavaScript),
                    (page, value) => page.Web.EnableJavaScript = true),
                OptionDefinition.SharedPage("disable-javascript",        "n",  null,                                     nameof(CliMessages.OptionDisableJavaScript),
                    (page, value) => page.Web.EnableJavaScript = false),
                OptionDefinition.SharedPage("javascript-delay",          null, nameof(CliMessages.ArgumentMilliseconds), nameof(CliMessages.OptionJavaScriptDelay),
                    (page, value) => page.Load.JavaScriptDelay = TimeSpan.FromMilliseconds(OptionValueParser.ParseInteger(value))),
                OptionDefinition.SharedPage("window-status",             null, nameof(CliMessages.ArgumentText),         nameof(CliMessages.OptionWindowStatus),
                    (page, value) => page.Load.WindowStatus = value),
                OptionDefinition.SharedPage("run-script",                null, nameof(CliMessages.ArgumentScript),       nameof(CliMessages.OptionRunScript),
                    (page, value) => page.Load.RunScripts.Add(value)),
                OptionDefinition.SharedPage("debug-javascript",          null, null,                                     nameof(CliMessages.OptionDebugJavaScript),
                    (page, value) => page.Load.DebugJavaScript = true),
                OptionDefinition.SharedPage("no-debug-javascript",       null, null,                                     nameof(CliMessages.OptionNoDebugJavaScript),
                    (page, value) => page.Load.DebugJavaScript = false),
                OptionDefinition.SharedPage("load-error-handling",       null, nameof(CliMessages.ArgumentHandling),     nameof(CliMessages.OptionLoadErrorHandling),
                    (page, value) => page.Load.ErrorHandling = OptionValueParser.ParseChoice(value, loadErrorHandlings)),
                OptionDefinition.SharedPage("load-media-error-handling", null, nameof(CliMessages.ArgumentHandling),     nameof(CliMessages.OptionLoadMediaErrorHandling),
                    (page, value) => page.Load.ResourceErrorHandling = OptionValueParser.ParseChoice(value, loadErrorHandlings)),
                OptionDefinition.Page("enable-external-links",           null, null,                                     nameof(CliMessages.OptionEnableExternalLinks),
                    (page, value) => page.ExternalLinks = true),
                OptionDefinition.Page("disable-external-links",          null, null,                                     nameof(CliMessages.OptionDisableExternalLinks),
                    (page, value) => page.ExternalLinks = false),
                OptionDefinition.Page("enable-internal-links",           null, null,                                     nameof(CliMessages.OptionEnableInternalLinks),
                    (page, value) => page.InternalLinks = true),
                OptionDefinition.Page("disable-internal-links",          null, null,                                     nameof(CliMessages.OptionDisableInternalLinks),
                    (page, value) => page.InternalLinks = false),
                OptionDefinition.Page("include-in-outline",              null, null,                                     nameof(CliMessages.OptionIncludeInOutline),
                    (page, value) => page.IncludeInOutline = true),
                OptionDefinition.Page("exclude-from-outline",            null, null,                                     nameof(CliMessages.OptionExcludeFromOutline),
                    (page, value) => page.IncludeInOutline = false),
                OptionDefinition.Page("enable-toc-back-links",           null, null,                                     nameof(CliMessages.OptionEnableTocBackLinks),
                    (page, value) => page.TableOfContentsBackLinks = true),
                OptionDefinition.Page("disable-toc-back-links",          null, null,                                     nameof(CliMessages.OptionDisableTocBackLinks),
                    (page, value) => page.TableOfContentsBackLinks = false),
                OptionDefinition.SharedPageSource("encoding",            null, nameof(CliMessages.ArgumentEncoding),     nameof(CliMessages.OptionEncoding),
                    (source, value) => source.Encoding = OptionValueParser.ParseEncoding(value)),

                // Page options: requests of each page object, inherited by its header and footer documents (except the POST)
                OptionDefinition.SharedPageWithTwoArguments("custom-header", nameof(CliMessages.ArgumentName),     nameof(CliMessages.ArgumentValue),
                    nameof(CliMessages.OptionCustomHeader),
                    (page, name, value) => page.Requests.Headers[name] = value),
                OptionDefinition.SharedPage("custom-header-propagation",    null, null,                                 nameof(CliMessages.OptionCustomHeaderPropagation),
                    (page, value) => page.Requests.PropagateHeaders = true),
                OptionDefinition.SharedPage("no-custom-header-propagation", null, null,                                 nameof(CliMessages.OptionNoCustomHeaderPropagation),
                    (page, value) => page.Requests.PropagateHeaders = false),
                OptionDefinition.SharedPageWithTwoArguments("post",          nameof(CliMessages.ArgumentName),     nameof(CliMessages.ArgumentValue),
                    nameof(CliMessages.OptionPost),
                    (page, name, value) => page.Requests.PostFields.Add(PostField.Text(name, value))),
                OptionDefinition.SharedPageWithTwoArguments("post-file",     nameof(CliMessages.ArgumentName),     nameof(CliMessages.ArgumentPath),
                    nameof(CliMessages.OptionPostFile),
                    (page, name, path) => page.Requests.PostFields.Add(PostField.File(name, path))),
                OptionDefinition.SharedPage("username",                     null, nameof(CliMessages.ArgumentUser),     nameof(CliMessages.OptionUserName),
                    (page, value) => page.Requests.UserName = value),
                OptionDefinition.SharedPage("password",                     null, nameof(CliMessages.ArgumentPassword), nameof(CliMessages.OptionPassword),
                    (page, value) => page.Requests.Password = value),
                OptionDefinition.SharedPage("enable-local-file-access",     null, null,                                 nameof(CliMessages.OptionEnableLocalFileAccess),
                    (page, value) => page.Requests.LocalFileAccess = true),
                OptionDefinition.SharedPage("disable-local-file-access",    null, null,                                 nameof(CliMessages.OptionDisableLocalFileAccess),
                    (page, value) => page.Requests.LocalFileAccess = false),
                OptionDefinition.SharedPage("allow",                        null, nameof(CliMessages.ArgumentPath),     nameof(CliMessages.OptionAllow),
                    (page, value) => page.Requests.AllowedPaths.Add(Path.GetFullPath(value))),
                OptionDefinition.SharedPage("images",                       null, null,                                 nameof(CliMessages.OptionImages),
                    (page, value) => page.Requests.LoadImages = true),
                OptionDefinition.SharedPage("no-images",                    null, null,                                 nameof(CliMessages.OptionNoImages),
                    (page, value) => page.Requests.LoadImages = false),

                // Page options: header and footer of each page object, ignored by the library for the covers
                OptionDefinition.Page("header-left",             null, nameof(CliMessages.ArgumentText),     nameof(CliMessages.OptionHeaderLeft),
                    (page, value) => page.Header.Left = value),
                OptionDefinition.Page("header-center",           null, nameof(CliMessages.ArgumentText),     nameof(CliMessages.OptionHeaderCenter),
                    (page, value) => page.Header.Center = value),
                OptionDefinition.Page("header-right",            null, nameof(CliMessages.ArgumentText),     nameof(CliMessages.OptionHeaderRight),
                    (page, value) => page.Header.Right = value),
                OptionDefinition.Page("header-font-name",        null, nameof(CliMessages.ArgumentName),     nameof(CliMessages.OptionHeaderFontName),
                    (page, value) => page.Header.FontName = value),
                OptionDefinition.Page("header-font-size",        null, nameof(CliMessages.ArgumentPoints),   nameof(CliMessages.OptionHeaderFontSize),
                    (page, value) => page.Header.FontSize = OptionValueParser.ParseDouble(value)),
                OptionDefinition.Page("header-line",             null, null,                                 nameof(CliMessages.OptionHeaderLine),
                    (page, value) => page.Header.Line = true),
                OptionDefinition.Page("no-header-line",          null, null,                                 nameof(CliMessages.OptionNoHeaderLine),
                    (page, value) => page.Header.Line = false),
                OptionDefinition.Page("header-spacing",          null, nameof(CliMessages.ArgumentLength),   nameof(CliMessages.OptionHeaderSpacing),
                    (page, value) => page.Header.Spacing = Length.Parse(value)),
                OptionDefinition.PageSource("header-html",       null, nameof(CliMessages.ArgumentLocation), nameof(CliMessages.OptionHeaderHtml),
                    (source, value) => source.HeaderHtml = OptionValueParser.ParseDocumentLocation(value)),
                OptionDefinition.Page("footer-left",             null, nameof(CliMessages.ArgumentText),     nameof(CliMessages.OptionFooterLeft),
                    (page, value) => page.Footer.Left = value),
                OptionDefinition.Page("footer-center",           null, nameof(CliMessages.ArgumentText),     nameof(CliMessages.OptionFooterCenter),
                    (page, value) => page.Footer.Center = value),
                OptionDefinition.Page("footer-right",            null, nameof(CliMessages.ArgumentText),     nameof(CliMessages.OptionFooterRight),
                    (page, value) => page.Footer.Right = value),
                OptionDefinition.Page("footer-font-name",        null, nameof(CliMessages.ArgumentName),     nameof(CliMessages.OptionFooterFontName),
                    (page, value) => page.Footer.FontName = value),
                OptionDefinition.Page("footer-font-size",        null, nameof(CliMessages.ArgumentPoints),   nameof(CliMessages.OptionFooterFontSize),
                    (page, value) => page.Footer.FontSize = OptionValueParser.ParseDouble(value)),
                OptionDefinition.Page("footer-line",             null, null,                                 nameof(CliMessages.OptionFooterLine),
                    (page, value) => page.Footer.Line = true),
                OptionDefinition.Page("no-footer-line",          null, null,                                 nameof(CliMessages.OptionNoFooterLine),
                    (page, value) => page.Footer.Line = false),
                OptionDefinition.Page("footer-spacing",          null, nameof(CliMessages.ArgumentLength),   nameof(CliMessages.OptionFooterSpacing),
                    (page, value) => page.Footer.Spacing = Length.Parse(value)),
                OptionDefinition.PageSource("footer-html",       null, nameof(CliMessages.ArgumentLocation), nameof(CliMessages.OptionFooterHtml),
                    (source, value) => source.FooterHtml = OptionValueParser.ParseDocumentLocation(value)),
                OptionDefinition.Page("default-header",          null, null,                                 nameof(CliMessages.OptionDefaultHeader),
                    (page, value) => ApplyDefaultHeader(page)),
                OptionDefinition.PageWithTwoArguments("replace",       nameof(CliMessages.ArgumentName),     nameof(CliMessages.ArgumentValue),
                    nameof(CliMessages.OptionReplace),
                    (page, name, value) => page.Replacements[name] = value),

                // Table of contents options: written after the keyword toc
                OptionDefinition.TableOfContents("toc-header-text",       nameof(CliMessages.ArgumentText),   nameof(CliMessages.OptionTocHeaderText),
                    (toc, value) => toc.Title = value),
                OptionDefinition.TableOfContents("toc-level-indentation", nameof(CliMessages.ArgumentLength), nameof(CliMessages.OptionTocLevelIndentation),
                    (toc, value) => toc.LevelIndentation = Length.Parse(value)),
                OptionDefinition.TableOfContents("toc-text-size-shrink",  nameof(CliMessages.ArgumentFactor), nameof(CliMessages.OptionTocTextSizeShrink),
                    (toc, value) => toc.TextSizeShrink = OptionValueParser.ParseDouble(value)),
                OptionDefinition.TableOfContents("disable-dotted-lines",  null,                               nameof(CliMessages.OptionDisableDottedLines),
                    (toc, value) => toc.DottedLines = false),
                OptionDefinition.TableOfContents("disable-toc-links",     null,                               nameof(CliMessages.OptionDisableTocLinks),
                    (toc, value) => toc.Links = false),
                OptionDefinition.TableOfContents("xsl-style-sheet",       nameof(CliMessages.ArgumentPath),   nameof(CliMessages.OptionXslStyleSheet),
                    (toc, value) => toc.StyleSheet = Path.GetFullPath(value)),
            };
        }

        /// <summary>
        /// Creates the options of the image command only; the image command accepts also the shared global and page options
        /// of <see cref="PdfOptions"/>
        /// </summary>
        /// <returns>Options of the image command, in the order of the help</returns>
        private static List<OptionDefinition> CreateImageOptions()
        {
            // Every extension of every format: png, jpg, jpeg, webp
            var formats = ImageFormat.Values
                .SelectMany(format => format.Extensions.Select(extension => new KeyValuePair<string, ImageFormat>(extension, format)))
                .ToList();

            return new List<OptionDefinition>
            {
                OptionDefinition.Image("width",               null, nameof(CliMessages.ArgumentPixels), nameof(CliMessages.OptionWidth),
                    (settings, value) => settings.Image.Width = OptionValueParser.ParseInteger(value)),
                OptionDefinition.Image("height",              null, nameof(CliMessages.ArgumentPixels), nameof(CliMessages.OptionHeight),
                    (settings, value) => settings.Image.Height = OptionValueParser.ParseInteger(value)),
                OptionDefinition.Image("enable-smart-width",  null, null,                               nameof(CliMessages.OptionEnableSmartWidth),
                    (settings, value) => settings.Image.SmartWidth = true),
                OptionDefinition.Image("disable-smart-width", null, null,                               nameof(CliMessages.OptionDisableSmartWidth),
                    (settings, value) => settings.Image.SmartWidth = false),
                OptionDefinition.Image("crop-x",              null, nameof(CliMessages.ArgumentPixels), nameof(CliMessages.OptionCropX),
                    (settings, value) => GetCrop(settings).X = OptionValueParser.ParseInteger(value)),
                OptionDefinition.Image("crop-y",              null, nameof(CliMessages.ArgumentPixels), nameof(CliMessages.OptionCropY),
                    (settings, value) => GetCrop(settings).Y = OptionValueParser.ParseInteger(value)),
                OptionDefinition.Image("crop-w",              null, nameof(CliMessages.ArgumentPixels), nameof(CliMessages.OptionCropWidth),
                    (settings, value) => GetCrop(settings).Width = OptionValueParser.ParseInteger(value)),
                OptionDefinition.Image("crop-h",              null, nameof(CliMessages.ArgumentPixels), nameof(CliMessages.OptionCropHeight),
                    (settings, value) => GetCrop(settings).Height = OptionValueParser.ParseInteger(value)),
                OptionDefinition.Image("format",              "f",  nameof(CliMessages.ArgumentFormat), nameof(CliMessages.OptionFormat),
                    (settings, value) => settings.Format = OptionValueParser.ParseChoice(value, formats)),
                OptionDefinition.Image("quality",             null, nameof(CliMessages.ArgumentNumber), nameof(CliMessages.OptionQuality),
                    (settings, value) => ApplyQuality(settings, OptionValueParser.ParseInteger(value))),
                OptionDefinition.Image("transparent",         null, null,                               nameof(CliMessages.OptionTransparent),
                    (settings, value) => settings.Image.Transparent = true),
                OptionDefinition.Image("no-transparent",      null, null,                               nameof(CliMessages.OptionNoTransparent),
                    (settings, value) => settings.Image.Transparent = false),
            };
        }

        /// <summary>
        /// Action of an option that changes no setting, because it is read directly from the command line
        /// </summary>
        /// <param name="settings">Settings of the conversion command, unchanged</param>
        /// <param name="value">Value of the option, empty</param>
        private static void ChangeNoSetting(ConversionCommandSettings settings, string value)
        {
        }

        /// <summary>
        /// Gets the crop area of the image, created by the first crop option: the coordinates not given start from the edge
        /// of the page and the sizes not given reach its end
        /// </summary>
        /// <param name="settings">Settings of the image command</param>
        /// <returns>Crop area of the image</returns>
        private static CropArea GetCrop(ImageCommandSettings settings)
        {
            if (settings.Image.Crop == null)
            {
                settings.Image.Crop = new CropArea();
            }

            return settings.Image.Crop;
        }

        /// <summary>
        /// Applies --quality, remembering that it is given so that the command can warn when the format ignores it
        /// </summary>
        /// <param name="settings">Settings of the image command</param>
        /// <param name="quality">Quality from 0 to 100</param>
        private static void ApplyQuality(ImageCommandSettings settings, int quality)
        {
            settings.Image.Quality = quality;
            settings.QualityGiven  = true;
        }

        /// <summary>
        /// Applies --default-header: the input of the object on the left, the page number and the number of pages on the
        /// right, and the line under the header. Unlike wkhtmltopdf the top margin is not changed, because it grows by itself
        /// when the header does not fit in it
        /// </summary>
        /// <param name="page">Page object</param>
        private static void ApplyDefaultHeader(PdfObjectOptions page)
        {
            page.Header.Left  = DEFAULTHEADERLEFT;
            page.Header.Right = DEFAULTHEADERRIGHT;
            page.Header.Line  = true;
        }

        #endregion
    }
}
