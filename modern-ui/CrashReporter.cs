using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace RawAccelModern
{
    internal static class CrashReporter
    {
        private const long MaximumLogBytes = 1024 * 1024;
        private static readonly object SyncRoot = new object();

        internal static string LogDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RawAccelReimagined", "Logs");
            }
        }

        internal static string CrashLogPath
        {
            get { return Path.Combine(LogDirectory, "crash.log"); }
        }

        internal static void Log(string context, Exception exception)
        {
            try
            {
                lock (SyncRoot)
                {
                    Directory.CreateDirectory(LogDirectory);
                    string path = CrashLogPath;
                    FileInfo existing = new FileInfo(path);
                    if (existing.Exists && existing.Length > MaximumLogBytes)
                    {
                        string previous = path + ".prev";
                        if (File.Exists(previous)) File.Delete(previous);
                        File.Move(path, previous);
                    }

                    StringBuilder entry = new StringBuilder();
                    entry.AppendLine("==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " ====");
                    entry.AppendLine("Context: " + (context ?? String.Empty));
                    entry.AppendLine("Version: " + GetVersion());
                    entry.AppendLine("OS: " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " (64-bit)" : " (32-bit)"));
                    entry.AppendLine("CLR: " + Environment.Version);
                    entry.AppendLine("Exception: " + (exception == null ? "(none)" : exception.ToString()));
                    entry.AppendLine();
                    File.AppendAllText(path, entry.ToString(), Encoding.UTF8);
                }
            }
            catch
            {
                // Crash logging is diagnostic only and must never throw or mask the original error.
            }
        }

        private static string GetVersion()
        {
            try
            {
                Version version = Assembly.GetExecutingAssembly().GetName().Version;
                return version == null ? "unknown" : version.ToString();
            }
            catch
            {
                return "unknown";
            }
        }
    }
}
