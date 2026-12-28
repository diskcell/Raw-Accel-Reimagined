using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;

namespace RawAccelModern
{
    internal sealed class ThemePalette
    {
        internal readonly string DisplayName;
        internal readonly IReadOnlyDictionary<string, Color> Colors;

        internal ThemePalette(string displayName, Dictionary<string, Color> colors)
        {
            DisplayName = displayName;
            Colors = new ReadOnlyDictionary<string, Color>(colors);
        }
    }

    internal static class ThemeManager
    {
        internal const string DefaultThemeKey = "dark-blue";

        private static readonly Dictionary<string, ThemePalette> Palettes = CreateThemePalettes();
        private static readonly Dictionary<string, string> OriginalThemeRoles = CreateOriginalThemeRoles();

        internal static bool IsKnownTheme(string themeKey)
        {
            return themeKey != null && Palettes.ContainsKey(themeKey);
        }

        internal static string ResolveThemeKey(string themeKey)
        {
            return IsKnownTheme(themeKey) ? themeKey : DefaultThemeKey;
        }

        internal static ThemePalette GetPalette(string themeKey)
        {
            return Palettes[ResolveThemeKey(themeKey)];
        }

        internal static Color GetColor(string themeKey, string role)
        {
            Color color;
            return GetPalette(themeKey).Colors.TryGetValue(role, out color) ? color : Colors.Transparent;
        }

        internal static string ResolveThemeRole(string themeKey, Color color)
        {
            ThemePalette active;
            if (themeKey != null && Palettes.TryGetValue(themeKey, out active))
            {
                foreach (KeyValuePair<string, Color> entry in active.Colors)
                    if (entry.Value.R == color.R && entry.Value.G == color.G && entry.Value.B == color.B) return entry.Key;
            }
            string role;
            if (OriginalThemeRoles.TryGetValue(NormalizeColor(color), out role)) return role;
            foreach (ThemePalette palette in Palettes.Values)
                foreach (KeyValuePair<string, Color> entry in palette.Colors)
                    if (entry.Value.R == color.R && entry.Value.G == color.G && entry.Value.B == color.B) return entry.Key;
            return null;
        }

        private static ThemePalette CreatePalette(string name, string background, string chrome, string surface,
            string card, string control, string chart, string border, string grid, string text, string subtext,
            string muted, string accent, string accentHover, string accentSoft, string hover)
        {
            Dictionary<string, Color> colors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
            colors["Background"] = ParseColor(background);
            colors["Chrome"] = ParseColor(chrome);
            colors["Surface"] = ParseColor(surface);
            colors["Card"] = ParseColor(card);
            colors["Control"] = ParseColor(control);
            colors["Chart"] = ParseColor(chart);
            colors["Border"] = ParseColor(border);
            colors["Grid"] = ParseColor(grid);
            colors["Text"] = ParseColor(text);
            colors["Subtext"] = ParseColor(subtext);
            colors["Muted"] = ParseColor(muted);
            colors["Accent"] = ParseColor(accent);
            colors["AccentHover"] = ParseColor(accentHover);
            colors["AccentSoft"] = ParseColor(accentSoft);
            colors["Hover"] = ParseColor(hover);
            return new ThemePalette(name, colors);
        }

        private static Dictionary<string, ThemePalette> CreateThemePalettes()
        {
            Dictionary<string, ThemePalette> palettes = new Dictionary<string, ThemePalette>(StringComparer.OrdinalIgnoreCase);
            palettes[DefaultThemeKey] = CreatePalette("Dark Blue", "#07111F", "#081321", "#0B1627", "#0E1A2C", "#111D31", "#0D182A", "#22334D", "#253752", "#E7EDF6", "#CBD5E5", "#93A2B8", "#1594FB", "#1DA2FF", "#112844", "#17304E");
            palettes["dark"] = CreatePalette("Dark", "#0F1013", "#121318", "#15171B", "#191B20", "#22252B", "#14161A", "#30333A", "#343842", "#F0F2F5", "#C8CDD6", "#8E96A4", "#8D9AAF", "#AAB5C8", "#272B33", "#30343C");
            palettes["light"] = CreatePalette("Light", "#E9EEF5", "#FFFFFF", "#F3F6FA", "#FFFFFF", "#E8EDF4", "#F7F9FC", "#CAD3DF", "#D6DEE8", "#172033", "#35435A", "#66758A", "#1976D2", "#2196F3", "#D8EAFB", "#DCE8F7");
            palettes["midnight"] = CreatePalette("Midnight Purple", "#0C0915", "#100C1B", "#130E20", "#171126", "#211831", "#151022", "#35294D", "#3D3057", "#F0EAFB", "#D4C8E8", "#9A8CAD", "#9B7BFF", "#B49CFF", "#2D2047", "#332652");
            palettes["emerald"] = CreatePalette("Emerald", "#071511", "#091B16", "#0A1D17", "#0C211A", "#112B23", "#0D241D", "#214A3D", "#285649", "#E8F5F0", "#C7DED6", "#88A89D", "#27C98B", "#45DDA2", "#123D30", "#164737");
            return palettes;
        }

        private static Dictionary<string, string> CreateOriginalThemeRoles()
        {
            Dictionary<string, string> roles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            AddThemeAliases(roles, "Background", "#07111F");
            AddThemeAliases(roles, "Chrome", "#081321");
            AddThemeAliases(roles, "Surface", "#0B1627");
            AddThemeAliases(roles, "Card", "#0E1A2C", "#101D31", "#0B1728", "#0C1728");
            AddThemeAliases(roles, "Control", "#111D31");
            AddThemeAliases(roles, "Chart", "#0D182A");
            AddThemeAliases(roles, "Border", "#22334D", "#26364E", "#293A55", "#263A58", "#20334F", "#263751", "#31547B", "#6B4933");
            AddThemeAliases(roles, "Grid", "#253752", "#1B2B42", "#263852");
            AddThemeAliases(roles, "Text", "#E7EDF6", "#F5F8FC", "#DDE7F5", "#DCE6F4", "#DDE6F4", "#FFFFFF");
            AddThemeAliases(roles, "Subtext", "#CBD5E5", "#B9C6D8", "#AAB7CA", "#A8B4C7");
            AddThemeAliases(roles, "Muted", "#94A2B8", "#93A2B8", "#8FA0B8", "#8391A7", "#8291A8", "#718198", "#7C8CA3", "#8F9CB0");
            AddThemeAliases(roles, "Accent", "#1594FB", "#0B8FF5");
            AddThemeAliases(roles, "AccentHover", "#1DA2FF", "#9DCFFF", "#174C78");
            AddThemeAliases(roles, "AccentSoft", "#112844", "#12538A", "#173B60");
            AddThemeAliases(roles, "Hover", "#17304E");
            return roles;
        }

        private static void AddThemeAliases(Dictionary<string, string> roles, string role, params string[] colors)
        {
            foreach (string color in colors) roles[NormalizeColor(ParseColor(color))] = role;
        }

        private static Color ParseColor(string value)
        {
            return (Color)ColorConverter.ConvertFromString(value);
        }

        private static string NormalizeColor(Color color)
        {
            return color.R.ToString("X2", CultureInfo.InvariantCulture) + color.G.ToString("X2", CultureInfo.InvariantCulture) + color.B.ToString("X2", CultureInfo.InvariantCulture);
        }
    }
}
