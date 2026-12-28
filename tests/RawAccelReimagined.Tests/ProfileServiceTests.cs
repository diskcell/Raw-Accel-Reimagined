using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class ProfileServiceTests
    {
        internal static void Run()
        {
            Test.Run("Switching the default profile retains all profiles and device assignments", delegate
            {
                JObject settings = CreateSettings();
                JToken devices = settings["devices"].DeepClone();
                JToken defaults = settings["defaultDeviceConfig"].DeepClone();
                ProfileService.MakeDefault(settings, "Default");
                Check.Equal("Default", (string)settings["profiles"][0]["name"], "new default is first");
                Check.Equal("FPS", (string)settings["profiles"][1]["name"], "previous default is retained");
                Check.True(JToken.DeepEquals(devices, settings["devices"]), "device associations unchanged");
                Check.True(JToken.DeepEquals(defaults, settings["defaultDeviceConfig"]), "device configuration unchanged");
                Check.Throws<ProfileRuleException>(() => ProfileService.MakeDefault(settings, "Missing"), "missing profile");
                Check.Equal("Default", (string)settings["profiles"][0]["name"], "failed switch leaves default unchanged");
            });

            Test.Run("Profile names are trimmed and reject empty, long and invalid values", delegate
            {
                Check.Equal("Perfil FPS", ProfileService.NormalizeName("  Perfil FPS  "), "trim");
                Check.Equal(new string('a', 48), ProfileService.NormalizeName(new string('a', 48)), "length limit");
                foreach (string invalid in new[] { null, "  ", "a/b", "a\\b", "a:b", "a?b", "a\tb", new string('a', 49) })
                    Check.Throws<ProfileRuleException>(() => ProfileService.NormalizeName(invalid), "invalid name");
            });

            Test.Run("Creation and rename reject case-insensitive duplicates; a case-only rename is allowed", delegate
            {
                JObject settings = CreateSettings();
                string oldName;
                Check.Throws<ProfileRuleException>(() => ProfileService.CreateProfile(settings, "fPs", 0, null), "duplicate creation");
                Check.Throws<ProfileRuleException>(() => ProfileService.RenameProfile(settings, 0, "default", out oldName), "duplicate rename");
                Check.Throws<ProfileRuleException>(() => ProfileService.RenameProfile(settings, 0, "FPS", out oldName), "unchanged name");
                Check.Equal(1, ProfileService.RenameProfile(settings, 0, "fps", out oldName), "affected device count");
                Check.Equal("FPS", oldName, "previous name");
                Check.Equal("fps", (string)settings["profiles"][0]["name"], "renamed profile");
                Check.Equal("fps", (string)settings["devices"][0]["profile"], "device follows the rename");
            });

            Test.Run("New and duplicated profiles copy their templates", delegate
            {
                JObject settings = CreateSettings();
                JObject defaults = JObject.Parse("{\"profiles\":[{\"name\":\"Template\",\"gain\":1}]}");
                ProfileService.CreateProfile(settings, "Copy", 0, null);
                ProfileService.CreateProfile(settings, "Clean", null, () => defaults);
                JArray profiles = (JArray)settings["profiles"];
                Check.Equal(4, profiles.Count, "profile count");
                Check.Equal("Copy", (string)profiles[2]["name"], "duplicate name");
                Check.Equal(2, (int)profiles[2]["gain"], "duplicate copies values");
                Check.Equal("Clean", (string)profiles[3]["name"], "clean name");
                Check.Equal(1, (int)profiles[3]["gain"], "clean uses defaults");
                Check.Equal("FPS", (string)profiles[0]["name"], "source kept its name");
                Check.Equal("Template", (string)defaults["profiles"][0]["name"], "default template kept its name");
            });

            Test.Run("Deleting a profile requires a different existing substitute and leaves the last profile intact", delegate
            {
                JObject settings = CreateSettings();
                string deletedName;
                foreach (string invalid in new[] { null, "", "FPS", "default", "Missing" })
                    Check.Throws<ProfileRuleException>(() => ProfileService.DeleteProfile(settings, 0, invalid, out deletedName), "invalid substitute");
                Check.Equal(2, ((JArray)settings["profiles"]).Count, "failed deletes kept both profiles");
                Check.Equal("FPS", (string)settings["devices"][0]["profile"], "failed deletes kept associations");
                Check.Equal(1, ProfileService.DeleteProfile(settings, 0, "Default", out deletedName), "reassigned device count");
                Check.Equal("FPS", deletedName, "deleted name");
                Check.Equal("Default", (string)settings["profiles"][0]["name"], "substitute remains");
                Check.Equal("Default", (string)settings["devices"][0]["profile"], "device moved to substitute");
                Check.Throws<ProfileRuleException>(() => ProfileService.DeleteProfile(settings, 0, "Default", out deletedName), "last profile");
                Check.Equal(1, ((JArray)settings["profiles"]).Count, "last profile was not removed");
            });

            Test.Run("Device associations match IDs case-insensitively and preserve custom config", delegate
            {
                JObject settings = CreateSettings();
                JArray devices = (JArray)settings["devices"];
                devices.Add(JObject.Parse("{\"id\":\"MOUSE-A\",\"profile\":\"FPS\"}"));
                Check.Equal("FPS", (string)ProfileService.FindDeviceSettings(settings, "MOUSE-A")["profile"], "case-insensitive lookup");
                Check.Throws<ProfileRuleException>(() => ProfileService.SetDeviceAssociation(settings, "mouse-a", "Mouse A", "missing", false), "unknown profile");
                Check.True(ProfileService.SetDeviceAssociation(settings, "MOUSE-A", "Updated mouse", "Default", false), "update association");
                Check.Equal(2, devices.Count, "only the duplicate ID was removed");
                JObject associated = ProfileService.FindDeviceSettings(settings, "mouse-a");
                Check.Equal("Default", (string)associated["profile"], "assigned profile");
                Check.Equal(1600, (int)associated["config"]["dpi"], "custom config retained");
                Check.Equal("Updated mouse", ProfileService.GetNamedDeviceAssociations(settings)[0].Item1, "display name");
                Check.True(ProfileService.SetDeviceAssociation(settings, "mouse-a", null, null, true), "remove association");
                Check.Equal<JObject>(null, ProfileService.FindDeviceSettings(settings, "mouse-a"), "removed device has default settings");
                Check.False(ProfileService.SetDeviceAssociation(settings, "mouse-a", null, null, true), "removing absent device is a no-op");
                Check.Equal(1, devices.Count, "other device kept");
            });

            Test.Run("A new device association clones the default device configuration", delegate
            {
                JObject settings = CreateSettings();
                Check.True(ProfileService.SetDeviceAssociation(settings, "mouse-c", "Mouse C", "FPS", false), "create association");
                JObject device = ProfileService.FindDeviceSettings(settings, "mouse-c");
                Check.True(JToken.DeepEquals(settings["defaultDeviceConfig"], device["config"]), "copied default values");
                device["config"]["dpi"] = 1200;
                Check.Equal(800, (int)settings["defaultDeviceConfig"]["dpi"], "defaults untouched");
            });

            Test.Run("A single profile round-trips without transferring device settings", delegate
            {
                JObject source = CreatePortableSettings();
                string selectedName;
                string json = ProfileService.ExportProfiles(source, 0, out selectedName);
                Check.Equal("FPS", selectedName, "export name");
                JObject file = JObject.Parse(json);
                Check.Equal("RawAccelReimagined.Profile", (string)file["format"], "existing single-profile format");
                Check.Equal<JToken>(null, file["devices"], "no devices exported");
                Check.Equal<JToken>(null, file["defaultDeviceConfig"], "no device defaults exported");
                file["devices"] = new JArray(new JObject(new JProperty("id", "foreign")));

                JObject destination = CreatePortableSettings();
                ((JArray)destination["profiles"])[0].Remove();
                JObject evaluated = null;
                ProfileImport import = ProfileService.PrepareImport(destination, file.ToString(), null, candidate => evaluated = candidate);
                Check.Equal("FPS", import.Names[0], "imported name");
                Check.Equal("1.7.0", import.SourceVersion, "source Raw Accel version");
                Check.Equal(import.Settings, evaluated, "result was presented to the validator");
                Check.True(JToken.DeepEquals(source["profiles"][0], import.Settings["profiles"][1]), "profile values round-trip");
                Check.True(JToken.DeepEquals(destination["devices"], import.Settings["devices"]), "device settings unchanged");
                Check.Equal(1, ((JArray)destination["profiles"]).Count, "original settings untouched");
            });

            Test.Run("A bundle exports all profiles and imports them with unique names", delegate
            {
                JObject settings = CreatePortableSettings();
                string selectedName;
                string json = ProfileService.ExportProfiles(settings, null, out selectedName);
                Check.Equal<string>(null, selectedName, "no single selection");
                ProfileImport result = ProfileService.PrepareImport(settings, json, "not used for bundles", candidate => { });
                Check.Equal(2, result.Names.Count, "imported count");
                Check.Equal("FPS (2)", result.Names[0], "first profile renamed");
                Check.Equal("Default (2)", result.Names[1], "second profile renamed");
                Check.Equal("FPS", (string)result.Settings["profiles"][0]["name"], "existing profile kept");
                Check.Equal("Default", (string)result.Settings["profiles"][1]["name"], "existing default kept");
            });

            Test.Run("Import rejects empty, corrupt, unsupported and incomplete JSON before engine validation", delegate
            {
                JObject settings = CreatePortableSettings();
                foreach (string invalid in new[]
                {
                    null, "", " \n ", "{ broken", "[]", "{}",
                    "{\"format\":\"RawAccelReimagined.Profile\",\"formatVersion\":1,\"profile\":{}}",
                    "{\"format\":\"RawAccelReimagined.Profile\",\"formatVersion\":1,\"profile\":{\"name\":\"New\"}}",
                    "{\"format\":\"RawAccelReimagined.Profiles\",\"formatVersion\":1,\"profiles\":[]}",
                    "{\"format\":\"RawAccelReimagined.Profiles\",\"formatVersion\":1,\"profiles\":[null]}",
                    "{\"format\":\"RawAccelReimagined.Profile\",\"formatVersion\":1,\"formatVersion\":1}",
                    "{} {}"
                })
                {
                    bool validated = false;
                    Check.Throws<ProfileRuleException>(() => ProfileService.PrepareImport(settings, invalid, null, candidate => validated = true), "invalid profile JSON");
                    Check.False(validated, "validator was not called");
                    Check.Equal(2, ((JArray)settings["profiles"]).Count, "existing profiles unchanged");
                }
            });

            Test.Run("Conflicting names are suffixed without overwriting profiles and accept a unique override", delegate
            {
                JObject settings = CreatePortableSettings();
                ProfileService.CreateProfile(settings, "fps (2)", 0, null);
                string selectedName;
                string json = ProfileService.ExportProfiles(settings, 0, out selectedName);
                ProfileImport automatic = ProfileService.PrepareImport(settings, json, null, candidate => { });
                Check.Equal("FPS (3)", automatic.Names[0], "next available case-insensitive suffix");
                Check.Equal("FPS", (string)automatic.Settings["profiles"][0]["name"], "original was not overwritten");
                Check.Throws<ProfileRuleException>(() => ProfileService.PrepareImport(settings, json, "default", candidate => { }), "duplicate override");
                Check.Equal("Imported", ProfileService.PrepareImport(settings, json, " Imported ", candidate => { }).Names[0], "normalized override");

                string longName = new string('a', 48);
                ProfileService.CreateProfile(settings, longName, 0, null);
                json = ProfileService.ExportProfiles(settings, 3, out selectedName);
                ProfileImport longNameImport = ProfileService.PrepareImport(settings, json, null, candidate => { });
                Check.Equal(new string('a', 44) + " (2)", longNameImport.Names[0], "suffix obeys name length limit");
            });

            Test.Run("An engine validation failure does not change the existing profiles or devices", delegate
            {
                JObject settings = CreatePortableSettings();
                JObject original = (JObject)settings.DeepClone();
                string selectedName;
                string json = ProfileService.ExportProfiles(settings, 0, out selectedName);
                InvalidDataException error = new InvalidDataException("engine rejection");
                InvalidDataException actual = Check.Throws<InvalidDataException>(() => ProfileService.PrepareImport(settings, json, null, candidate =>
                {
                    Check.Equal(3, ((JArray)candidate["profiles"]).Count, "validator sees merged settings");
                    throw error;
                }), "engine rejection");
                Check.Equal(error, actual, "original engine error propagated");
                ProfileRuleException malformed = Check.Throws<ProfileRuleException>(() => ProfileService.PrepareImport(
                    settings, json, null, candidate => { throw new JsonSerializationException("invalid mode"); }), "engine deserialization rejection");
                Check.Equal("The imported profile contains values that Raw Accel cannot read.", malformed.Message, "clear import error");
                Check.True(JToken.DeepEquals(original, settings), "source settings untouched");
            });
        }

        private static JObject CreatePortableSettings()
        {
            JObject settings = CreateSettings();
            settings["version"] = "1.7.0";
            foreach (JObject profile in (JArray)settings["profiles"])
                profile["Whole or horizontal accel parameters"] = new JObject(new JProperty("mode", "natural"));
            return settings;
        }

        private static JObject CreateSettings()
        {
            return JObject.Parse(
                "{\"profiles\":[{\"name\":\"FPS\",\"gain\":2},{\"name\":\"Default\",\"gain\":1}]," +
                "\"defaultDeviceConfig\":{\"dpi\":800}," +
                "\"devices\":[{\"id\":\"mouse-a\",\"name\":\"Mouse A\",\"profile\":\"FPS\",\"config\":{\"dpi\":1600}}," +
                "{\"id\":\"mouse-b\",\"profile\":\"Default\"}]}");
        }
    }
}
