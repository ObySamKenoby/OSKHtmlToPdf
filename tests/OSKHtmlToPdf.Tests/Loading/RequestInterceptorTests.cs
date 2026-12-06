using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OSKHtmlToPdf.Loading;
using OSKHtmlToPdf.Options;
using OSKHtmlToPdf.Resources;
using OSKHtmlToPdf.Tests.TestSupport;
using PuppeteerSharp;
using MessageLevel = OSKHtmlToPdf.Events.MessageLevel;

namespace OSKHtmlToPdf.Tests.Loading
{
    /// <summary>
    /// Tests on the single interception of the requests: rules needed by each document, answers to the requests, access to the
    /// local files of a local document, images not loaded and headers with and without propagation
    /// </summary>
    [TestClass]
    public class RequestInterceptorTests
    {
        #region Constants

        /// <summary>
        /// Folders of the test pages of the network options and of the loading, siblings
        /// </summary>
        private const string NETWORKFOLDER = "Network";
        private const string LOADINGFOLDER = "Loading";

        private const string LOCALPAGEFILE  = "local.html";
        private const string REMOTEPAGEFILE = "page.html";
        private const string IMAGEFILE      = "image.svg";
        private const string STYLEFILE      = "style.css";

        private const string HEADERNAME  = "X-OSK-Test";
        private const string HEADERVALUE = "header value";

        /// <summary>
        /// Credentials accepted by the authentication route of the test server, with a non ASCII password
        /// </summary>
        private const string USERNAME = "user";
        private const string PASSWORD = "pàss";

        private const string AUTHORIZATIONHEADER = "Authorization";
        private const string CONTENTTYPEHEADER   = "Content-Type";
        private const string POSTMETHOD          = "POST";
        private const string GETMETHOD           = "GET";

        /// <summary>
        /// Expression that tells, for each image of the local test page, whether it was loaded
        /// </summary>
        private const string IMAGESEXPRESSION =
            "['inside', 'subfolder', 'parent', 'case', 'outside'].map(id => document.getElementById(id).naturalWidth > 0).join(',')";

        /// <summary>
        /// Expression that reads the markers of the style sheet of the local page and of the one it imports from outside its folder
        /// </summary>
        private const string STYLESEXPRESSION =
            "['--network-css-loaded', '--css-loaded']"
            + ".map(name => getComputedStyle(document.documentElement).getPropertyValue(name).trim()).join(',')";

        /// <summary>
        /// Expression that reads the markers of the relative resources of the page of the loading: style sheet, script and image
        /// </summary>
        private const string RESOURCESEXPRESSION =
            "[getComputedStyle(document.documentElement).getPropertyValue('--css-loaded').trim(), String(window.scriptLoaded === true), "
            + "String(document.getElementById('image').naturalWidth > 0)].join(',')";

        /// <summary>
        /// Text of the page of the loading, shown in the frame of the local test page when the frame is loaded
        /// </summary>
        private const string FRAMETEXT = "LOADING-PAGE";

        #endregion

        #region Methods

        #region Rules

        /// <summary>
        /// No interception is needed for a web page with the default options, with headers propagated by the tab, or for a
        /// local document that can read every file
        /// </summary>
        [TestMethod]
        public void Create_NoRuleNeeded_ReturnsNull()
        {
            // Arrange
            var webPage    = HtmlSource.FromUrl("https://example.com/page.html");
            var propagated = new RequestOptions { PropagateHeaders = true };
            propagated.Headers[HEADERNAME] = HEADERVALUE;

            // Act and assert
            Assert.IsNull(RequestInterceptor.Create(webPage, new RequestOptions(), null, null, IgnoreMessage));
            Assert.IsNull(RequestInterceptor.Create(webPage, propagated, null, null, IgnoreMessage));
            Assert.IsNull(RequestInterceptor.Create(GetLocalPageSource(), new RequestOptions { LocalFileAccess = true }, null, null, IgnoreMessage));
        }

        /// <summary>
        /// The credentials of a proxy need the interception of every document; the credentials of a direct connection, which
        /// has no proxy to answer, and a proxy without credentials do not
        /// </summary>
        [TestMethod]
        public void Create_ProxyCredentials_ReturnsInterceptorOnlyWithServer()
        {
            // Arrange
            var webPage   = HtmlSource.FromUrl("https://example.com/page.html");
            var withUser  = new ProxyOptions { Server = new Uri("http://proxy.example.com:3128"), UserName = USERNAME };
            var direct    = ProxyOptions.Direct;
            var anonymous = new ProxyOptions { Server = new Uri("http://proxy.example.com:3128") };
            direct.UserName = USERNAME;

            // Act and assert
            Assert.IsNotNull(RequestInterceptor.Create(webPage, new RequestOptions(), null, withUser, IgnoreMessage));
            Assert.IsNull(RequestInterceptor.Create(webPage, new RequestOptions(), null, direct, IgnoreMessage));
            Assert.IsNull(RequestInterceptor.Create(webPage, new RequestOptions(), null, anonymous, IgnoreMessage));
        }

