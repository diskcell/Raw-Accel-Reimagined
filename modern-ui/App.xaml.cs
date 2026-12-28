using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;

namespace RawAccelModern
{
    public partial class App : Application
    {
        private const string SingleInstanceMutexName = "Local\\RawAccelReimagined.SingleInstance";
        private Mutex instanceMutex;
        private bool ownsInstanceMutex;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        protected override void OnStartup(StartupEventArgs e)
        {
            // --deactivate is a fire-and-forget helper and must keep working while the main instance is open.
            if (e.Args != null && System.Array.Exists(e.Args, delegate(string arg) { return arg.Equals("--deactivate", System.StringComparison.OrdinalIgnoreCase); }))
            {
                try
                {
                    DriverConfig.Deactivate();
                    Shutdown(0);
                }
                catch
                {
                    Shutdown(1);
                }
                return;
            }

            if (!TryAcquireSingleInstance())
            {
                ShowAlreadyRunningMessage();
                Shutdown(0);
                return;
            }

            RegisterCrashHandlers();

            // This UI is mostly static. Software rendering avoids loading the much larger
            // vendor GPU stack while keeping mouse acceleration calculations untouched.
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            try
            {
                SetCurrentProcessExplicitAppUserModelID("RawAccel.Reimagined");
            }
            catch
            {
                // Older Windows versions may not expose this shell API.
            }

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (instanceMutex != null)
            {
                if (ownsInstanceMutex)
                {
                    try { instanceMutex.ReleaseMutex(); }
                    catch (ApplicationException) { }
                }
                instanceMutex.Dispose();
                instanceMutex = null;
                ownsInstanceMutex = false;
            }
            base.OnExit(e);
        }

        private bool TryAcquireSingleInstance()
        {
            bool createdNew;
            Mutex mutex;
            try
            {
                mutex = new Mutex(true, SingleInstanceMutexName, out createdNew);
            }
            catch (UnauthorizedAccessException)
            {
                // The mutex exists but belongs to another security context; treat it as another running instance.
                return false;
            }

            if (!createdNew)
            {
                // The named mutex already exists. It is only available to us if no other instance currently owns it
                // (for example after the previous instance exited without releasing it).
                bool acquired;
                try
                {
                    acquired = mutex.WaitOne(0, false);
                }
                catch (AbandonedMutexException)
                {
                    // The previous owner crashed; ownership is now ours.
                    acquired = true;
                }
                if (!acquired)
                {
                    mutex.Dispose();
                    return false;
                }
            }

            instanceMutex = mutex;
            ownsInstanceMutex = true;
            return true;
        }

        private static void ShowAlreadyRunningMessage()
        {
            try
            {
                AppDialog.Show(
                    "Raw Accel Reimagined is already running. Look for its icon in the notification area (system tray).",
                    "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch
            {
                // The running instance is still the source of truth; a failed notice must not keep this process alive.
            }
        }

        private void RegisterCrashHandlers()
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            CrashReporter.Log("Unhandled UI exception", e.Exception);
            e.Handled = true;
            try
            {
                string details = e.Exception == null ? String.Empty : "\n\n" + e.Exception.Message;
                AppDialog.Show(
                    "Raw Accel Reimagined encountered an unexpected error and will try to keep running." + details +
                    "\n\nDetails were saved to:\n" + CrashReporter.CrashLogPath,
                    "Raw Accel Reimagined", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch
            {
                // Never let the error dialog itself crash the application.
            }
        }

        private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            CrashReporter.Log("Unhandled domain exception", e.ExceptionObject as Exception);
        }

        private void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            CrashReporter.Log("Unobserved task exception", e.Exception);
            e.SetObserved();
        }
    }
}
