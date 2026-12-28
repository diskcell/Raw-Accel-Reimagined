using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RawAccelModern
{
    /// <summary>
    /// Pure persistence helpers for settings.json and its local backups. This class does not
    /// depend on WPF controls so it can be unit tested directly.
    /// </summary>
    internal static class SettingsStore
    {
        internal const int DefaultMaximumBackups = 20;

        /// <summary>
        /// Writes <paramref name="content"/> to <paramref name="path"/> through a temporary file so a crash
        /// or power loss in the middle of the write never leaves a truncated destination file.
        /// </summary>
        internal static void WriteTextAtomically(string path, string content)
        {
            string temporaryPath = path + ".tmp";
            File.WriteAllText(temporaryPath, content);
            if (!File.Exists(path))
            {
                File.Move(temporaryPath, path);
                return;
            }
            try
            {
                File.Replace(temporaryPath, path, null, true);
            }
            catch (IOException)
            {
                File.Copy(temporaryPath, path, true);
                File.Delete(temporaryPath);
            }
            catch (UnauthorizedAccessException)
            {
                File.Copy(temporaryPath, path, true);
                File.Delete(temporaryPath);
            }
        }

        /// <summary>
        /// Reads and parses settings.json. When the file is missing, unreadable or contains invalid JSON,
        /// the newest readable backup in <paramref name="backupDirectory"/> that has at least one profile is
        /// restored into <paramref name="settingsPath"/> and returned. If no valid backup exists, the
        /// original load error is rethrown.
        /// </summary>
        internal static JObject ReadSettingsWithRecovery(string settingsPath, string backupDirectory, Action<string, Exception> onRecovered)
        {
            try
            {
                return JObject.Parse(File.ReadAllText(settingsPath));
            }
            catch (Exception loadError)
            {
                if (!(loadError is JsonException) && !(loadError is IOException) && !(loadError is UnauthorizedAccessException)) throw;

                JObject recovered;
                string backupPath = FindLatestReadableBackup(backupDirectory, out recovered);
                if (backupPath == null) throw;

                if (onRecovered != null) onRecovered(backupPath, loadError);
                WriteTextAtomically(settingsPath, recovered.ToString(Formatting.Indented));
                return recovered;
            }
        }

        /// <summary>
        /// Returns the path of the most recent readable *.json backup that parses as a settings file
        /// containing at least one profile, or null when none is usable. Unreadable or incomplete
        /// backups are skipped and older ones are tried.
        /// </summary>
        internal static string FindLatestReadableBackup(string backupDirectory, out JObject backup)
        {
            backup = null;
            try
            {
                if (String.IsNullOrWhiteSpace(backupDirectory) || !Directory.Exists(backupDirectory)) return null;
                FileInfo[] candidates = new DirectoryInfo(backupDirectory).GetFiles("*.json");
                Array.Sort(candidates, delegate(FileInfo left, FileInfo right)
                {
                    int byTime = right.LastWriteTimeUtc.CompareTo(left.LastWriteTimeUtc);
                    return byTime != 0 ? byTime : String.CompareOrdinal(right.Name, left.Name);
                });
                foreach (FileInfo candidate in candidates)
                {
                    try
                    {
                        JObject parsed = JObject.Parse(File.ReadAllText(candidate.FullName));
                        JArray profiles = parsed["profiles"] as JArray;
                        if (profiles == null || profiles.Count == 0) continue;
                        backup = parsed;
                        return candidate.FullName;
                    }
                    catch (Exception)
                    {
                        // Skip unreadable or incomplete backups and keep looking for an older valid one.
                    }
                }
            }
            catch (Exception)
            {
                // Recovery is best-effort; when it cannot run, the original load error is reported.
            }
            return null;
        }

        /// <summary>
        /// Keeps only the <paramref name="keep"/> most recent *.json backups in <paramref name="backupDirectory"/>.
        /// Non-JSON files are left untouched and any I/O failure is ignored (housekeeping only).
        /// </summary>
        internal static void PruneOldBackups(string backupDirectory, int keep)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(backupDirectory) || keep < 0 || !Directory.Exists(backupDirectory)) return;
                FileInfo[] files = new DirectoryInfo(backupDirectory).GetFiles("*.json");
                if (files.Length <= keep) return;
                Array.Sort(files, delegate(FileInfo left, FileInfo right)
                {
                    int byTime = right.LastWriteTimeUtc.CompareTo(left.LastWriteTimeUtc);
                    return byTime != 0 ? byTime : String.CompareOrdinal(right.Name, left.Name);
                });
                for (int index = keep; index < files.Length; index++)
                {
                    try { files[index].Delete(); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (Exception)
            {
                // Backup rotation is housekeeping only and must never block a settings operation or recovery.
            }
        }
    }
}