        /// <summary>
        /// The interception is needed for the HTML in memory, for a local document with limited access, for the headers only on
        /// the main request of a web page, for the images not loaded, for the POST and for the credentials
        /// </summary>
        [TestMethod]
        public void Create_RuleNeeded_ReturnsInterceptor()
        {
            // Arrange
            var webPage = HtmlSource.FromUrl("https://example.com/page.html");
            var headers = new RequestOptions();
            headers.Headers[HEADERNAME] = HEADERVALUE;

            // Act and assert
            Assert.IsNotNull(RequestInterceptor.Create(HtmlSource.FromHtml("<p></p>"), new RequestOptions(), null, null, IgnoreMessage));
            Assert.IsNotNull(RequestInterceptor.Create(GetLocalPageSource(), new RequestOptions(), null, null, IgnoreMessage));
            Assert.IsNotNull(RequestInterceptor.Create(webPage, headers, null, null, IgnoreMessage));
            Assert.IsNotNull(RequestInterceptor.Create(webPage, new RequestOptions { LoadImages = false }, null, null, IgnoreMessage));
            Assert.IsNotNull(RequestInterceptor.Create(webPage, new RequestOptions(), CreateUrlEncodedBody(), null, IgnoreMessage));
            Assert.IsNotNull(RequestInterceptor.Create(webPage, new RequestOptions { UserName = USERNAME }, null, null, IgnoreMessage));
        }

        /// <summary>
        /// The POST goes on the main request only, before the headers, which it includes also when they are propagated
        /// </summary>
        [TestMethod]
        public void Decide_MainRequestWithPost_ContinuesWithPostAndHeaders()
        {
            // Arrange
            var webPage  = HtmlSource.FromUrl("https://example.com/page.html");
            var requests = new RequestOptions { PropagateHeaders = true };
            requests.Headers[HEADERNAME] = HEADERVALUE;
            var interceptor = RequestInterceptor.Create(webPage, requests, CreateUrlEncodedBody(), null, IgnoreMessage)!;

            // Act and assert
            Assert.AreEqual(InterceptionAction.ContinueWithPost, interceptor.Decide(true, ResourceType.Document, webPage.Url!.AbsoluteUri));
            Assert.AreEqual(InterceptionAction.Continue, interceptor.Decide(false, ResourceType.Document, webPage.Url!.AbsoluteUri));
            Assert.AreEqual(HEADERVALUE, interceptor.GetMainRequestHeaders(null)[HEADERNAME]);
        }

