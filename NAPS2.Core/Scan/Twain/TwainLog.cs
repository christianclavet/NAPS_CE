using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NTwain;
using NTwain.Data;

namespace NAPS2.Scan.Twain
{
    /// <summary>
    /// Optional log of every TWAIN call (triplet) exchanged with the driver, enabled from the About window.
    ///
    /// TWAIN runs in NAPS2.Worker.exe, a separate process that may already be started when the option changes. The option is
    /// therefore an empty marker file next to the log, read again at the start of each operation, rather than a value of the
    /// user config (which must not be shared between processes).
    ///
    /// Writing the log never makes a scan fail: any error here is ignored.
    /// </summary>
    public static class TwainLog
    {
        private const string LOG_FILE_NAME = "twainlog.txt";
        private const string MARKER_FILE_NAME = "twainlog.enabled";
        private const long MAX_FILE_SIZE = 10 * 1024 * 1024;

        private static readonly object Sync = new object();
        private static ILog _defaultNTwainLog;

        public static string LogPath => Path.Combine(Paths.AppData, LOG_FILE_NAME);

        private static string MarkerPath => Path.Combine(Paths.AppData, MARKER_FILE_NAME);

        /// <summary>
        /// The user's choice. It stays on until the user turns it off.
        /// </summary>
        public static bool Enabled
        {
            get
            {
                try
                {
                    return File.Exists(MarkerPath);
                }
                catch (Exception)
                {
                    return false;
                }
            }
            set
            {
                if (value)
                {
                    File.WriteAllText(MarkerPath, "");
                }
                else
                {
                    File.Delete(MarkerPath);
                }
            }
        }

        /// <summary>
        /// Whether the current operation is logged.
        /// </summary>
        public static bool IsActive { get; private set; }

        /// <summary>
        /// Starts an operation (device list, scan...): reads the user's choice again, and writes a header if the log is on.
        /// </summary>
        public static void Begin(string operation)
        {
            IsActive = Enabled;
            SetUpNTwain();
            if (!IsActive)
            {
                return;
            }
            Write("");
            Write("======== " + operation);
            try
            {
                Write($"NAPS2 {Assembly.GetExecutingAssembly().GetName().Version}, {Process.GetCurrentProcess().ProcessName}, " +
                      $"{(Environment.Is64BitProcess ? 64 : 32)}-bit, {Environment.OSVersion}");
            }
            catch (Exception)
            {
                // Only informative
            }
        }

        public static void Write(string line)
        {
            if (!IsActive)
            {
                return;
            }
            try
            {
                lock (Sync)
                {
                    var file = new FileInfo(LogPath);
                    if (file.Exists && file.Length > MAX_FILE_SIZE)
                    {
                        File.Copy(LogPath, LogPath + ".old", true);
                        File.Delete(LogPath);
                    }
                    // Opened and closed for each line, so that the last call is in the file even if the driver crashes the process
                    using (var stream = new FileStream(LogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    {
                        writer.WriteLine(line.Length == 0 ? "" : $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Process.GetCurrentProcess().Id}] {line}");
                    }
                }
            }
            catch (Exception)
            {
                // Logging is best effort
            }
        }

        /// <summary>
        /// Writes the path and version of the TWAIN libraries loaded in this process: the source manager and the driver.
        /// </summary>
        public static void WriteLoadedTwainModules()
        {
            if (!IsActive)
            {
                return;
            }
            try
            {
                using (var process = Process.GetCurrentProcess())
                {
                    foreach (ProcessModule module in process.Modules)
                    {
                        string path = module.FileName ?? "";
                        if (path.IndexOf("twain", StringComparison.OrdinalIgnoreCase) >= 0 || path.EndsWith(".ds", StringComparison.OrdinalIgnoreCase))
                        {
                            Write($"    module {path}, version {module.FileVersionInfo.FileVersion}");
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Write("    modules not readable: " + e.Message);
            }
        }

        /// <summary>
        /// All the modes but Legacy use the NTwain library, which has its own log of the calls (without their return code).
        /// </summary>
        private static void SetUpNTwain()
        {
            try
            {
                if (_defaultNTwainLog == null)
                {
                    _defaultNTwainLog = PlatformInfo.Current.Log;
                }
                PlatformInfo.Current.Log = IsActive ? new NTwainLog() : _defaultNTwainLog;
            }
            catch (Exception)
            {
                // Logging is best effort
            }
        }

        private class NTwainLog : ILog
        {
            public bool IsInfoEnabled { get; set; } = true;

            public bool IsDebugEnabled { get; set; } = true;

            public bool IsErrorEnabled { get; set; } = true;

            public void Info(string message) => Write("NTwain " + message);

            public void Info(string messageFormat, params object[] args) => Debug(messageFormat, args);

            public void Debug(string message) => Write("NTwain " + message);

            public void Debug(string messageFormat, params object[] args)
            {
                // Called for each Windows message: too many lines, and nothing about TWAIN
                if (messageFormat.StartsWith("Got msg", StringComparison.Ordinal))
                {
                    return;
                }
                try
                {
                    if (messageFormat.StartsWith("DSM entry", StringComparison.Ordinal) && args.Length == 6)
                    {
                        // Arguments: origin, destination, DG, DAT, MSG, data. NTwain doesn't always give the DG and DAT.
                        if (args[4] is Message msg && msg == Message.ProcessEvent)
                        {
                            return;
                        }
                        Write($"NTwain call {args[2] ?? "-"} / {args[3] ?? args[5]?.GetType().Name ?? "-"} / {args[4]}  {Describe(args[5])}");
                        return;
                    }
                    Write("NTwain " + string.Format(messageFormat, args));
                }
                catch (Exception)
                {
                    Write("NTwain " + messageFormat);
                }
            }

            public void Error(string message) => Write("NTwain ERROR " + message);

            public void Error(string message, Exception exception) => Write($"NTwain ERROR {message} {exception}");

            public void Error(string messageFormat, Exception exception, params object[] args) =>
                Write($"NTwain ERROR {messageFormat} {string.Join(", ", args ?? new object[0])} {exception}");

            private static string Describe(object data)
            {
                switch (data)
                {
                    case null:
                        return "";
                    case TWCapability cap:
                        return $"{cap.Capability} ({cap.ContainerType})";
                    case TWIdentity id:
                        return $"\"{id.ProductName}\" ({id.Manufacturer}, {id.ProductFamily}, TWAIN {id.ProtocolMajor}.{id.ProtocolMinor})";
                    default:
                        return "";
                }
            }
        }
    }
}
