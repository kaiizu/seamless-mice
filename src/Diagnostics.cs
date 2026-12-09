using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SeamlessMice
{
    // Minimal offline diagnostics for supportability: one rotating text log beside the
    // calibration file (installed: %APPDATA%\SeamlessMice, portable: next to the exe).
    // No network, no telemetry. Logging must never crash the caller, throw, or run on the
    // mouse-hook hot path; callers log lifecycle events and failures only.
    public static class Diagnostics
    {
        private const long DefaultMaxBytes = 512 * 1024;
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly object Gate = new object();
        private static string configuredPath;
        private static long configuredMaxBytes = DefaultMaxBytes;

        public static string LogPath
        {
            get
            {
                lock (Gate)
                {
                    if (!String.IsNullOrEmpty(configuredPath)) return configuredPath;
                }
                string folder = Path.GetDirectoryName(Configuration.DefaultPath);
                return Path.Combine(String.IsNullOrEmpty(folder) ? "." : folder, "seamless-mice.log");
            }
        }

        // Overrides the log location/size. Pass null/empty to restore the default path.
        // Intended for the app entry points and for tests pointing at a scratch folder.
        public static void Configure(string path, long maxBytes = DefaultMaxBytes)
        {
            lock (Gate)
            {
                configuredPath = path;
                configuredMaxBytes = maxBytes > 0 ? maxBytes : DefaultMaxBytes;
            }
        }

        public static void Info(string message) { Write("INFO", message, null); }
        public static void Warn(string message) { Write("WARN", message, null); }
        public static void Warn(string message, Exception error) { Write("WARN", message, error); }
        public static void Error(string message, Exception error = null) { Write("ERROR", message, error); }

        private static void Write(string level, string message, Exception error)
        {
            if (String.IsNullOrEmpty(message)) return;
            try
            {
                string path = LogPath;
                string line = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
                    + " [" + level + "] " + Sanitize(message) + Describe(error) + Environment.NewLine;
                lock (Gate)
                {
                    string folder = Path.GetDirectoryName(Path.GetFullPath(path));
                    if (!String.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                    if (maxBytesExceeded(path)) Rotate(path);
                    File.AppendAllText(path, line, Utf8NoBom);
                }
            }
#pragma warning disable CA1031 // A logger swallows its own failures by design; it must never crash the caller.
            catch (Exception)
#pragma warning restore CA1031
            {
                // Diagnostics are best-effort.
            }
        }

        private static bool maxBytesExceeded(string path)
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length > configuredMaxBytes;
        }

        private static void Rotate(string path)
        {
            string backup = path + ".old";
            if (File.Exists(backup)) File.Delete(backup);
            File.Move(path, backup);
        }

        private static string Describe(Exception error)
        {
            if (error == null) return "";
            var text = new StringBuilder();
            for (Exception current = error; current != null && text.Length < 512; current = current.InnerException)
            {
                text.Append(" :: ").Append(current.GetType().Name).Append(": ").Append(Sanitize(current.Message));
            }
            return text.ToString();
        }

        private static string Sanitize(string value)
        {
            if (String.IsNullOrEmpty(value)) return "";
            return value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
        }
    }
}