        /// <summary>
        /// The credentials are given once for each request, and only to a server with an origin of the document, also with the
        /// default port written; the challenges of other origins and of a proxy are cancelled
        /// </summary>
        [TestMethod]
        public void DecideAuthentication_Challenges_ProvidesCredentialsOnlyToDocumentOrigins()
        {
            // Arrange
            var interceptor = RequestInterceptor.Create(HtmlSource.FromUrl("https://example.com/page.html"),
                new RequestOptions { UserName = USERNAME, Password = PASSWORD }, null, null, IgnoreMessage)!;
            interceptor.RegisterDocumentUrl("https://example.com/page.html");
            interceptor.RegisterDocumentUrl("http://redirected.example.com:8080/final.html");

            // Act and assert
            Assert.AreEqual(AuthenticationAction.ProvideCredentials, interceptor.DecideAuthentication("1", false, "https://example.com"));
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("1", false, "https://example.com"));
            Assert.AreEqual(AuthenticationAction.ProvideCredentials, interceptor.DecideAuthentication("2", false, "https://example.com:443"));
            Assert.AreEqual(AuthenticationAction.ProvideCredentials,
                interceptor.DecideAuthentication("3", false, "http://redirected.example.com:8080"));
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("4", false, "http://example.com"));
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("5", false, "https://other.example.com"));
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("6", true, "https://example.com"));
        }

        /// <summary>
        /// The credentials of the proxy are given to the challenges of the proxy, once for each request, independently of the
        /// challenge of the server of the same request; without credentials of the site the server is cancelled
        /// </summary>
        [TestMethod]
        public void DecideAuthentication_ProxyChallenges_ProvidesProxyCredentialsOnce()
        {
            // Arrange
            var proxy       = new ProxyOptions { Server = new Uri("http://proxy.example.com:3128"), UserName = USERNAME };
            var interceptor = RequestInterceptor.Create(HtmlSource.FromUrl("https://example.com/page.html"), new RequestOptions(),
                null, proxy, IgnoreMessage)!;
            interceptor.RegisterDocumentUrl("https://example.com/page.html");

            // Act and assert
            Assert.AreEqual(AuthenticationAction.ProvideCredentials, interceptor.DecideAuthentication("1", true, "http://proxy.example.com:3128"));
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("1", true, "http://proxy.example.com:3128"));
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("1", false, "https://example.com"));
            Assert.AreEqual(AuthenticationAction.ProvideCredentials, interceptor.DecideAuthentication("2", true, "http://proxy.example.com:3128"));
        }

        /// <summary>
        /// With credentials of the site and of the proxy, the same request receives both, each once
        /// </summary>
        [TestMethod]
        public void DecideAuthentication_ProxyAndSiteCredentials_ProvidesBothOnce()
        {
            // Arrange
            var proxy       = new ProxyOptions { Server = new Uri("http://proxy.example.com:3128"), UserName = "proxy-user" };
            var interceptor = RequestInterceptor.Create(HtmlSource.FromUrl("https://example.com/page.html"),
                new RequestOptions { UserName = USERNAME }, null, proxy, IgnoreMessage)!;
            interceptor.RegisterDocumentUrl("https://example.com/page.html");

            // Act and assert
            Assert.AreEqual(AuthenticationAction.ProvideCredentials, interceptor.DecideAuthentication("1", true, "http://proxy.example.com:3128"));
            Assert.AreEqual(AuthenticationAction.ProvideCredentials, interceptor.DecideAuthentication("1", false, "https://example.com"));
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("1", true, "http://proxy.example.com:3128"));
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("1", false, "https://example.com"));
        }

        /// <summary>
        /// Without credentials every challenge is cancelled, also of the origin of the document; local origins are not recorded
        /// </summary>
        [TestMethod]
        public void DecideAuthentication_NoCredentials_CancelsChallenges()
        {
            // Arrange
            var interceptor = RequestInterceptor.Create(HtmlSource.FromHtml("<p></p>"), new RequestOptions(), null, null, IgnoreMessage)!;
            interceptor.RegisterDocumentUrl("https://example.com/page.html");
            interceptor.RegisterDocumentUrl("file:///C:/page.html");

            // Act and assert
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("1", false, "https://example.com"));
            Assert.AreEqual(AuthenticationAction.CancelAuth, interceptor.DecideAuthentication("2", false, "file://"));
        }

        /// <summary>
        /// The main request is answered with the HTML in memory, goes on with the headers of a web page, or goes on unchanged
        /// </summary>
        [TestMethod]
        public void Decide_MainRequest_ServesDocumentOrAddsHeaders()
        {
            // Arrange
            var webPage = HtmlSource.FromUrl("https://example.com/page.html");
            var headers = new RequestOptions();
            headers.Headers[HEADERNAME] = HEADERVALUE;

            var inMemory    = RequestInterceptor.Create(HtmlSource.FromHtml("<p></p>"), headers, null, null, IgnoreMessage)!;
            var withHeaders = RequestInterceptor.Create(webPage, headers, null, null, IgnoreMessage)!;
            var local       = RequestInterceptor.Create(GetLocalPageSource(), new RequestOptions(), null, null, IgnoreMessage)!;

            // Act and assert
            Assert.AreEqual(InterceptionAction.RespondWithDocument, inMemory.Decide(true, ResourceType.Document, "http://oskhtmltopdf.invalid/"));
            Assert.AreEqual(InterceptionAction.ContinueWithHeaders, withHeaders.Decide(true, ResourceType.Document, webPage.Url!.AbsoluteUri));
            Assert.AreEqual(InterceptionAction.Continue, local.Decide(true, ResourceType.Document, ToUrl(GetLocalPageSource().FilePath!)));
            Assert.AreEqual(InterceptionAction.Continue, withHeaders.Decide(false, ResourceType.Document, webPage.Url!.AbsoluteUri));
        }

        /// <summary>
        /// A local document reads the files of its folder and the web resources, and the files outside its folder are blocked
        /// </summary>
        [TestMethod]
        public void Decide_LocalFile_BlocksOutsideDocumentFolder()
        {
            // Arrange
            var interceptor  = RequestInterceptor.Create(GetLocalPageSource(), new RequestOptions(), null, null, IgnoreMessage)!;
            var insideImage  =ToUrl(GetPagePath(NETWORKFOLDER, IMAGEFILE));
            var outsideImage = ToUrl(GetPagePath(LOADINGFOLDER, IMAGEFILE));
            var outsidePage  = ToUrl(GetPagePath(LOADINGFOLDER, REMOTEPAGEFILE));

            // Act and assert
            Assert.AreEqual(InterceptionAction.Continue, interceptor.Decide(false, ResourceType.Image, insideImage));
            Assert.AreEqual(InterceptionAction.Continue, interceptor.Decide(false, ResourceType.Image, "https://example.com/image.svg"));
            Assert.AreEqual(InterceptionAction.BlockFile, interceptor.Decide(false, ResourceType.Image, outsideImage));
            Assert.AreEqual(InterceptionAction.BlockFile, interceptor.Decide(false, ResourceType.Document, outsidePage));
        }

        /// <summary>
        /// With the images not loaded the images are blocked, the other resources go on
        /// </summary>
        [TestMethod]
        public void Decide_ImagesNotLoaded_BlocksOnlyImages()
        {
            // Arrange
            var interceptor = RequestInterceptor.Create(HtmlSource.FromUrl("https://example.com/page.html"),
                new RequestOptions { LoadImages = false }, null, null, IgnoreMessage)!;

            // Act and assert
            Assert.AreEqual(InterceptionAction.BlockImage, interceptor.Decide(false, ResourceType.Image, "https://example.com/image.svg"));
            Assert.AreEqual(InterceptionAction.Continue, interceptor.Decide(false, ResourceType.StyleSheet, "https://example.com/style.css"));
            Assert.AreEqual(InterceptionAction.Continue, interceptor.Decide(false, ResourceType.Script, "https://example.com/script.js"));
        }

        /// <summary>
        /// With the images not loaded, a local image outside the folder of the document is blocked as an image, without the
        /// check of the local files; the other resources outside the folder are blocked as local files
        /// </summary>
        [TestMethod]
        public void Decide_ImagesNotLoadedLocalFile_BlocksImagesBeforeFiles()
        {
            // Arrange
            var interceptor  = RequestInterceptor.Create(GetLocalPageSource(), new RequestOptions { LoadImages = false }, null, null,
                IgnoreMessage)!;
            var insideImage  = ToUrl(GetPagePath(NETWORKFOLDER, IMAGEFILE));
            var outsideImage = ToUrl(GetPagePath(LOADINGFOLDER, IMAGEFILE));
            var outsideStyle = ToUrl(GetPagePath(LOADINGFOLDER, STYLEFILE));
            var outsidePage  = ToUrl(GetPagePath(LOADINGFOLDER, REMOTEPAGEFILE));

            // Act and assert
            Assert.AreEqual(InterceptionAction.BlockImage, interceptor.Decide(false, ResourceType.Image, insideImage));
            Assert.AreEqual(InterceptionAction.BlockImage, interceptor.Decide(false, ResourceType.Image, outsideImage));
            Assert.AreEqual(InterceptionAction.BlockFile,  interceptor.Decide(false, ResourceType.StyleSheet, outsideStyle));
            Assert.AreEqual(InterceptionAction.BlockFile,  interceptor.Decide(false, ResourceType.Document, outsidePage));
        }

        /// <summary>
        /// The headers of the object are added to those of the browser and replace a header with the same name, whatever its case
        /// </summary>
        [TestMethod]
        public void GetMainRequestHeaders_BrowserHeaders_AddsAndReplaces()
        {
            // Arrange
            var requests = new RequestOptions();
            requests.Headers[HEADERNAME]   = HEADERVALUE;
            requests.Headers["user-agent"] = "Custom agent";
            var interceptor    = RequestInterceptor.Create(HtmlSource.FromUrl("https://example.com/"), requests, null, null, IgnoreMessage)!;
            var browserHeaders = new Dictionary<string, string> { ["User-Agent"] = "Chromium", ["Accept"] = "text/html" };

            // Act
            var headers = interceptor.GetMainRequestHeaders(browserHeaders);

            // Assert
            Assert.HasCount(3, headers);
            Assert.AreEqual("Custom agent", headers["User-Agent"]);
            Assert.AreEqual("text/html", headers["Accept"]);
            Assert.AreEqual(HEADERVALUE, headers[HEADERNAME]);
        }

        #endregion

        #region Local files

        /// <summary>
        /// A local page reads the files of its folder and of its subfolders (also with encoded URLs and with ..); the image, the
        /// imported style sheet and the frame outside its folder are blocked, each with a warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_LocalFileByDefault_BlocksFilesOutsideFolder()
        {
            // Arrange
            var source   = GetLocalPageSource();
            var warnings = new ConcurrentQueue<string>();

            // Act
            var results = await LoadAndEvaluateAsync(source, new RequestOptions(), warnings, IMAGESEXPRESSION, STYLESEXPRESSION);

            // Assert
            var isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            var expected  = new List<string>
            {
                GetBlockedWarning(source, GetPagePath(LOADINGFOLDER, IMAGEFILE)),
                GetBlockedWarning(source, GetPagePath(LOADINGFOLDER, STYLEFILE)),
                GetBlockedWarning(source, GetPagePath(LOADINGFOLDER, REMOTEPAGEFILE)),
            };

            // On Linux the folder with another case is another folder, outside the folder of the page
            if (!isWindows)
            {
                expected.Add(GetBlockedWarning(source, GetPagePath("NETWORK", IMAGEFILE)));
            }

            Assert.AreEqual("true,true,true," + (isWindows ? "true" : "false") + ",false", results[0]);
            Assert.AreEqual("yes,", results[1]);
            Assert.IsFalse(results[2].Contains(FRAMETEXT), results[2]);
            CollectionAssert.AreEquivalent(TestPaths.ForComparison(expected), TestPaths.ForComparison(warnings),
                string.Join(Environment.NewLine, warnings));
        }

        /// <summary>
        /// With the images not loaded a local page loads no image, and only the imported style sheet and the frame outside its
        /// folder are blocked with a warning: the image outside its folder gives no warning
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_LocalFileImagesNotLoaded_WarnsOnlyForOtherResources()
        {
            // Arrange
            var source   = GetLocalPageSource();
            var warnings = new ConcurrentQueue<string>();

            // Act
            var results = await LoadAndEvaluateAsync(source, new RequestOptions { LoadImages = false }, warnings,
                IMAGESEXPRESSION, STYLESEXPRESSION);

            // Assert
            var expected = new[]
            {
                GetBlockedWarning(source, GetPagePath(LOADINGFOLDER, STYLEFILE)),
                GetBlockedWarning(source, GetPagePath(LOADINGFOLDER, REMOTEPAGEFILE)),
            };

            Assert.AreEqual("false,false,false,false,false", results[0]);
            Assert.AreEqual("yes,", results[1]);
            Assert.IsFalse(results[2].Contains(FRAMETEXT), results[2]);
            CollectionAssert.AreEquivalent(TestPaths.ForComparison(expected), TestPaths.ForComparison(warnings),
                string.Join(Environment.NewLine, warnings));
        }

        /// <summary>
        /// The allowed paths let the local page read the files outside its folder, without warnings
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_LocalFileWithAllowedPath_LoadsAllowedFiles()
        {
            // Arrange
            var requests = new RequestOptions();
            var warnings = new ConcurrentQueue<string>();
            requests.AllowedPaths.Add(GetPagePath(LOADINGFOLDER, string.Empty));

            // Act
            var results = await LoadAndEvaluateAsync(GetLocalPageSource(), requests, warnings, IMAGESEXPRESSION, STYLESEXPRESSION);

            // Assert
            Assert.EndsWith(",true", results[0]);
            Assert.AreEqual("yes,yes", results[1]);
            Assert.Contains(FRAMETEXT, results[2]);
            Assert.IsFalse(warnings.Any(warning => !warning.Contains("NETWORK")), string.Join(Environment.NewLine, warnings));
        }

        /// <summary>
        /// With the access to every local file nothing is blocked; on Linux the folder with another case does not exist, so its
        /// image is a resource not loaded
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_LocalFileAccess_LoadsEveryFile()
        {
            // Arrange
            var source   = GetLocalPageSource();
            var warnings = new ConcurrentQueue<string>();

            // Act
            var results = await LoadAndEvaluateAsync(source, new RequestOptions { LocalFileAccess = true }, warnings,
                IMAGESEXPRESSION, STYLESEXPRESSION);

            // Assert
            var expected = new List<string>();

            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                expected.Add(string.Format(CultureInfo.CurrentCulture, Messages.ResourceLoadFailed, source,
                    ToUrl(GetPagePath("NETWORK", IMAGEFILE)), "net::ERR_FILE_NOT_FOUND"));
            }

            Assert.EndsWith(",true", results[0]);
            Assert.AreEqual("yes,yes", results[1]);
            Assert.Contains(FRAMETEXT, results[2]);
            CollectionAssert.AreEqual(expected, warnings.ToArray(), string.Join(Environment.NewLine, warnings));
        }

        /// <summary>
        /// The HTML in memory with a local base folder and a file read with an encoding follow the same rule, with the base
        /// folder and the folder of the file
        /// </summary>
        /// <param name="inMemory">HTML in memory with the base folder, instead of a file with encoding</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(true)]
        [DataRow(false)]
        public async Task LoadAsync_DocumentServedFromMemory_BlocksFilesOutsideFolder(bool inMemory)
        {
            // Arrange
            var path   = GetPagePath(NETWORKFOLDER, LOCALPAGEFILE);
            var source = inMemory
                ? HtmlSource.FromHtml(File.ReadAllText(path), GetPagePath(NETWORKFOLDER, string.Empty))
                : HtmlSource.FromFile(path, Encoding.UTF8);
            var warnings = new ConcurrentQueue<string>();

            // Act
            var results = await LoadAndEvaluateAsync(source, new RequestOptions(), warnings, IMAGESEXPRESSION, STYLESEXPRESSION);

            // Assert
            Assert.StartsWith("true,true,true,", results[0]);
            Assert.EndsWith(",false", results[0]);
            Assert.AreEqual("yes,", results[1]);
            var expected = TestPaths.ForComparison(new[] { GetBlockedWarning(source, GetPagePath(LOADINGFOLDER, IMAGEFILE)) });
            Assert.Contains(expected[0], TestPaths.ForComparison(warnings));
        }

        /// <summary>
        /// V2: fetch and XMLHttpRequest of a local page toward local files fail also inside its folder: Chromium blocks them
        /// before the interception
        /// </summary>
        /// <param name="localFileAccess">Access to every local file</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task LoadAsync_FetchAndXhrToLocalFile_AreBlockedByChromium(bool localFileAccess)
        {
            // Arrange
            var fetch = "fetch('" + IMAGEFILE + "').then(response => 'loaded', error => 'error')";
            var xhr   = "new Promise(resolve => { const request = new XMLHttpRequest(); "
                + "request.onload = () => resolve('loaded'); request.onerror = () => resolve('error'); "
                + "try { request.open('GET', '" + IMAGEFILE + "'); request.send(); } catch (e) { resolve('error'); } })";

            // Act
            var results = await LoadAndEvaluateAsync(GetLocalPageSource(), new RequestOptions { LocalFileAccess = localFileAccess },
                new ConcurrentQueue<string>(), fetch, xhr);

            // Assert
            Assert.AreEqual("error", results[0]);
            Assert.AreEqual("error", results[1]);
        }

        #endregion

        #region Images and headers

        /// <summary>
        /// With the images not loaded the server receives no request of images, the style sheet and the script are loaded and
        /// no warning is raised
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_ImagesNotLoaded_DoesNotRequestImages()
        {
            // Arrange
            var server   = TestServer.GetInstance();
            var pageUrl  = server.GetUrl(LOADINGFOLDER + "/" + REMOTEPAGEFILE + "?no-images-" + Guid.NewGuid().ToString("N"));
            var warnings = new ConcurrentQueue<string>();

            // Act
            var results = await LoadAndEvaluateAsync(HtmlSource.FromUrl(pageUrl), new RequestOptions { LoadImages = false }, warnings,
                RESOURCESEXPRESSION);

            // Assert
            var resources = server.GetRequestsFrom(pageUrl).Select(request => request.RelativeUrl).ToList();
            Assert.AreEqual("yes,true,false", results[0]);
            Assert.Contains(LOADINGFOLDER + "/" + STYLEFILE, resources);
            Assert.DoesNotContain(LOADINGFOLDER + "/" + IMAGEFILE, resources);
            Assert.IsEmpty(warnings);
        }

        /// <summary>
        /// Without propagation the headers are sent only with the main request; with propagation also with the requests of the
        /// style sheet, of the script and of the image
        /// </summary>
        /// <param name="propagate">Propagation of the headers</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task LoadAsync_Headers_SentByPropagation(bool propagate)
        {
            // Arrange
            var server      = TestServer.GetInstance();
            var relativeUrl = LOADINGFOLDER + "/" + REMOTEPAGEFILE + "?headers-" + Guid.NewGuid().ToString("N");
            var pageUrl     = server.GetUrl(relativeUrl);
            var requests    = new RequestOptions { PropagateHeaders = propagate };
            requests.Headers[HEADERNAME] = HEADERVALUE;

            // Act
            var results = await LoadAndEvaluateAsync(HtmlSource.FromUrl(pageUrl), requests, new ConcurrentQueue<string>(),
                RESOURCESEXPRESSION);

            // Assert
            var main      = server.GetRequests(relativeUrl);
            var resources = server.GetRequestsFrom(pageUrl);
            Assert.AreEqual("yes,true,true", results[0]);
            Assert.HasCount(1, main);
            Assert.AreEqual(HEADERVALUE, main[0].GetHeader(HEADERNAME));
            Assert.HasCount(3, resources);
            Assert.IsTrue(resources.All(request => request.GetHeader(HEADERNAME) == (propagate ? HEADERVALUE : null)));
        }

        #endregion

        #region Credentials and POST

        /// <summary>
        /// With the right credentials the page and its relative resources, protected too, are loaded; the password with non
        /// ASCII characters is sent in UTF-8
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_RightCredentials_LoadsPageAndResources()
        {
            // Arrange
            var server      = TestServer.GetInstance();
            var relativeUrl = GetAuthRoute() + LOADINGFOLDER + "/" + REMOTEPAGEFILE + "?credentials-" + Guid.NewGuid().ToString("N");
            var requests    = new RequestOptions { UserName = USERNAME, Password = PASSWORD };

            // Act
            var results = await LoadAndEvaluateAsync(HtmlSource.FromUrl(server.GetUrl(relativeUrl)), requests,
                new ConcurrentQueue<string>(), RESOURCESEXPRESSION);

            // Assert
            Assert.AreEqual("yes,true,true", results[0]);
            Assert.IsNotNull(server.GetRequests(relativeUrl).Last().GetHeader(AUTHORIZATIONHEADER));
        }

        /// <summary>
        /// With wrong credentials the challenge is answered once, without loops, and the page fails with the status 401; without
        /// credentials it is not answered
        /// </summary>
        /// <param name="password">Password given; null for no credentials</param>
        /// <param name="expectedRequests">Requests of the page expected by the server</param>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        [DataRow("wrong", 2)]
        [DataRow(null, 1)]
        public async Task LoadAsync_WrongOrMissingCredentials_FailsWithStatus401(string? password, int expectedRequests)
        {
            // Arrange
            var server      = TestServer.GetInstance();
            var relativeUrl = GetAuthRoute() + LOADINGFOLDER + "/" + REMOTEPAGEFILE + "?no-credentials-" + Guid.NewGuid().ToString("N");
            var requests    = new RequestOptions { UserName = password != null ? USERNAME : null, Password = password };

            // Act
            var exception = await Assert.ThrowsExactlyAsync<ConversionException>(() => LoadAndEvaluateAsync(
                HtmlSource.FromUrl(server.GetUrl(relativeUrl)), requests, new ConcurrentQueue<string>()));

            // Assert
            Assert.AreEqual(ConversionError.LoadFailed, exception.Error);
            Assert.Contains(string.Format(CultureInfo.CurrentCulture, Messages.LoadHttpStatus, 401), exception.Message);
            Assert.HasCount(expectedRequests, server.GetRequests(relativeUrl));
        }

        /// <summary>
        /// The credentials are not given to a server with an origin other than that of the document: the protected image of a
        /// local page is not loaded, and the server receives no credentials
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_CredentialsWithOtherOrigin_AreNotGiven()
        {
            // Arrange
            var server     = TestServer.GetInstance();
            var imageRoute = GetAuthRoute() + NETWORKFOLDER + "/" + IMAGEFILE + "?other-origin-" + Guid.NewGuid().ToString("N");
            var path       = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".html");
            var requests   = new RequestOptions { UserName = USERNAME, Password = PASSWORD };
            var warnings   = new ConcurrentQueue<string>();

            try
            {
                File.WriteAllText(path, "<!DOCTYPE html><img id='image' src='" + server.GetUrl(imageRoute) + "'>");

                // Act
                var results = await LoadAndEvaluateAsync(HtmlSource.FromFile(path), requests, warnings,
                    "String(document.getElementById('image').naturalWidth > 0)");

                // Assert: the cause of the warning is the blocking of the error page of another origin (ORB) or the status 401
                Assert.AreEqual("false", results[0]);
                Assert.IsNotEmpty(server.GetRequests(imageRoute));
                Assert.IsTrue(server.GetRequests(imageRoute).All(request => request.GetHeader(AUTHORIZATIONHEADER) == null));
                Assert.HasCount(1, warnings, string.Join(Environment.NewLine, warnings));
                Assert.Contains(server.GetUrl(imageRoute), warnings.Single());
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// The text fields are sent with the POST method, URL encoded in UTF-8, on the main request only; the page loads its
        /// relative resources with the GET method
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_PostTextFields_SendsUrlEncodedBody()
        {
            // Arrange
            var server      = TestServer.GetInstance();
            var relativeUrl = LOADINGFOLDER + "/" + REMOTEPAGEFILE + "?post-text-" + Guid.NewGuid().ToString("N");
            var pageUrl     = server.GetUrl(relativeUrl);
            var requests    = new RequestOptions();
            requests.PostFields.Add(PostField.Text("city", "Città di prova"));
            requests.PostFields.Add(PostField.Text("a&b", "1=2"));

            // Act
            var results = await LoadAndEvaluateAsync(HtmlSource.FromUrl(pageUrl), requests, new ConcurrentQueue<string>(),
                RESOURCESEXPRESSION);

            // Assert
            var main = server.GetRequests(relativeUrl);
            Assert.AreEqual("yes,true,true", results[0]);
            Assert.HasCount(1, main);
            Assert.AreEqual(POSTMETHOD, main[0].Method);
            Assert.AreEqual(PostRequest.URLENCODEDCONTENTTYPE, main[0].GetHeader(CONTENTTYPEHEADER));
            Assert.AreEqual("city=Citt%C3%A0+di+prova&a%26b=1%3D2", Encoding.UTF8.GetString(main[0].Body));
            Assert.HasCount(3, server.GetRequestsFrom(pageUrl));
            Assert.IsTrue(server.GetRequestsFrom(pageUrl).All(request => request.Method == GETMETHOD));
        }

        /// <summary>
        /// With a file the fields are sent as multipart, with every byte of the file unchanged, also those not valid in UTF-8
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_PostWithFile_SendsBinaryContentUnchanged()
        {
            // Arrange
            var server      = TestServer.GetInstance();
            var relativeUrl = LOADINGFOLDER + "/" + REMOTEPAGEFILE + "?post-file-" + Guid.NewGuid().ToString("N");
            var path        = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".bin");
            var content     = Enumerable.Range(0, 256).Select(value => (byte)(255 - value)).ToArray();
            var requests    = new RequestOptions();
            requests.PostFields.Add(PostField.Text("title", "Città"));
            requests.PostFields.Add(PostField.File("upload", path));

            try
            {
                File.WriteAllBytes(path, content);

                // Act
                await LoadAndEvaluateAsync(HtmlSource.FromUrl(server.GetUrl(relativeUrl)), requests, new ConcurrentQueue<string>());

                // Assert
                var main = server.GetRequests(relativeUrl).Single();
                Assert.AreEqual(POSTMETHOD, main.Method);
                Assert.StartsWith("multipart/form-data; boundary=", main.GetHeader(CONTENTTYPEHEADER)!);
                Assert.IsGreaterThanOrEqualTo(0, TestBytes.IndexOf(main.Body, content), "The bytes of the file are altered");
                Assert.IsGreaterThanOrEqualTo(0, TestBytes.IndexOf(main.Body, Encoding.UTF8.GetBytes("\r\n\r\nCittà\r\n")));
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// The redirection 303 after the POST is followed by the browser with the GET method: the relative resources are
        /// resolved against the final page
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_PostWithSeeOther_FollowsRedirectionWithGet()
        {
            // Arrange
            var server      = TestServer.GetInstance();
            var target      = LOADINGFOLDER + "/" + REMOTEPAGEFILE;
            var relativeUrl = TestServer.SEEOTHERROUTE + target + "?post-see-other-" + Guid.NewGuid().ToString("N");
            var requests    = new RequestOptions();
            requests.PostFields.Add(PostField.Text("name", "value"));

            // Act
            var results = await LoadAndEvaluateAsync(HtmlSource.FromUrl(server.GetUrl(relativeUrl)), requests,
                new ConcurrentQueue<string>(), RESOURCESEXPRESSION, "location.href");

            // Assert
            Assert.AreEqual(POSTMETHOD, server.GetRequests(relativeUrl).Single().Method);
            Assert.AreEqual("yes,true,true", results[0]);
            Assert.AreEqual(server.GetUrl(target), results[1]);
        }

        /// <summary>
        /// The POST to a protected page carries the credentials and the headers of the object, also when they are propagated
        /// </summary>
        [TestMethod]
        [TestCategory(TestCategories.INTEGRATION)]
        public async Task LoadAsync_PostWithCredentialsAndHeaders_SendsAll()
        {
            // Arrange
            var server      = TestServer.GetInstance();
            var relativeUrl = GetAuthRoute() + LOADINGFOLDER + "/" + REMOTEPAGEFILE + "?post-auth-" + Guid.NewGuid().ToString("N");
            var requests    = new RequestOptions { UserName = USERNAME, Password = PASSWORD, PropagateHeaders = true };
            requests.Headers[HEADERNAME] = HEADERVALUE;
            requests.PostFields.Add(PostField.Text("name", "value"));

            // Act
            var results = await LoadAndEvaluateAsync(HtmlSource.FromUrl(server.GetUrl(relativeUrl)), requests,
                new ConcurrentQueue<string>(), RESOURCESEXPRESSION);

            // Assert: after the challenge the browser sends the request again, with the credentials
            var main = server.GetRequests(relativeUrl);
            Assert.AreEqual("yes,true,true", results[0]);
            Assert.IsNotEmpty(main);
            Assert.IsTrue(main.All(request => request.Method == POSTMETHOD && Encoding.UTF8.GetString(request.Body) == "name=value"
                && request.GetHeader(HEADERNAME) == HEADERVALUE));
            Assert.IsNotNull(main.Last().GetHeader(AUTHORIZATIONHEADER));
        }

        #endregion

        #region Helper methods

        /// <summary>
        /// Receiver of the messages that ignores them
        /// </summary>
        /// <param name="level">Level of the message</param>
        /// <param name="message">Text of the message</param>
        private static void IgnoreMessage(MessageLevel level, string message)
        {
        }

        /// <summary>
        /// Returns the authentication route of the test server for <see cref="USERNAME"/> and <see cref="PASSWORD"/>, as the
        /// browser requests it
        /// </summary>
        /// <returns>Route relative to the server, with the final slash</returns>
        private static string GetAuthRoute()
            => TestServer.AUTHROUTE + USERNAME + "/" + Uri.EscapeDataString(PASSWORD) + "/";

        /// <summary>
        /// Creates a URL encoded POST body
        /// </summary>
        /// <returns>Body with one field</returns>
        private static PostBody CreateUrlEncodedBody()
            => new PostBody(PostRequest.URLENCODEDCONTENTTYPE, Encoding.UTF8.GetBytes("name=value"));

        /// <summary>
        /// Returns the full path of a file of the test pages
        /// </summary>
        /// <param name="folder">Folder of the pages</param>
        /// <param name="fileName">Name of the file; empty for the folder</param>
        /// <returns>Full path</returns>
        private static string GetPagePath(string folder, string fileName)
            => Path.GetFullPath(Path.Combine(TestServer.GetInstance().PagesDirectory, folder, fileName));

        /// <summary>
        /// Returns the origin of the local test page of the network options
        /// </summary>
        /// <returns>Origin of the local file</returns>
        private static HtmlSource GetLocalPageSource()
            => HtmlSource.FromFile(GetPagePath(NETWORKFOLDER, LOCALPAGEFILE));

        /// <summary>
        /// Returns the file URL of a path, as the browser requests it
        /// </summary>
        /// <param name="path">Full path</param>
        /// <returns>Absolute URL</returns>
        private static string ToUrl(string path)
            => new Uri(path).AbsoluteUri;

        /// <summary>
        /// Returns the warning of a local file blocked
        /// </summary>
        /// <param name="source">Origin of the document</param>
        /// <param name="path">Full path of the file</param>
        /// <returns>Text of the warning</returns>
        private static string GetBlockedWarning(HtmlSource source, string path)
            => string.Format(CultureInfo.CurrentCulture, Messages.FileAccessBlocked, source, path);

        /// <summary>
        /// Loads a document in a new context of the shared browser and evaluates expressions in it; the last result is the text
        /// of its frames
        /// </summary>
        /// <param name="source">Origin of the document</param>
        /// <param name="requests">Request options of the document</param>
        /// <param name="warnings">Receives the warnings</param>
        /// <param name="expressions">JavaScript expressions that return a string, or a promise of a string</param>
        /// <returns>Values of the expressions, followed by the text of the frames</returns>
        private static Task<List<string>> LoadAndEvaluateAsync(HtmlSource source, RequestOptions requests,
            ConcurrentQueue<string> warnings, params string[] expressions)
        {
            var pageObject = PdfObjectOptions.Page(source);
            pageObject.Requests.PropagateHeaders = requests.PropagateHeaders;
            pageObject.Requests.UserName         = requests.UserName;
            pageObject.Requests.Password         = requests.Password;
            pageObject.Requests.LocalFileAccess  = requests.LocalFileAccess;
            pageObject.Requests.LoadImages       = requests.LoadImages;

            foreach (var header in requests.Headers)
            {
                pageObject.Requests.Headers[header.Key] = header.Value;
            }

            foreach (var field in requests.PostFields)
            {
                pageObject.Requests.PostFields.Add(field);
            }

            foreach (var path in requests.AllowedPaths)
            {
                pageObject.Requests.AllowedPaths.Add(path);
            }

            return LoadAndEvaluateAsync(pageObject, warnings, expressions);
        }

        /// <summary>
        /// Loads an object in a new context of the shared browser, with its POST body prepared as in the conversion, and
        /// evaluates expressions in it; the last result is the text of its frames
        /// </summary>
        /// <param name="pageObject">Object to load</param>
        /// <param name="warnings">Receives the warnings</param>
        /// <param name="expressions">JavaScript expressions that return a string, or a promise of a string</param>
        /// <returns>Values of the expressions, followed by the text of the frames</returns>
        /// <exception cref="ConversionException">The object could not be loaded</exception>
        private static async Task<List<string>> LoadAndEvaluateAsync(PdfObjectOptions pageObject, ConcurrentQueue<string> warnings,
            params string[] expressions)
        {
            var result   = new List<string>();
            var document = new PdfDocumentOptions();
            var context  = await TestBrowser.GetHost().CreateContextAsync();
            document.Objects.Add(pageObject);

            try
            {
                var postBodies = await PostRequest.CreateBodiesAsync(document);
                postBodies.TryGetValue(pageObject, out var postBody);

                var page = await PageLoader.LoadAsync(context, document, pageObject, postBody, (level, message) =>
                {
                    if (level == MessageLevel.Warning)
                    {
                        warnings.Enqueue(message);
                    }
                }, CancellationToken.None);

                Assert.IsNotNull(page);

                foreach (var expression in expressions)
                {
                    result.Add(await page.EvaluateExpressionAsync<string>(expression));
                }

                result.Add(await GetFramesTextAsync(page));
            }
            finally
            {
                await context.CloseAsync();
            }

            return result;
        }

        /// <summary>
        /// Reads the text of the frames of a page; a frame that cannot be read, such as the error page of a blocked frame, has
        /// no text
        /// </summary>
        /// <param name="page">Page</param>
        /// <returns>Text of the frames, joined</returns>
        private static async Task<string> GetFramesTextAsync(IPage page)
        {
            var result = new StringBuilder();

            foreach (var frame in page.Frames.Where(frame => frame != page.MainFrame))
            {
                try
                {
                    result.Append(await frame.EvaluateExpressionAsync<string>("document.body ? document.body.innerText : ''"));
                }
                catch (Exception)
                {
                    // Frame not readable: no text
                }
            }

            return result.ToString();
        }

        #endregion

        #endregion
    }
}
