using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace OSKHtmlToPdf.Tests.TestSupport
{
    /// <summary>
    /// Processes started by a process and by its descendants: the browser runs as a tree of processes, which must all end when
    /// the browser is closed
    /// </summary>
    internal static class ProcessTree
    {
        #region Constants

        /// <summary>
        /// Flag of CreateToolhelp32Snapshot that includes all the processes of the system
        /// </summary>
        private const uint SNAPSHOTPROCESSES = 0x00000002;

        /// <summary>
        /// Maximum length of the file name in <see cref="ProcessEntry"/>
        /// </summary>
        private const int MAXIMUMPATH = 260;

        /// <summary>
        /// Folder of the processes on Linux
        /// </summary>
        private const string PROCFOLDER = "/proc";

        #endregion

        #region Native methods

        /// <summary>
        /// Entry of the snapshot of the processes of Windows (PROCESSENTRY32W)
        /// </summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry
        {
            public uint   Size;
            public uint   Usage;
            public uint   ProcessId;
            public IntPtr DefaultHeapId;
            public uint   ModuleId;
            public uint   Threads;
            public uint   ParentProcessId;
            public int    PriorityClassBase;
            public uint   Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = MAXIMUMPATH)]
            public string ExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        #endregion

        #region Types

        /// <summary>
        /// Identity of a process: identifier and start time, which together tell the process from a later one with the same
        /// identifier
        /// </summary>
        public sealed class ProcessIdentity
        {
            /// <summary>
            /// Identifier of the process
            /// </summary>
            public int ProcessId { get; }

            /// <summary>
            /// Start time of the process
            /// </summary>
            public DateTime StartTime { get; }

            /// <summary>
            /// Creates the identity of a process
            /// </summary>
            /// <param name="processId">Identifier of the process</param>
            /// <param name="startTime">Start time of the process</param>
            public ProcessIdentity(int processId, DateTime startTime)
            {
                ProcessId = processId;
                StartTime = startTime;
            }

            /// <summary>
            /// Identifier and start time, for the messages of the tests
            /// </summary>
            /// <returns>Text of the identity</returns>
            public override string ToString()
                => string.Format(CultureInfo.InvariantCulture, "{0} (started {1:HH:mm:ss.fff})", ProcessId, StartTime);
        }

        #endregion

        #region Methods

        /// <summary>
        /// Returns the identifiers of a process and of all its running descendants
        /// </summary>
        /// <param name="rootProcessId">Identifier of the root process</param>
        /// <returns>Identifiers, starting with the root</returns>
        public static List<int> GetProcessIds(int rootProcessId)
        {
            var parents = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? GetWindowsParents() : GetLinuxParents();
            var result  = new List<int> { rootProcessId };
            var index   = 0;

            while (index < result.Count)
            {
                foreach (var pair in parents)
                {
                    if (pair.Value == result[index] && !result.Contains(pair.Key))
                    {
                        result.Add(pair.Key);
                    }
                }

                index++;
            }

            return result;
        }

        /// <summary>
        /// Reads the identity of running processes: identifier and start time
        /// </summary>
        /// <param name="processIds">Identifiers of the processes</param>
        /// <returns>Identity of each process still running; the processes already ended are left out</returns>
        public static List<ProcessIdentity> GetIdentities(IEnumerable<int> processIds)
        {
            var result = new List<ProcessIdentity>();

            foreach (var processId in processIds)
            {
                var startTime = GetStartTime(processId);

                if (startTime.HasValue)
                {
                    result.Add(new ProcessIdentity(processId, startTime.Value));
                }
            }

            return result;
        }

        /// <summary>
        /// Tells whether a process is still running
        /// </summary>
        /// <param name="identity">Identity of the process, read while it was running</param>
        /// <returns>True if a process with the same identifier and the same start time is running</returns>
        /// <remarks>
        /// The identifier alone is not enough: the system gives the identifier of an ended process to a new one, also of the
        /// same user, such as a browser started by a test running in parallel (intervention 018, seen again with the whole
        /// suite run by build/Publish.ps1)
        /// </remarks>
        public static bool IsRunning(ProcessIdentity identity)
            => GetStartTime(identity.ProcessId) == identity.StartTime;

        /// <summary>
        /// Returns the start time of a running process
        /// </summary>
        /// <param name="processId">Identifier of the process</param>
        /// <returns>Start time; null if no process with this identifier is running</returns>
        private static DateTime? GetStartTime(int processId)
        {
            DateTime? result;

            try
            {
                using (var process = Process.GetProcessById(processId))
                {
                    result = process.HasExited ? null : process.StartTime;
                }
            }
            catch (ArgumentException)
            {
                // No process with this identifier
                result = null;
            }
            catch (InvalidOperationException)
            {
                // The process ended in the meantime
                result = null;
            }
            catch (Win32Exception)
            {
                // Access denied: the identifier now belongs to a process of another user or a protected one. The processes of
                // the browser run as the current user and can always be opened, so the original process ended and Windows
                // reused its identifier (intervention 018)
                result = null;
            }

            return result;
        }

        /// <summary>
        /// Tells whether a process runs an executable
        /// </summary>
        /// <param name="processId">Identifier of the process</param>
        /// <param name="executable">Path of the executable</param>
        /// <returns>True if the process runs the executable; false if it runs another one or if it ended</returns>
        /// <remarks>
        /// On Windows the name of the process is compared with the name of the executable. On Linux the name is not reliable:
        /// the kernel truncates it to 15 characters and .NET rebuilds it from /proc/[pid]/cmdline, which Chrome rewrites as a
        /// single string with all the arguments, so the browser processes are named "chrome-headless" or
        /// "chrome-headless-shell --type=..." (seen on a Raspberry Pi, intervention 002). The path of the executable, from the
        /// link /proc/[pid]/exe, is compared instead
        /// </remarks>
        public static bool RunsExecutable(int processId, string executable)
        {
            bool result;

            try
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    using (var process = Process.GetProcessById(processId))
                    {
                        result = string.Equals(process.ProcessName, Path.GetFileNameWithoutExtension(executable),
                            StringComparison.OrdinalIgnoreCase);
                    }
                }
                else
                {
                    result = string.Equals(GetLinuxExecutable(processId), Path.GetFullPath(executable), StringComparison.Ordinal);
                }
            }
            catch (ArgumentException)
            {
                // The process ended in the meantime
                result = false;
            }
            catch (InvalidOperationException)
            {
                // The process ended in the meantime
                result = false;
            }

            return result;
        }

        /// <summary>
        /// Linux: path of the executable of a process, from the link /proc/[pid]/exe
        /// </summary>
        /// <param name="processId">Identifier of the process</param>
        /// <returns>Path of the executable; null if the process ended or on .NET Framework, which runs only on Windows</returns>
        private static string? GetLinuxExecutable(int processId)
        {
            string? result = null;

#if NET
            try
            {
                var link = new FileInfo(Path.Combine(PROCFOLDER, processId.ToString(CultureInfo.InvariantCulture), "exe"));

                result = link.LinkTarget;
            }
            catch (IOException)
            {
                // The process ended in the meantime
            }
            catch (UnauthorizedAccessException)
            {
                // Process of another user: not a process of the browser started by the tests
            }
#endif

            return result;
        }

        /// <summary>
        /// Windows: parent of each process, from a snapshot of the system
        /// </summary>
        /// <returns>Parent identifier for each process identifier</returns>
        private static Dictionary<int, int> GetWindowsParents()
        {
            var result   = new Dictionary<int, int>();
            var snapshot = CreateToolhelp32Snapshot(SNAPSHOTPROCESSES, 0);

            try
            {
                var entry = new ProcessEntry();
                entry.Size = (uint)Marshal.SizeOf(typeof(ProcessEntry));

                var found = Process32FirstW(snapshot, ref entry);

                while (found)
                {
                    result[(int)entry.ProcessId] = (int)entry.ParentProcessId;
                    found                        = Process32NextW(snapshot, ref entry);
                }
            }
            finally
            {
                CloseHandle(snapshot);
            }

            return result;
        }

        /// <summary>
        /// Linux: parent of each process, from /proc/[pid]/stat
        /// </summary>
        /// <returns>Parent identifier for each process identifier</returns>
        private static Dictionary<int, int> GetLinuxParents()
        {
            var result = new Dictionary<int, int>();

            foreach (var directory in Directory.GetDirectories(PROCFOLDER))
            {
                if (int.TryParse(Path.GetFileName(directory), out var processId))
                {
                    try
                    {
                        // Format: pid (name) state ppid ...; the name can contain spaces and parentheses, so the fields are read
                        // after the last closing parenthesis
                        var stat   = File.ReadAllText(Path.Combine(directory, "stat"));
                        var fields = stat.Substring(stat.LastIndexOf(')') + 2).Split(' ');

                        result[processId] = int.Parse(fields[1]);
                    }
                    catch (IOException)
                    {
                        // The process ended in the meantime
                    }
                }
            }

            return result;
        }

        #endregion
    }
}
