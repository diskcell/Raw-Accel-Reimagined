using System;
using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class GlobalHotkeyServiceTests
    {
        internal static void Run()
        {
            Test.Run("Global shortcut combinations round-trip in canonical form", delegate
            {
                for (int digit = 1; digit <= 9; digit++)
                {
                    string shortcut = GlobalHotkeyService.Format(digit);
                    Check.Equal("Ctrl+Shift+" + digit, shortcut, "display form");
                    int parsed;
                    Check.True(GlobalHotkeyService.TryParse(shortcut, out parsed), "valid combination");
                    Check.Equal(digit, parsed, "virtual key digit");
                }
                int normalized;
                Check.True(GlobalHotkeyService.TryParse(" SHIFT + ctrl + 3 ", out normalized), "normalize case, order and spaces");
                Check.Equal("Ctrl+Shift+3", GlobalHotkeyService.Format(normalized), "canonical form");
            });

            Test.Run("Global shortcuts reject missing modifiers, missing keys and unsupported combinations", delegate
            {
                foreach (string shortcut in new[] { null, "", "1", "Ctrl+1", "Ctrl+Shift+", "Ctrl+Shift", "Ctrl+Ctrl+1", "Win+Shift+1",
                    "Ctrl+Shift+Tab", "Ctrl+Shift+0", "Ctrl+Shift+10", "Ctrl+Shift++2" })
                {
                    int digit;
                    Check.False(GlobalHotkeyService.TryParse(shortcut, out digit), "reject " + shortcut);
                    Check.Equal(0, digit, "invalid shortcut has no key");
                }
                Check.Throws<ArgumentOutOfRangeException>(() => GlobalHotkeyService.Format(0), "out-of-range digit");
            });

            Test.Run("Next profile wraps around and handles missing or unknown active profiles", delegate
            {
                string[] profiles = { "Classic", "FPS", "Natural" };
                Check.Equal("FPS", GlobalHotkeyService.NextProfile(profiles, "classic"), "next, ignoring case");
                Check.Equal("Natural", GlobalHotkeyService.NextProfile(profiles, "FPS"), "advance");
                Check.Equal("Classic", GlobalHotkeyService.NextProfile(profiles, "Natural"), "wrap");
                Check.Equal("Classic", GlobalHotkeyService.NextProfile(profiles, "unknown"), "unknown starts at first");
                Check.Equal("Classic", GlobalHotkeyService.NextProfile(profiles, null), "no active starts at first");
                Check.Equal("FPS", GlobalHotkeyService.NextProfile(new[] { "FPS" }, "FPS"), "single profile");
                Check.Equal<string>(null, GlobalHotkeyService.NextProfile(new string[0], null), "empty list");
            });
        }
    }
}
