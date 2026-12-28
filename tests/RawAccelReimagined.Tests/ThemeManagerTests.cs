using System.Windows.Media;
using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class ThemeManagerTests
    {
        internal static void Run()
        {
            Test.Run("All five themes have their expected names and 15 opaque colors", delegate
            {
                CheckPalette("dark-blue", "Dark Blue");
                CheckPalette("dark", "Dark");
                CheckPalette("light", "Light");
                CheckPalette("midnight", "Midnight Purple");
                CheckPalette("emerald", "Emerald");
            });

            Test.Run("Unknown, empty and null keys fall back to Dark Blue", delegate
            {
                ThemePalette expected = ThemeManager.GetPalette("dark-blue");
                foreach (string key in new[] { "unknown", "", null })
                {
                    Check.False(ThemeManager.IsKnownTheme(key), "unrecognized key");
                    Check.Equal("dark-blue", ThemeManager.ResolveThemeKey(key), "fallback key");
                    Check.Equal(expected, ThemeManager.GetPalette(key), "fallback palette");
                }
                Check.True(ThemeManager.IsKnownTheme("LIGHT"), "case-insensitive lookup");
                Check.Equal("LIGHT", ThemeManager.ResolveThemeKey("LIGHT"), "known key keeps its spelling");
                Check.Equal("Light", ThemeManager.GetPalette("LIGHT").DisplayName, "case-insensitive palette");
            });

            Test.Run("Theme roles prefer the active palette, then original aliases, then other palettes", delegate
            {
                Check.Equal("Chrome", ThemeManager.ResolveThemeRole("light", Colors.White), "active palette takes precedence");
                Check.Equal("Text", ThemeManager.ResolveThemeRole("dark", Colors.White), "original alias takes precedence over other palettes");
                Check.Equal("Accent", ThemeManager.ResolveThemeRole("dark", Color.FromRgb(0x27, 0xC9, 0x8B)), "other palette color");
                Check.Equal("Accent", ThemeManager.ResolveThemeRole("dark-blue", Color.FromArgb(0x80, 0x15, 0x94, 0xFB)), "alpha does not affect role lookup");
                Check.Equal<string>(null, ThemeManager.ResolveThemeRole("light", Colors.Red), "unmapped color");
                Check.Equal(Colors.Transparent, ThemeManager.GetColor("light", "unknown"), "unmapped role");
            });
        }

        private static void CheckPalette(string key, string name)
        {
            string[] roles =
            {
                "Background", "Chrome", "Surface", "Card", "Control", "Chart", "Border", "Grid",
                "Text", "Subtext", "Muted", "Accent", "AccentHover", "AccentSoft", "Hover"
            };
            Check.True(ThemeManager.IsKnownTheme(key), key + " exists");
            ThemePalette palette = ThemeManager.GetPalette(key);
            Check.Equal(name, palette.DisplayName, key + " display name");
            Check.Equal(roles.Length, palette.Colors.Count, key + " color count");
            foreach (string role in roles)
            {
                Color color;
                Check.True(palette.Colors.TryGetValue(role, out color), key + " has " + role);
                Check.Equal((byte)255, color.A, key + " " + role + " has an opaque color");
            }
        }
    }
}
