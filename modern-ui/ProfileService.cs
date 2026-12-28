using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RawAccelModern
{
    internal sealed class ProfileRuleException : Exception
    {
        internal ProfileRuleException(string message) : base(message) { }
        internal ProfileRuleException(string message, Exception innerException) : base(message, innerException) { }
    }

    internal sealed class ProfileImport
    {
        internal JObject Settings { get; set; }
        internal IList<string> Names { get; set; }
        internal string SourceVersion { get; set; }
    }

    internal static class ProfileService
    {
        private const string SingleProfileFormat = "RawAccelReimagined.Profile";
        private const string ProfileBundleFormat = "RawAccelReimagined.Profiles";
        private const int MaximumProfileFileBytes = 2 * 1024 * 1024;
        private const int MaximumNameLength = 48;

        internal static string NormalizeName(string value)
        {
            string name = (value ?? String.Empty).Trim();
            if (name.Length == 0) throw new ProfileRuleException("Profile name is required.");
            if (name.Length > MaximumNameLength || name.Any(character => Char.IsControl(character)) || name.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0)
                throw new ProfileRuleException("Profile name contains invalid characters.");
            return name;
        }

        internal static string MakeSafeFileName(string value)
        {
            string safe = String.IsNullOrWhiteSpace(value) ? "profile" : value.Trim();
            foreach (char invalid in Path.GetInvalidFileNameChars()) safe = safe.Replace(invalid, '-');
            safe = safe.Trim(' ', '.');
            return safe.Length == 0 ? "profile" : safe;
        }

        internal static void MakeDefault(JObject settings, string profileName)
        {
            JArray profiles = GetExistingProfiles(settings);
            JObject selected = profiles.OfType<JObject>().FirstOrDefault(profile => profile["name"] != null &&
                String.Equals(profile["name"].ToString(), profileName, StringComparison.Ordinal));
            if (selected == null) throw new ProfileRuleException("The selected profile was not found.");
            if (selected == profiles[0]) return;
            selected.Remove();
            profiles.AddFirst(selected);
        }

        internal static void CreateProfile(JObject settings, string name, int? sourceIndex, Func<JObject> getDefaultSettings)
        {
            JArray profiles = GetExistingProfiles(settings);
            EnsureUniqueName(profiles.OfType<JObject>(), name);

            JObject template;
            if (sourceIndex.HasValue)
            {
                int index = sourceIndex.Value;
                if (index < 0 || index >= profiles.Count)
                    throw new ProfileRuleException("The selected profile was not found.");
                template = (JObject)profiles[index];
            }
            else
            {
                JObject defaults = getDefaultSettings();
                JArray defaultProfiles = defaults == null ? null : defaults["profiles"] as JArray;
                if (defaultProfiles == null || defaultProfiles.Count == 0)
                    throw new ProfileRuleException("The original engine rejected the configuration.");
                template = (JObject)defaultProfiles[0];
            }
            AddProfile(profiles, template, name);
        }

        // Callers edit a detached copy of settings so a cancelled confirmation leaves live settings untouched.
        internal static int RenameProfile(JObject settings, int index, string newName, out string oldName)
        {
            JArray profiles = settings["profiles"] as JArray;
            JObject selected = GetSelectedProfile(profiles, index);
            oldName = selected["name"].ToString();
            if (String.Equals(oldName, newName, StringComparison.Ordinal))
                throw new ProfileRuleException("A profile with this name already exists.");
            EnsureUniqueName(profiles.OfType<JObject>().Where(profile => profile != selected), newName);

            selected["name"] = newName;
            return ReassignDevices(settings, oldName, newName);
        }

        internal static int DeleteProfile(JObject settings, int index, string replacementName, out string deletedName)
        {
            JArray profiles = settings["profiles"] as JArray;
            if (profiles == null || index < 0 || index >= profiles.Count)
                throw new ProfileRuleException("The selected profile was not found.");
            if (profiles.Count <= 1) throw new ProfileRuleException("The last profile cannot be deleted.");
            JObject selected = GetSelectedProfile(profiles, index);
            deletedName = selected["name"].ToString();
            if (String.IsNullOrWhiteSpace(deletedName))
                throw new ProfileRuleException("The selected profile was not found.");
            if (String.IsNullOrWhiteSpace(replacementName) || String.Equals(deletedName, replacementName, StringComparison.Ordinal) ||
                !HasNamedProfile(profiles.OfType<JObject>(), replacementName, StringComparison.Ordinal))
                throw new ProfileRuleException("Select a replacement profile before deleting.");

            int count = ReassignDevices(settings, deletedName, replacementName);
            selected.Remove();
            return count;
        }

        internal static string ExportProfiles(JObject settings, int? selectedIndex, out string selectedName)
        {
            JArray profiles = GetExistingProfiles(settings);
            JObject file = new JObject();
            file["format"] = selectedIndex.HasValue ? SingleProfileFormat : ProfileBundleFormat;
            file["formatVersion"] = 1;
            file["rawAccelVersion"] = settings["version"] == null ? "unknown" : settings["version"].ToString();
            file["exportedAtUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            selectedName = null;
            if (selectedIndex.HasValue)
            {
                JObject profile = GetSelectedProfile(profiles, selectedIndex.Value);
                selectedName = profile["name"].ToString();
                file["profile"] = profile.DeepClone();
            }
            else
            {
                file["profiles"] = profiles.DeepClone();
            }
            string json = file.ToString(Formatting.Indented);
            if (Encoding.UTF8.GetByteCount(json) > MaximumProfileFileBytes)
                throw new ProfileRuleException("Profile files must be no larger than 2 MB.");
            return json;
        }

        internal static string ReadProfileFile(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (StreamReader reader = new StreamReader(stream))
            {
                if (stream.Length > MaximumProfileFileBytes)
                    throw new ProfileRuleException("Profile files must be no larger than 2 MB.");
                return reader.ReadToEnd();
            }
        }

        internal static ProfileImport PrepareImport(JObject settings, string json, string requestedName, Action<JObject> validateSettings)
        {
            JObject file = ParseProfileFile(json);
            string format = file["format"] != null && file["format"].Type == JTokenType.String ? (string)file["format"] : null;
            bool single = format == SingleProfileFormat;
            int formatVersion;
            if ((!single && format != ProfileBundleFormat) || file["formatVersion"] == null ||
                !Int32.TryParse(file["formatVersion"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out formatVersion) ||
                formatVersion != 1)
                throw new ProfileRuleException("Unsupported profile file.");

            JArray bundle = file["profiles"] as JArray;
            IEnumerable<JToken> entries = single ? (IEnumerable<JToken>)new[] { file["profile"] } : bundle;
            if (entries == null || (!single && bundle.Count == 0))
                throw new ProfileRuleException("The imported profile is missing or invalid.");

            // Validate a complete candidate without changing live settings, even if a later profile fails.
            JObject candidate = (JObject)settings.DeepClone();
            JArray profiles = GetExistingProfiles(candidate);
            HashSet<string> usedNames = new HashSet<string>(
                profiles.OfType<JObject>().Where(profile => profile["name"] != null).Select(profile => profile["name"].ToString()),
                StringComparer.OrdinalIgnoreCase);
            List<string> importedNames = new List<string>();
            foreach (JToken entry in entries)
            {
                JObject profile = entry as JObject;
                JObject parameters = profile == null ? null : profile["Whole or horizontal accel parameters"] as JObject;
                if (profile == null || profile["name"] == null || profile["name"].Type != JTokenType.String ||
                    parameters == null || parameters["mode"] == null || parameters["mode"].Type != JTokenType.String ||
                    String.IsNullOrWhiteSpace((string)parameters["mode"]))
                    throw new ProfileRuleException("The imported profile is missing or invalid.");

                string name = NormalizeName((string)profile["name"]);
                if (usedNames.Contains(name))
                {
                    if (single && !String.IsNullOrWhiteSpace(requestedName))
                    {
                        name = NormalizeName(requestedName);
                        if (usedNames.Contains(name))
                            throw new ProfileRuleException("A profile with this name already exists.");
                    }
                    else
                    {
                        name = GetUniqueImportName(name, usedNames);
                    }
                }
                usedNames.Add(name);
                importedNames.Add(name);
                AddProfile(profiles, profile, name);
            }

            try
            {
                validateSettings(candidate);
            }
            catch (JsonException ex)
            {
                throw new ProfileRuleException("The imported profile contains values that Raw Accel cannot read.", ex);
            }
            return new ProfileImport
            {
                Settings = candidate,
                Names = importedNames,
                SourceVersion = file["rawAccelVersion"] == null ? "unknown" : file["rawAccelVersion"].ToString()
            };
        }

        private static JObject ParseProfileFile(string json)
        {
            if (String.IsNullOrWhiteSpace(json))
                throw new ProfileRuleException("The profile file is empty.");
            try
            {
                using (JsonTextReader reader = new JsonTextReader(new StringReader(json)))
                {
                    reader.DateParseHandling = DateParseHandling.None;
                    reader.MaxDepth = 64;
                    JObject file = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (!reader.Read()) return file;
                }
            }
            catch (JsonException ex)
            {
                throw new ProfileRuleException("The profile file contains invalid JSON.", ex);
            }
            throw new ProfileRuleException("The profile file contains invalid JSON.");
        }

        private static string GetUniqueImportName(string original, HashSet<string> usedNames)
        {
            for (int number = 2; ; number++)
            {
                string suffix = " (" + number.ToString(CultureInfo.InvariantCulture) + ")";
                int length = Math.Min(original.Length, MaximumNameLength - suffix.Length);
                if (length < original.Length && Char.IsHighSurrogate(original[length - 1])) length--;
                string stem = original.Substring(0, length).TrimEnd();
                string name = stem + suffix;
                if (!usedNames.Contains(name)) return name;
            }
        }

        internal static JObject FindDeviceSettings(JObject settings, string id)
        {
            if (String.IsNullOrWhiteSpace(id)) return null;
            return Devices(settings).FirstOrDefault(device => MatchesDeviceId(device, id));
        }

        internal static bool SetDeviceAssociation(JObject settings, string id, string displayName, string profileName, bool removeAssociation)
        {
            JArray devices = settings["devices"] as JArray;
            if (devices == null)
            {
                devices = new JArray();
                settings["devices"] = devices;
            }

            List<JObject> matches = devices.OfType<JObject>().Where(device => MatchesDeviceId(device, id)).ToList();
            if (removeAssociation)
            {
                foreach (JObject match in matches) match.Remove();
                return matches.Count != 0;
            }

            JArray profiles = settings["profiles"] as JArray;
            if (profiles == null || !HasNamedProfile(profiles.OfType<JObject>(), profileName, StringComparison.Ordinal))
                throw new ProfileRuleException("The selected profile was not found.");

            JObject association = matches.FirstOrDefault();
            if (association == null)
            {
                association = new JObject();
                association["config"] = CloneDeviceDefaults(settings);
                devices.Add(association);
            }
            association["name"] = displayName;
            association["profile"] = profileName;
            association["id"] = id;
            if (!(association["config"] is JObject))
                association["config"] = CloneDeviceDefaults(settings);
            foreach (JObject duplicate in matches.Skip(1)) duplicate.Remove();
            return true;
        }

        internal static List<Tuple<string, string>> GetNamedDeviceAssociations(JObject settings)
        {
            List<Tuple<string, string>> associations = new List<Tuple<string, string>>();
            foreach (JObject device in Devices(settings))
            {
                string assignedProfile = device["profile"] == null ? String.Empty : device["profile"].ToString();
                if (String.IsNullOrWhiteSpace(assignedProfile)) continue;
                string deviceName = device["name"] == null ? String.Empty : device["name"].ToString();
                if (String.IsNullOrWhiteSpace(deviceName))
                    deviceName = device["id"] == null ? "Mouse" : device["id"].ToString();
                associations.Add(Tuple.Create(deviceName, assignedProfile));
            }
            return associations;
        }

        private static IEnumerable<JObject> Devices(JObject settings)
        {
            JArray devices = settings == null ? null : settings["devices"] as JArray;
            return devices == null ? Enumerable.Empty<JObject>() : devices.OfType<JObject>();
        }

        private static bool MatchesDeviceId(JObject device, string id)
        {
            return device["id"] != null && String.Equals(device["id"].ToString(), id, StringComparison.OrdinalIgnoreCase);
        }

        private static int ReassignDevices(JObject settings, string oldName, string newName)
        {
            int count = 0;
            foreach (JObject device in Devices(settings))
            {
                if (device["profile"] != null && String.Equals(device["profile"].ToString(), oldName, StringComparison.Ordinal))
                {
                    device["profile"] = newName;
                    count++;
                }
            }
            return count;
        }

        private static JArray GetExistingProfiles(JObject settings)
        {
            JArray profiles = settings == null ? null : settings["profiles"] as JArray;
            if (profiles == null || profiles.Count == 0)
                throw new ProfileRuleException("No profiles were found in settings.json.");
            return profiles;
        }

        private static JObject GetSelectedProfile(JArray profiles, int index)
        {
            JObject profile = profiles == null || index < 0 || index >= profiles.Count ? null : profiles[index] as JObject;
            if (profile == null || profile["name"] == null)
                throw new ProfileRuleException("The selected profile was not found.");
            return profile;
        }

        private static bool HasNamedProfile(IEnumerable<JObject> profiles, string name, StringComparison comparison)
        {
            return profiles.Any(profile => profile["name"] != null && String.Equals(profile["name"].ToString(), name, comparison));
        }

        private static void EnsureUniqueName(IEnumerable<JObject> profiles, string name)
        {
            if (HasNamedProfile(profiles, name, StringComparison.OrdinalIgnoreCase))
                throw new ProfileRuleException("A profile with this name already exists.");
        }

        private static void AddProfile(JArray profiles, JObject template, string name)
        {
            JObject profile = (JObject)template.DeepClone();
            profile["name"] = name;
            profiles.Add(profile);
        }

        private static JToken CloneDeviceDefaults(JObject settings)
        {
            JObject defaults = settings["defaultDeviceConfig"] as JObject;
            if (defaults == null) throw new ProfileRuleException("defaultDeviceConfig was not found.");
            return defaults.DeepClone();
        }
    }
}
