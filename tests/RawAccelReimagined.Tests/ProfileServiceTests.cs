using Newtonsoft.Json.Linq;
using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class ProfileServiceTests
    {
        internal static void Run()
        {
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

            Test.Run("Import requires a unique alternate name when the original name is taken", delegate
            {
                JObject settings = CreateSettings();
                JObject file = JObject.Parse("{\"format\":\"RawAccelReimagined.Profile\",\"formatVersion\":1,\"profile\":{\"name\":\" FPS \",\"gain\":3}}");
                JObject profile = ProfileService.ReadImportedProfile(file);
                string originalName;
                Check.Throws<ProfileRuleException>(() => ProfileService.ImportProfile(settings, profile, null, out originalName), "missing alternate name");
                Check.Throws<ProfileRuleException>(() => ProfileService.ImportProfile(settings, profile, "default", out originalName), "duplicate alternate name");
                Check.Equal("Imported", ProfileService.ImportProfile(settings, profile, " Imported ", out originalName), "normalized alternate name");
                Check.Equal("FPS", originalName, "normalized original name");
                Check.Equal(3, (int)settings["profiles"][2]["gain"], "profile values copied");
                Check.Equal(" FPS ", (string)profile["name"], "imported template left untouched");
            });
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
