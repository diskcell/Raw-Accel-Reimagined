using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace RawAccelModern
{
    internal sealed class ProfileRuleException : Exception
    {
        internal ProfileRuleException(string message) : base(message) { }
    }

    internal static class ProfileService
    {
        internal static string NormalizeName(string value)
        {
            string name = (value ?? String.Empty).Trim();
            if (name.Length == 0) throw new ProfileRuleException("Profile name is required.");
            if (name.Length > 48 || name.Any(character => Char.IsControl(character)) || name.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0)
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

        internal static JObject ReadImportedProfile(JObject file)
        {
            int formatVersion;
            if (file["format"] == null || file["format"].ToString() != "RawAccelReimagined.Profile" ||
                file["formatVersion"] == null || !Int32.TryParse(file["formatVersion"].ToString(), out formatVersion) || formatVersion != 1)
                throw new ProfileRuleException("Unsupported profile file.");
            JObject profile = file["profile"] as JObject;
            if (profile == null || profile["name"] == null)
                throw new ProfileRuleException("The imported profile is missing or invalid.");
            return profile;
        }

        internal static string ImportProfile(JObject settings, JObject importedProfile, string requestedName, out string originalName)
        {
            JArray profiles = GetExistingProfiles(settings);
            originalName = NormalizeName(importedProfile["name"].ToString());
            string targetName = originalName;
            if (HasNamedProfile(profiles.OfType<JObject>(), originalName, StringComparison.OrdinalIgnoreCase))
            {
                if (String.IsNullOrWhiteSpace(requestedName))
                    throw new ProfileRuleException("This profile name already exists. Enter a different name in New profile name and import again.");
                targetName = NormalizeName(requestedName);
                EnsureUniqueName(profiles.OfType<JObject>(), targetName);
            }
            AddProfile(profiles, importedProfile, targetName);
            return targetName;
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
            JArray profiles = settings["profiles"] as JArray;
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
