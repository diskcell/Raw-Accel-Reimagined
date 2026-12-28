using System;
using System.IO;
using RawAccelUpdater;

namespace RawAccelReimagined.Tests
{
    internal static class UpdaterTargetTests
    {
        internal static void Run()
        {
            Test.Run("An existing installation is accepted and its path is normalized", delegate
            {
                string target = CreateTempDirectory();
                try
                {
                    File.WriteAllText(Path.Combine(target, "RawAccelReimagined.exe"), "test executable marker");
                    Check.Equal(target, UpdaterTarget.Validate(target), "installation directory");
                    Check.Equal(target, UpdaterTarget.Validate(Path.Combine(target, ".") + "\\"), "normalized directory");
                }
                finally
                {
                    Directory.Delete(target, true);
                }
            });

            Test.Run("Empty, relative, drive-relative and network paths are rejected", delegate
            {
                foreach (string value in new[] { null, "", " \t ", ".", @"apps\Raw Accel", @"\Raw Accel", @"C:Raw Accel", @"\\server\share\Raw Accel" })
                    Check.Throws<ArgumentException>(() => UpdaterTarget.Validate(value), "invalid target: " + value);
            });

            Test.Run("A drive root is rejected even when written with dot segments", delegate
            {
                string root = Path.GetPathRoot(Path.GetTempPath());
                foreach (string value in new[] { root, root + ".", Path.Combine(root, "apps", "..") })
                {
                    ArgumentException error = Check.Throws<ArgumentException>(() => UpdaterTarget.Validate(value), "drive root: " + value);
                    Check.Equal("--target cannot be a drive root.", error.Message, "drive-root rule");
                }
            });

            Test.Run("Windows, System32 and Program Files roots are rejected before checking for the executable", delegate
            {
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                CheckProtectedFolder(windows);
                CheckProtectedFolder(Environment.SystemDirectory);
                CheckProtectedFolder(Path.Combine(windows, "System32", "Raw Accel"));
                CheckProtectedFolder(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
                string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                if (!String.IsNullOrEmpty(programFilesX86)) CheckProtectedFolder(programFilesX86);
            });

            Test.Run("A missing target and a directory without the expected executable are rejected", delegate
            {
                string target = CreateTempDirectory();
                try
                {
                    string missing = Path.Combine(target, "missing");
                    Check.Throws<DirectoryNotFoundException>(() => UpdaterTarget.Validate(missing), "missing installation directory");
                    File.WriteAllText(Path.Combine(target, "RawAccelUpdater.exe"), "wrong executable");
                    Check.Throws<FileNotFoundException>(() => UpdaterTarget.Validate(target), "expected executable missing");
                    Directory.CreateDirectory(Path.Combine(target, "RawAccelReimagined.exe"));
                    Check.Throws<FileNotFoundException>(() => UpdaterTarget.Validate(target), "executable name is a directory");
                }
                finally
                {
                    Directory.Delete(target, true);
                }
            });
        }

        private static void CheckProtectedFolder(string path)
        {
            ArgumentException error = Check.Throws<ArgumentException>(() => UpdaterTarget.Validate(path), "protected folder: " + path);
            Check.Equal("--target cannot be a protected system folder.", error.Message, "protected-folder rule");
        }

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "Raw Accel target " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
