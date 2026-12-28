using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class SettingsStoreTests
    {
        internal static void Run()
        {
            Test.Run("WriteTextAtomically creates a new file without leaving a temp file", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    string path = Path.Combine(dir, "settings.json");
                    SettingsStore.WriteTextAtomically(path, "{\"a\":1}");
                    Check.Equal("{\"a\":1}", File.ReadAllText(path), "content");
                    Check.False(File.Exists(path + ".tmp"), "temp file removed");
                }
                finally { DeleteDirectory(dir); }
            });

            Test.Run("WriteTextAtomically replaces an existing file without leaving a temp file", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    string path = Path.Combine(dir, "settings.json");
                    File.WriteAllText(path, "{\"old\":true}");
                    SettingsStore.WriteTextAtomically(path, "{\"new\":true}");
                    Check.Equal("{\"new\":true}", File.ReadAllText(path), "content");
                    Check.False(File.Exists(path + ".tmp"), "temp file removed");
                    Check.Equal(1, Directory.GetFiles(dir).Length, "only the destination file remains");
                }
                finally { DeleteDirectory(dir); }
            });

            Test.Run("ReadSettingsWithRecovery returns valid settings without calling the recovery callback", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    string settingsPath = Path.Combine(dir, "settings.json");
                    string backups = Path.Combine(dir, "backups");
                    File.WriteAllText(settingsPath, "{\"profiles\":[{\"name\":\"Current\"}]}");
                    WriteBackup(backups, "settings-20260101-000000.json", "{\"profiles\":[{\"name\":\"Backup\"}]}", Utc(2026, 1, 1));

                    bool callbackCalled = false;
                    JObject result = SettingsStore.ReadSettingsWithRecovery(settingsPath, backups, delegate { callbackCalled = true; });
                    Check.Equal("Current", result["profiles"][0]["name"].ToString(), "profile");
                    Check.False(callbackCalled, "callback not called");
                }
                finally { DeleteDirectory(dir); }
            });

            Test.Run("ReadSettingsWithRecovery restores the newest valid backup when settings.json is corrupt", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    string settingsPath = Path.Combine(dir, "settings.json");
                    string backups = Path.Combine(dir, "backups");
                    File.WriteAllText(settingsPath, "{ truncated...");
                    WriteBackup(backups, "settings-20260101-000000.json", "{\"profiles\":[{\"name\":\"Older\"}]}", Utc(2026, 1, 1));
                    WriteBackup(backups, "settings-20260301-000000.json", "{\"profiles\":[{\"name\":\"Newest\"}]}", Utc(2026, 3, 1));
                    WriteBackup(backups, "settings-20260401-000000.json", "{ broken", Utc(2026, 4, 1));
                    WriteBackup(backups, "settings-20260501-000000.json", "{\"profiles\":[]}", Utc(2026, 5, 1));

                    string callbackPath = null;
                    Exception callbackError = null;
                    JObject result = SettingsStore.ReadSettingsWithRecovery(settingsPath, backups, delegate(string backupPath, Exception error)
                    {
                        callbackPath = backupPath;
                        callbackError = error;
                    });

                    Check.Equal("Newest", result["profiles"][0]["name"].ToString(), "recovered profile");
                    Check.Equal("settings-20260301-000000.json", Path.GetFileName(callbackPath), "backup reported to callback");
                    Check.True(callbackError is JsonReaderException, "callback receives the original parse error");
                    Check.Equal("Newest", JObject.Parse(File.ReadAllText(settingsPath))["profiles"][0]["name"].ToString(), "settings.json rewritten with the recovered content");
                    Check.False(File.Exists(settingsPath + ".tmp"), "temp file removed");
                }
                finally { DeleteDirectory(dir); }
            });

            Test.Run("ReadSettingsWithRecovery recovers when settings.json is missing", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    string settingsPath = Path.Combine(dir, "settings.json");
                    string backups = Path.Combine(dir, "backups");
                    WriteBackup(backups, "settings-20260202-000000.json", "{\"profiles\":[{\"name\":\"Only\"}]}", Utc(2026, 2, 2));

                    JObject result = SettingsStore.ReadSettingsWithRecovery(settingsPath, backups, null);
                    Check.Equal("Only", result["profiles"][0]["name"].ToString(), "recovered profile");
                    Check.True(File.Exists(settingsPath), "settings.json recreated");
                }
                finally { DeleteDirectory(dir); }
            });

            Test.Run("ReadSettingsWithRecovery rethrows the original error when no valid backup exists", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    string settingsPath = Path.Combine(dir, "settings.json");
                    File.WriteAllText(settingsPath, "{ truncated...");

                    Check.Throws<JsonReaderException>(delegate
                    {
                        SettingsStore.ReadSettingsWithRecovery(settingsPath, Path.Combine(dir, "missing-backups"), null);
                    }, "missing backup directory");
                    Check.Equal("{ truncated...", File.ReadAllText(settingsPath), "settings.json left untouched");
                }
                finally { DeleteDirectory(dir); }
            });

            Test.Run("FindLatestReadableBackup returns null when the directory is missing or has no usable backup", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    JObject backup;
                    Check.Equal(null, SettingsStore.FindLatestReadableBackup(Path.Combine(dir, "missing"), out backup), "missing directory");
                    string backups = Path.Combine(dir, "backups");
                    WriteBackup(backups, "settings-20260101-000000.json", "{ broken", Utc(2026, 1, 1));
                    WriteBackup(backups, "settings-20260102-000000.json", "{\"profiles\":[]}", Utc(2026, 1, 2));
                    File.WriteAllText(Path.Combine(backups, "notes.txt"), "not a backup");
                    Check.Equal(null, SettingsStore.FindLatestReadableBackup(backups, out backup), "no usable backup");
                    Check.Equal(null, backup, "out parameter");
                }
                finally { DeleteDirectory(dir); }
            });

            Test.Run("PruneOldBackups keeps the newest JSON backups and ignores other files", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    for (int i = 1; i <= 25; i++)
                        WriteBackup(dir, "settings-" + i.ToString("000") + ".json", "{}", Utc(2026, 1, 1).AddMinutes(i));
                    string notes = Path.Combine(dir, "notes.txt");
                    File.WriteAllText(notes, "keep me");
                    File.SetLastWriteTimeUtc(notes, Utc(2025, 1, 1));

                    SettingsStore.PruneOldBackups(dir, 20);

                    Check.Equal(20, Directory.GetFiles(dir, "*.json").Length, "remaining JSON backups");
                    Check.False(File.Exists(Path.Combine(dir, "settings-005.json")), "oldest backup removed");
                    Check.True(File.Exists(Path.Combine(dir, "settings-006.json")), "oldest kept backup");
                    Check.True(File.Exists(Path.Combine(dir, "settings-025.json")), "newest backup kept");
                    Check.True(File.Exists(notes), "non-JSON file untouched");

                    SettingsStore.PruneOldBackups(dir, 20);
                    Check.Equal(20, Directory.GetFiles(dir, "*.json").Length, "second run is a no-op");
                }
                finally { DeleteDirectory(dir); }
            });

            Test.Run("PruneOldBackups breaks timestamp ties by name and accepts keep = 0", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    DateTime sameTime = Utc(2026, 6, 1);
                    WriteBackup(dir, "settings-a.json", "{}", sameTime);
                    WriteBackup(dir, "settings-b.json", "{}", sameTime);
                    WriteBackup(dir, "settings-c.json", "{}", sameTime);
                    SettingsStore.PruneOldBackups(dir, 1);
                    Check.Equal(1, Directory.GetFiles(dir, "*.json").Length, "one backup kept");
                    Check.True(File.Exists(Path.Combine(dir, "settings-c.json")), "tie-break keeps the highest name");

                    WriteBackup(dir, "settings-d.json", "{}", sameTime);
                    SettingsStore.PruneOldBackups(dir, 0);
                    Check.Equal(0, Directory.GetFiles(dir, "*.json").Length, "keep = 0 removes every JSON backup");
                }
                finally { DeleteDirectory(dir); }
            });

            Test.Run("PruneOldBackups is a no-op for a missing directory or negative limit", delegate
            {
                string dir = CreateTempDirectory();
                try
                {
                    Check.ThrowsNothing(delegate { SettingsStore.PruneOldBackups(Path.Combine(dir, "missing"), 20); }, "missing directory");
                    WriteBackup(dir, "settings-1.json", "{}", Utc(2026, 1, 1));
                    Check.ThrowsNothing(delegate { SettingsStore.PruneOldBackups(dir, -1); }, "negative limit");
                    Check.True(File.Exists(Path.Combine(dir, "settings-1.json")), "file kept for negative limit");
                }
                finally { DeleteDirectory(dir); }
            });
        }

        private static DateTime Utc(int year, int month, int day)
        {
            return new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
        }

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "RawAccelReimaginedTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void DeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void WriteBackup(string directory, string name, string content, DateTime writeTimeUtc)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name);
            File.WriteAllText(path, content);
            File.SetLastWriteTimeUtc(path, writeTimeUtc);
        }
    }
}
