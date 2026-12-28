using System;
using System.Globalization;
using System.Threading;

namespace RawAccelReimagined.Tests
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            // Run every test under a comma-decimal culture so culture-dependent parsing bugs are caught.
            CultureInfo culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            Thread.CurrentThread.CurrentCulture = culture;

            Console.WriteLine("Raw Accel Reimagined - automated tests (decimal separator: '" + Thread.CurrentThread.CurrentCulture.NumberFormat.NumberDecimalSeparator + "')");
            Console.WriteLine();

            RunGroup("SettingsStore", SettingsStoreTests.Run);
            RunGroup("CurveMath", CurveMathTests.Run);
            RunGroup("DiagnosticsService", DiagnosticsServiceTests.Run);
            RunGroup("GlobalHotkeyService", GlobalHotkeyServiceTests.Run);
            RunGroup("Localization", LocalizationTests.Run);
            RunGroup("ProfileService", ProfileServiceTests.Run);
            RunGroup("UpdateService", UpdateServiceTests.Run);
            RunGroup("WindowsCommandLine", WindowsCommandLineTests.Run);
            RunGroup("ThemeManager", ThemeManagerTests.Run);
            RunGroup("UpdaterTarget", UpdaterTargetTests.Run);

            Console.WriteLine();
            Console.WriteLine("Total: " + (Test.Passed + Test.Failed) + "  Passed: " + Test.Passed + "  Failed: " + Test.Failed);
            return Test.Failed == 0 ? 0 : 1;
        }

        private static void RunGroup(string name, Action run)
        {
            Console.WriteLine("[" + name + "]");
            run();
            Console.WriteLine();
        }
    }
}
