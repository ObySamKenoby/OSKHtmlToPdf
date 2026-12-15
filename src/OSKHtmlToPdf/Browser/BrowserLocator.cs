using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using OSKHtmlToPdf.Resources;
using PuppeteerSharp;

namespace OSKHtmlToPdf.Browser
{
    /// <summary>
    /// Finds the browser executable in a fixed order: explicit path, environment variable, cache of
    /// <see cref="BrowserInstaller"/>, Chrome, Edge and Chromium installed in the standard locations
    /// </summary>
    /// <remarks>
    /// The list of the candidates depends only on the operating system and on the environment variables, so it is tested without
    /// the file system; the check of the files is a separate step.
    /// </remarks>
    internal static class BrowserLocator
    {
        #region Constants

        /// <summary>
        /// File name, without extension, of the chrome-headless-shell executable, which needs its own headless mode
        /// </summary>
        private const string HEADLESSSHELLNAME = "chrome-headless-shell";

        /// <summary>
        /// File name, without extension, of the Edge executable on Windows
        /// </summary>
        private const string EDGENAME = "msedge";

        private const char   WINDOWSSEPARATOR     = '\\';
        private const char   UNIXSEPARATOR        = '/';
        private const char   UNIXPATHSEPARATOR    = ':';
        private const string PATHVARIABLE         = "PATH";

        #endregion

        #region Fields

        /// <summary>
        /// Windows: variables with the folders of the installed programs, in order (64-bit and 32-bit programs, installations of
        /// the user)
        /// </summary>
        private static readonly string[] _windowsRootVariables;
        /// <summary>
        /// Windows: executables of Chrome, Edge and Chromium relative to the folders of the installed programs
        /// </summary>
        private static readonly string[] _windowsBrowsers;
        /// <summary>
        /// Linux: names of the executables of Chrome, Edge and Chromium, searched in the folders of the PATH
        /// </summary>
        private static readonly string[] _linuxBrowsers;
        /// <summary>
        /// macOS: executables of Chrome, Edge and Chromium in the application bundles
        /// </summary>
        private static readonly string[] _macOSBrowsers;

        #endregion

        #region Constructors

        /// <summary>
        /// Initializes the standard locations of the installed browsers
        /// </summary>
        static BrowserLocator()
        {
            _windowsRootVariables = new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA" };
            _windowsBrowsers      = new[]
            {
                @"Google\Chrome\Application\chrome.exe",
                @"Microsoft\Edge\Application\msedge.exe",
                @"Chromium\Application\chrome.exe",
            };
            _linuxBrowsers        = new[] { "google-chrome", "google-chrome-stable", "microsoft-edge", "chromium", "chromium-browser" };
            _macOSBrowsers        = new[]
            {
                "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
                "/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
                "/Applications/Chromium.app/Contents/MacOS/Chromium",
            };
        }

        #endregion

        #region Methods

        /// <summary>
        /// Finds the browser to start with the given options on the current system
        /// </summary>
        /// <param name="options">Browser options</param>
        /// <returns>Executable to start and where it was found</returns>
        /// <exception cref="ConversionException">No browser found (<see cref="ConversionError.BrowserNotFound"/>)</exception>
        public static BrowserCandidate Locate(BrowserOptions options)
        {
            var cachePath  = BrowserInstaller.GetExecutablePath(BrowserInstaller.DefaultCacheDirectory);
            var candidates = GetCandidates(options.ExecutablePath, GetCurrentPlatform(), Environment.GetEnvironmentVariable, cachePath);

            return Select(candidates, File.Exists);
        }

        /// <summary>
        /// Returns the ordered list of the possible locations of the browser
        /// </summary>
        /// <param name="explicitPath">Path given in the options; when set it is the only candidate</param>
        /// <param name="platform">Operating system</param>
        /// <param name="getEnvironmentVariable">Reads an environment variable; null if not set</param>
        /// <param name="cacheExecutablePath">Path of the pinned build of chrome-headless-shell in the cache</param>
        /// <returns>Candidates in order of preference</returns>
        public static IReadOnlyList<BrowserCandidate> GetCandidates(string? explicitPath, OSPlatform platform,
            Func<string, string?> getEnvironmentVariable, string cacheExecutablePath)
        {
            var result       = new List<BrowserCandidate>();
            var variablePath = getEnvironmentVariable(BrowserOptions.EXECUTABLEPATHVARIABLE);

            // A path given by the user is the only candidate: when it does not exist the search fails, without a silent fallback
            if (!string.IsNullOrWhiteSpace(explicitPath))
            {
                result.Add(new BrowserCandidate(explicitPath!, BrowserSource.ExplicitPath));
            }
            else if (!string.IsNullOrWhiteSpace(variablePath))
            {
                result.Add(new BrowserCandidate(variablePath!, BrowserSource.EnvironmentVariable));
            }
            else
            {
                result.Add(new BrowserCandidate(cacheExecutablePath, BrowserSource.Cache));

                foreach (var path in GetInstalledPaths(platform, getEnvironmentVariable))
                {
                    result.Add(new BrowserCandidate(path, BrowserSource.Installed));
                }
            }

            return result;
        }

