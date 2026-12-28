using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RawAccelModern
{
    internal sealed class DriverClient
    {
        private readonly string rootDirectory;
        private readonly string settingsPath;
        private readonly Func<string, string> translate;
        private bool writerOperationInProgress;

        internal DriverClient(string rootDirectory, string settingsPath, Func<string, string> translate)
        {
            this.rootDirectory = rootDirectory;
            this.settingsPath = settingsPath;
            this.translate = translate;
        }

        internal void EnsureWriterIdle(string busyMessage)
        {
            if (writerOperationInProgress) throw new InvalidOperationException(busyMessage);
        }

        internal async Task<int> WriteSettingsAsync(string busyMessage)
        {
            EnsureWriterIdle(busyMessage);
            writerOperationInProgress = true;
            try
            {
                return await Task.Run(() => WriteSettings());
            }
            finally
            {
                writerOperationInProgress = false;
            }
        }

        internal int WriteSettings()
        {
            ProcessStartInfo start = new ProcessStartInfo
            {
                FileName = Path.Combine(rootDirectory, "writer.exe"),
                Arguments = "\"" + settingsPath + "\"",
                WorkingDirectory = rootDirectory,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (Process process = Process.Start(start))
            {
                if (process == null) throw new InvalidOperationException(translate("Could not start writer.exe."));
                if (!process.WaitForExit(7000))
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                            process.WaitForExit(1000);
                        }
                    }
                    catch
                    {
                        // The process may have already exited or be inaccessible.
                    }
                    throw new TimeoutException(translate("The driver did not respond within the expected time."));
                }
                return process.ExitCode;
            }
        }

        internal static void CheckWriterExitCode(int exitCode, string errorFormat)
        {
            if (exitCode != 0) throw new InvalidOperationException(String.Format(errorFormat, exitCode));
        }

        internal static void ValidateSettings(JObject settings, string rejectionMessage)
        {
            Tuple<DriverConfig, string> result = ConvertSettings(settings);
            if (result == null || result.Item1 == null)
                throw new InvalidDataException(rejectionMessage + " " + (result == null ? String.Empty : result.Item2));
        }

        internal static JObject GetDefaultSettings()
        {
            DriverConfig config = DriverConfig.GetDefault();
            return config == null ? null : config.ToJObject();
        }

        internal static bool HasActiveProfiles()
        {
            DriverConfig active = DriverConfig.GetActive();
            return active != null && active.profiles != null && active.profiles.Count > 0;
        }

        internal static void Deactivate()
        {
            DriverConfig.Deactivate();
        }

        internal static IList<MultiHandleDevice> GetDevices()
        {
            return MultiHandleDevice.GetList();
        }

        internal static void SampleCurve(JObject settings, int profileIndex, double maximumInputSpeed, IList<double> values)
        {
            Tuple<DriverConfig, string> conversion = ConvertSettings(settings);
            if (conversion == null || conversion.Item1 == null)
                throw new InvalidDataException(conversion == null ? "Driver conversion failed" : conversion.Item2);

            Profile profile = conversion.Item1.profiles[profileIndex];
            using (ManagedAccel baseAccel = new ManagedAccel(profile))
            {
                for (int i = 0; i <= 100; i++)
                {
                    double speed = Math.Max(0.01, maximumInputSpeed * i / 100.0);
                    using (ManagedAccel sample = baseAccel.CreateStatelessCopy())
                    {
                        Tuple<double, double> output = sample.Accelerate(1000, 0, 1.0, 1000.0 / speed);
                        values.Add(Math.Max(0, output.Item1 / 1000.0));
                    }
                }
            }
        }

        private static Tuple<DriverConfig, string> ConvertSettings(JObject settings)
        {
            return DriverConfig.Convert(settings.ToString(Formatting.None));
        }
    }
}
