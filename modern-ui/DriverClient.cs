using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ServiceController = System.ServiceProcess.ServiceController;
using ServiceControllerStatus = System.ServiceProcess.ServiceControllerStatus;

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

        internal Task<int> WriteSettingsAsync(string busyMessage)
        {
            return RunWriterOperationAsync(busyMessage, WriteSettings);
        }

        internal async Task<JObject> SwitchDefaultProfileAsync(string name, string busyMessage, string validationMessage, string writerError)
        {
            JObject switched = null;
            await RunWriterOperationAsync(busyMessage, delegate
            {
                string original = File.ReadAllText(settingsPath);
                switched = JObject.Parse(original);
                ProfileService.MakeDefault(switched, name);
                ValidateSettings(switched, validationMessage);
                SettingsStore.WriteTextAtomically(settingsPath, switched.ToString(Formatting.Indented));
                try
                {
                    int result = WriteSettings();
                    CheckWriterExitCode(result, writerError);
                    return result;
                }
                catch
                {
                    SettingsStore.WriteTextAtomically(settingsPath, original);
                    throw;
                }
            });
            return switched;
        }

        private async Task<int> RunWriterOperationAsync(string busyMessage, Func<int> run)
        {
            EnsureWriterIdle(busyMessage);
            writerOperationInProgress = true;
            try
            {
                return await Task.Run(run);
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
            ConvertSettings(settings, rejectionMessage);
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

        internal static string GetActiveDefaultProfileName(bool includeDisabled)
        {
            DriverConfig active = DriverConfig.GetActive();
            return active == null || (!includeDisabled && active.defaultDeviceConfig.disable) || active.profiles == null || active.profiles.Count == 0
                ? null : active.profiles[0].name;
        }

        internal void ReadDiagnostics(DiagnosticsSnapshot snapshot)
        {
            const string driverFile = "rawaccel.sys";
            snapshot.InstalledDriverFilePresent = File.Exists(Path.Combine(Environment.SystemDirectory, "drivers", driverFile));
            snapshot.BundledDriverFilePresent = File.Exists(Path.Combine(rootDirectory, "driver", driverFile));
            try
            {
                using (ServiceController service = new ServiceController("rawaccel"))
                    snapshot.DriverRunning = service.Status == ServiceControllerStatus.Running;
            }
            catch (InvalidOperationException ex)
            {
                Win32Exception error = ex.InnerException as Win32Exception;
                if (error != null && error.NativeErrorCode == 1060) snapshot.DriverRunning = false;
            }
            if (snapshot.DriverRunning != false)
            {
                try { snapshot.ActiveProfiles = HasActiveProfiles(); }
                catch (Exception) { } // Diagnostics can still report the service status if the wrapper cannot connect.
            }
        }

        internal static void Deactivate()
        {
            DriverConfig.Deactivate();
        }

        internal static IList<MultiHandleDevice> GetDevices()
        {
            return MultiHandleDevice.GetList();
        }

        internal static List<double> SampleCurve(JObject settings, int profileIndex, double maximumInputSpeed, string rejectionMessage)
        {
            Profile profile = ConvertSettings(settings, rejectionMessage).profiles[profileIndex];
            using (ManagedAccel baseAccel = new ManagedAccel(profile))
            {
                return CurveMath.SamplePreview(maximumInputSpeed, speed =>
                {
                    using (ManagedAccel sample = baseAccel.CreateStatelessCopy())
                    {
                        Tuple<double, double> output = sample.Accelerate(1000, 0, 1.0, 1000.0 / speed);
                        return output.Item1 / 1000.0;
                    }
                });
            }
        }

        private static DriverConfig ConvertSettings(JObject settings, string rejectionMessage)
        {
            Tuple<DriverConfig, string> result = DriverConfig.Convert(settings.ToString(Formatting.None));
            if (result == null || result.Item1 == null)
                throw new InvalidDataException(rejectionMessage + " " + (result == null ? String.Empty : result.Item2));
            return result.Item1;
        }
    }
}
