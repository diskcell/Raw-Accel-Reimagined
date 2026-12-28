using System;
using System.IO;

namespace RawAccelUpdater
{
    internal static class UpdaterTarget
    {
        internal const string ApplicationExecutable = "RawAccelReimagined.exe";
        private static readonly char[] DirectorySeparators = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };

        internal static string Validate(string value)
        {
            if (String.IsNullOrWhiteSpace(value))
                throw new ArgumentException("Missing required --target argument.");

            // Path.IsPathRooted also accepts drive-relative paths such as C:folder.
            string root = Path.GetPathRoot(value);
            if (root == null || root.Length != 3 || root[1] != ':' ||
                Array.IndexOf(DirectorySeparators, root[2]) < 0)
                throw new ArgumentException("--target must be an absolute drive path to the application folder.");

            string target = Path.GetFullPath(value).TrimEnd(DirectorySeparators);
            if (String.Equals(target, root.TrimEnd(DirectorySeparators), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("--target cannot be a drive root.");

            if (IsSpecialFolder(target, Environment.SpecialFolder.Windows, true) ||
                IsSpecialFolder(target, Environment.SpecialFolder.System, true) ||
                IsSpecialFolder(target, Environment.SpecialFolder.SystemX86, true) ||
                IsSpecialFolder(target, Environment.SpecialFolder.ProgramFiles, false) ||
                IsSpecialFolder(target, Environment.SpecialFolder.ProgramFilesX86, false) ||
                IsSpecialFolder(target, Environment.SpecialFolder.CommonProgramFiles, true) ||
                IsSpecialFolder(target, Environment.SpecialFolder.CommonProgramFilesX86, true))
                throw new ArgumentException("--target cannot be a protected system folder.");

            if (!Directory.Exists(target))
                throw new DirectoryNotFoundException("The application folder was not found: " + target);

            string executable = Path.Combine(target, ApplicationExecutable);
            if (!File.Exists(executable))
                throw new FileNotFoundException("The application folder does not contain " + ApplicationExecutable + ".", executable);

            for (DirectoryInfo directory = new DirectoryInfo(target); directory != null; directory = directory.Parent)
            {
                if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new ArgumentException("--target cannot use a directory junction or symbolic link.");
            }
            if ((File.GetAttributes(executable) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("The application executable cannot be a symbolic link.");

            return target;
        }

        private static bool IsSpecialFolder(string target, Environment.SpecialFolder folder, bool includeChildren)
        {
            string systemPath = Environment.GetFolderPath(folder);
            if (String.IsNullOrEmpty(systemPath)) return false;

            systemPath = Path.GetFullPath(systemPath).TrimEnd(DirectorySeparators);
            return String.Equals(target, systemPath, StringComparison.OrdinalIgnoreCase) ||
                (includeChildren && target.StartsWith(systemPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        }
    }
}
