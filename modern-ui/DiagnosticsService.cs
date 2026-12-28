using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace RawAccelModern
{
    internal sealed class DiagnosticsSnapshot
    {
        internal string ApplicationVersion { get; set; }
        internal string WindowsVersion { get; set; }
        internal string Architecture { get; set; }
        internal bool InstalledDriverFilePresent { get; set; }
        internal bool BundledDriverFilePresent { get; set; }
        internal bool? DriverRunning { get; set; }
        internal string ConfigurationStatus { get; set; }
        internal bool? ActiveProfiles { get; set; }
        internal int? PollingRate { get; set; }
    }

    internal static class DiagnosticsService
    {
        internal const int MaximumLogBytes = 16 * 1024;
        internal const int MaximumLogLines = 30;

        internal static string CreateReport(DiagnosticsSnapshot snapshot, string logPath, Func<string, string> translate)
        {
            snapshot.WindowsVersion = GetWindowsVersion();
            snapshot.Architecture = RuntimeInformation.OSArchitecture.ToString();
            string log;
            try
            {
                log = ReadCrashLogTail(logPath);
                if (log == null) log = translate("No crash log found.");
                else if (String.IsNullOrWhiteSpace(log)) log = translate("No recent crash log lines.");
            }
            catch (IOException) { log = translate("Could not read the crash log."); }
            catch (UnauthorizedAccessException) { log = translate("Could not read the crash log."); }
            catch (SecurityException) { log = translate("Could not read the crash log."); }

            log = MaskPersonalData(log, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.UserName);
            if (log.Length > MaximumLogBytes) log = log.Substring(log.Length - MaximumLogBytes);
            return FormatReport(snapshot, log, translate);
        }

        internal static string FormatReport(DiagnosticsSnapshot snapshot, string crashLog, Func<string, string> translate)
        {
            string unavailable = translate("Unavailable");
            StringBuilder report = new StringBuilder();
            report.AppendLine(translate("Driver and system diagnostics"));
            report.AppendLine("Raw Accel Reimagined: " + snapshot.ApplicationVersion);
            report.AppendLine(translate("Windows version and build") + ": " + snapshot.WindowsVersion);
            report.AppendLine(translate("OS architecture") + ": " + snapshot.Architecture);
            report.AppendLine(translate("Installed rawaccel.sys") + ": " + translate(snapshot.InstalledDriverFilePresent ? "Present" : "Not found"));
            report.AppendLine(translate("Bundled rawaccel.sys") + ": " + translate(snapshot.BundledDriverFilePresent ? "Present" : "Not found"));
            report.AppendLine(translate("Raw Accel driver service") + ": " + (snapshot.DriverRunning.HasValue
                ? translate(snapshot.DriverRunning.Value ? "Running" : "Not running") : unavailable));
            report.AppendLine(translate("Configuration status") + ": " + (String.IsNullOrWhiteSpace(snapshot.ConfigurationStatus)
                ? unavailable : snapshot.ConfigurationStatus));
            report.AppendLine(translate("Active driver profiles") + ": " + (snapshot.ActiveProfiles.HasValue
                ? translate(snapshot.ActiveProfiles.Value ? "Present" : "None") : unavailable));
            report.AppendLine(translate("Mouse polling estimate (Raw Input)") + ": " + (snapshot.PollingRate.HasValue
                ? snapshot.PollingRate.Value.ToString(CultureInfo.InvariantCulture) + " Hz" : translate("No sample captured")));
            report.AppendLine();
            report.AppendLine(translate("Recent crash.log lines"));
            report.AppendLine(crashLog);
            return report.ToString();
        }

        internal static string ReadCrashLogTail(string path)
        {
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (BinaryReader reader = new BinaryReader(stream))
                {
                    long start = Math.Max(0, stream.Length - MaximumLogBytes);
                    if (start > 0) stream.Position = start - 1;
                    bool partialLine = start > 0 && stream.ReadByte() != '\n';
                    string tail = Encoding.UTF8.GetString(reader.ReadBytes(MaximumLogBytes));
                    if (partialLine)
                    {
                        int newline = tail.IndexOf('\n');
                        if (newline < 0) return String.Empty;
                        tail = tail.Substring(newline + 1);
                    }
                    else if (start == 0)
                    {
                        tail = tail.TrimStart('\uFEFF');
                    }
                    string[] lines = tail.TrimEnd('\r', '\n').Split('\n');
                    return String.Join(Environment.NewLine, lines.Skip(Math.Max(0, lines.Length - MaximumLogLines))
                        .Select(line => line.TrimEnd('\r')));
                }
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        internal static string MaskPersonalData(string text, string userProfile, string localAppData, string userName)
        {
            text = MaskFolder(text, localAppData, "%LOCALAPPDATA%");
            text = MaskFolder(text, userProfile, "%USERPROFILE%");
            // Crash entries can also refer to other Windows profiles, not just the running account.
            text = Regex.Replace(text,
                @"(?<![\w%])(?:[A-Z]:|[\\/]{2}[^\\/\r\n]+[\\/][^\\/\r\n]+)?[\\/](?:Users|Documents and Settings)[\\/][^\\/:\r\n""<>|]+",
                "%USERPROFILE%", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!String.IsNullOrWhiteSpace(userName))
            {
                text = Regex.Replace(text, @"(?<![\w%])" + Regex.Escape(userName) + @"(?![\w%])",
                    "%USERNAME%", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
            return text;
        }

        private static string MaskFolder(string text, string folder, string replacement)
        {
            if (String.IsNullOrWhiteSpace(folder)) return text;
            string pattern = Regex.Escape(folder.TrimEnd('\\', '/').Replace('/', '\\')).Replace(@"\\", @"[\\/]");
            return Regex.Replace(text, @"(?<![\w%])" + pattern + @"(?=$|[\\/"":'\s)])",
                replacement, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private static string GetWindowsVersion()
        {
            // Environment.OSVersion can report an older version when the app has no compatibility manifest.
            try
            {
                using (RegistryKey windows = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (windows != null)
                    {
                        string build = Convert.ToString(windows.GetValue("CurrentBuildNumber"), CultureInfo.InvariantCulture);
                        if (!String.IsNullOrEmpty(build))
                        {
                            string major = Convert.ToString(windows.GetValue("CurrentMajorVersionNumber"), CultureInfo.InvariantCulture);
                            string minor = Convert.ToString(windows.GetValue("CurrentMinorVersionNumber"), CultureInfo.InvariantCulture);
                            string version = String.IsNullOrEmpty(major) || String.IsNullOrEmpty(minor)
                                ? Convert.ToString(windows.GetValue("CurrentVersion"), CultureInfo.InvariantCulture) : major + "." + minor;
                            string revision = Convert.ToString(windows.GetValue("UBR"), CultureInfo.InvariantCulture);
                            string display = Convert.ToString(windows.GetValue("DisplayVersion"), CultureInfo.InvariantCulture);
                            return (String.IsNullOrEmpty(version) ? build : version + "." + build) +
                                (String.IsNullOrEmpty(revision) ? "" : "." + revision) +
                                (String.IsNullOrEmpty(display) ? "" : " (" + display + ")");
                        }
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            return Environment.OSVersion.Version.ToString();
        }
    }
}