        /// <summary>
        /// Returns the first candidate whose file exists
        /// </summary>
        /// <param name="candidates">Candidates in order of preference</param>
        /// <param name="fileExists">Tells whether a file exists</param>
        /// <returns>First existing candidate</returns>
        /// <exception cref="ConversionException">
        /// A path given by the user does not exist, or no candidate exists (<see cref="ConversionError.BrowserNotFound"/>)
        /// </exception>
        public static BrowserCandidate Select(IReadOnlyList<BrowserCandidate> candidates, Func<string, bool> fileExists)
        {
            BrowserCandidate? result = null;
            var               index  = 0;

            while (result == null && index < candidates.Count)
            {
                var candidate = candidates[index];

                if (fileExists(candidate.Path))
                {
                    result = candidate;
                }
                else if (candidate.Source == BrowserSource.ExplicitPath)
                {
                    throw new ConversionException(ConversionError.BrowserNotFound,
                        string.Format(CultureInfo.CurrentCulture, Messages.BrowserExplicitPathNotFound, candidate.Path));
                }
                else if (candidate.Source == BrowserSource.EnvironmentVariable)
                {
                    throw new ConversionException(ConversionError.BrowserNotFound,
                        string.Format(CultureInfo.CurrentCulture, Messages.BrowserVariablePathNotFound, candidate.Path,
                            BrowserOptions.EXECUTABLEPATHVARIABLE));
                }

                index++;
            }

            if (result == null)
            {
                throw new ConversionException(ConversionError.BrowserNotFound,
                    string.Format(CultureInfo.CurrentCulture, Messages.BrowserNotFound, BrowserInstaller.BUILDID,
                        BrowserOptions.EXECUTABLEPATHVARIABLE));
            }

            return result;
        }

        /// <summary>
        /// Returns the headless mode suited to the executable: chrome-headless-shell has its own mode, Chrome, Edge and Chromium
        /// use the headless mode of the full browser
        /// </summary>
        /// <param name="executablePath">Path of the browser executable</param>
        /// <returns>Headless mode to launch the browser with</returns>
        public static HeadlessMode GetHeadlessMode(string executablePath)
        {
            HeadlessMode result;
            var          name = GetFileNameWithoutExtension(executablePath);

            if (string.Equals(name, HEADLESSSHELLNAME, StringComparison.OrdinalIgnoreCase))
            {
                result = HeadlessMode.Shell;
            }
            else
            {
                result = HeadlessMode.True;
            }

            return result;
        }

        /// <summary>
        /// Tells whether the executable is Edge for Windows, which needs its own argument to stay in the started process
        /// </summary>
        /// <param name="executablePath">Path of the browser executable</param>
        /// <returns>True if the executable is Edge for Windows</returns>
        public static bool IsEdge(string executablePath)
            => string.Equals(GetFileNameWithoutExtension(executablePath), EDGENAME, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Returns the current operating system among those with a known list of installed browsers
        /// </summary>
        /// <returns>Current operating system</returns>
        public static OSPlatform GetCurrentPlatform()
        {
            OSPlatform result;

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                result = OSPlatform.Windows;
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                result = OSPlatform.OSX;
            }
            else
            {
                result = OSPlatform.Linux;
            }

            return result;
        }

        /// <summary>
        /// Returns the standard locations of Chrome, Edge and Chromium on the operating system
        /// </summary>
        /// <param name="platform">Operating system</param>
        /// <param name="getEnvironmentVariable">Reads an environment variable; null if not set</param>
        /// <returns>Paths in order of preference</returns>
        private static List<string> GetInstalledPaths(OSPlatform platform, Func<string, string?> getEnvironmentVariable)
        {
            var result = new List<string>();

            if (platform == OSPlatform.Windows)
            {
                var roots = GetWindowsRoots(getEnvironmentVariable);

                foreach (var browser in _windowsBrowsers)
                {
                    foreach (var root in roots)
                    {
                        result.Add(root + WINDOWSSEPARATOR + browser);
                    }
                }
            }
            else if (platform == OSPlatform.OSX)
            {
                result.AddRange(_macOSBrowsers);
            }
            else
            {
                var folders = (getEnvironmentVariable(PATHVARIABLE) ?? string.Empty)
                    .Split(new[] { UNIXPATHSEPARATOR }, StringSplitOptions.RemoveEmptyEntries);

                foreach (var browser in _linuxBrowsers)
                {
                    foreach (var folder in folders)
                    {
                        result.Add(folder.TrimEnd(UNIXSEPARATOR) + UNIXSEPARATOR + browser);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Returns the folders of the installed programs set in the environment variables, without the final separator and
        /// without duplicates (on a 64-bit system ProgramFiles and ProgramW6432 are the same folder)
        /// </summary>
        /// <param name="getEnvironmentVariable">Reads an environment variable; null if not set</param>
        /// <returns>Distinct folders in the order of the variables</returns>
        private static List<string> GetWindowsRoots(Func<string, string?> getEnvironmentVariable)
        {
            var result = new List<string>();

            foreach (var name in _windowsRootVariables)
            {
                var root = (getEnvironmentVariable(name) ?? string.Empty).Trim().TrimEnd(WINDOWSSEPARATOR);

                if (root.Length > 0 && !result.Exists(item => string.Equals(item, root, StringComparison.OrdinalIgnoreCase)))
                {
                    result.Add(root);
                }
            }

            return result;
        }

        /// <summary>
        /// Returns the file name without extension, with both the Windows and the Unix separators, regardless of the current system
        /// </summary>
        /// <param name="path">Path of the file</param>
        /// <returns>File name without extension</returns>
        private static string GetFileNameWithoutExtension(string path)
        {
            var name      = path.Substring(path.LastIndexOfAny(new[] { WINDOWSSEPARATOR, UNIXSEPARATOR }) + 1);
            var extension = name.LastIndexOf('.');

            return extension > 0 ? name.Substring(0, extension) : name;
        }

        #endregion
    }
}
