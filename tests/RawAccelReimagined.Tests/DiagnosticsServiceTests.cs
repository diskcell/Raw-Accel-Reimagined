using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class DiagnosticsServiceTests
    {
        internal static void Run()
        {
            Test.Run("Diagnostic report formats the application, Windows, driver and captured polling data", delegate
            {
                DiagnosticsSnapshot snapshot = new DiagnosticsSnapshot
                {
                    ApplicationVersion = "1.8.8",
                    WindowsVersion = "10.0.26100.42 (24H2)",
                    Architecture = "X64",
                    InstalledDriverFilePresent = true,
                    BundledDriverFilePresent = false,
                    DriverRunning = true,
                    ConfigurationStatus = "Ready",
                    ActiveProfiles = false,
                    PollingRate = 1000
                };
                string report = DiagnosticsService.FormatReport(snapshot, "Example crash line", text => text);
                string[] reportLines = report.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
                foreach (string line in new[]
                {
                    "Raw Accel Reimagined: 1.8.8", "Windows version and build: 10.0.26100.42 (24H2)",
                    "OS architecture: X64", "Installed rawaccel.sys: Present", "Bundled rawaccel.sys: Not found",
                    "Raw Accel driver service: Running", "Configuration status: Ready", "Active driver profiles: None",
                    "Mouse polling estimate (Raw Input): 1000 Hz", "Recent crash.log lines", "Example crash line"
                })
                    Check.True(reportLines.Contains(line), line);

                snapshot.PollingRate = null;
                snapshot.DriverRunning = null;
                report = DiagnosticsService.FormatReport(snapshot, "", text => Localization.TranslateDiagnostic(text, "pt-BR"));
                Check.True(report.Contains("Diagnóstico do driver e do sistema"), "Portuguese heading");
                Check.True(report.Contains("Nenhuma amostra capturada"), "no estimate without captured packets");
                Check.True(report.Contains("Serviço do driver Raw Accel: Indisponível"), "unknown is distinct from stopped");
            });

            Test.Run("Diagnostic log masks Windows profile paths and account names", delegate
            {
                string input = "Cache: c:/USERS/Example User/AppData/Local/log.txt\n" +
                    "Config: D:\\Home\\Example User\\settings.json\n" +
                    "Other: C:\\Users\\Another Person\\Documents\\dump.txt\n" +
                    "Owner: DOMAIN\\EXAMPLE USER\n" +
                    "Token: Example Username";
                string masked = DiagnosticsService.MaskPersonalData(input, @"D:\Home\Example User",
                    @"C:\Users\Example User\AppData\Local", "Example User");
                Check.True(masked.Contains("%LOCALAPPDATA%/log.txt"), "more specific path masked first");
                Check.True(masked.Contains(@"%USERPROFILE%\settings.json"), "redirected user profile masked");
                Check.True(masked.Contains(@"%USERPROFILE%\Documents\dump.txt"), "other user profile masked");
                Check.True(masked.Contains(@"DOMAIN\%USERNAME%"), "standalone account masked");
                Check.True(masked.Contains("Token: Example Username"), "unrelated longer token preserved");
                Check.False(masked.Contains("Another Person"), "other profile name removed");
            });

            Test.Run("Crash log tail keeps only the latest lines in order", delegate
            {
                WithTempDirectory(directory =>
                {
                    string path = Path.Combine(directory, "crash.log");
                    string[] lines = Enumerable.Range(1, 50).Select(index => "entry " + index.ToString(CultureInfo.InvariantCulture)).ToArray();
                    File.WriteAllLines(path, lines, Encoding.UTF8);
                    string expected = String.Join(Environment.NewLine, lines.Skip(50 - DiagnosticsService.MaximumLogLines));
                    Check.Equal(expected, DiagnosticsService.ReadCrashLogTail(path), "last lines");
                });
            });

            Test.Run("Crash log tail reads a bounded byte window and skips a cut line", delegate
            {
                WithTempDirectory(directory =>
                {
                    string path = Path.Combine(directory, "crash.log");
                    string last = "Latest: ação";
                    File.WriteAllText(path, new string('x', DiagnosticsService.MaximumLogBytes * 2) + "\r\n" + last + "\r\n", Encoding.UTF8);
                    Check.Equal(last, DiagnosticsService.ReadCrashLogTail(path), "discard the oversized partial line; keep valid UTF-8 at the end");
                    File.WriteAllText(path, new string('z', DiagnosticsService.MaximumLogBytes * 2), Encoding.UTF8);
                    Check.Equal("", DiagnosticsService.ReadCrashLogTail(path), "no complete lines in the byte window");
                });
            });

            Test.Run("Missing and empty crash logs still allow a report", delegate
            {
                WithTempDirectory(directory =>
                {
                    string path = Path.Combine(directory, "crash.log");
                    Check.Equal<string>(null, DiagnosticsService.ReadCrashLogTail(path), "missing file");
                    Check.Equal<string>(null, DiagnosticsService.ReadCrashLogTail(Path.Combine(directory, "missing", "crash.log")), "missing directory");
                    DiagnosticsSnapshot snapshot = new DiagnosticsSnapshot { ApplicationVersion = "1.8.8" };
                    Check.True(DiagnosticsService.CreateReport(snapshot, path, text => text).Contains("No crash log found."), "missing log status");
                    File.WriteAllText(path, "");
                    Check.True(DiagnosticsService.CreateReport(snapshot, path, text => text).Contains("No recent crash log lines."), "empty log status");
                });
            });
        }

        private static void WithTempDirectory(Action<string> test)
        {
            string directory = Path.Combine(Path.GetTempPath(), "RawAccelDiagnostics-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try { test(directory); }
            finally { Directory.Delete(directory, true); }
        }
    }
}
