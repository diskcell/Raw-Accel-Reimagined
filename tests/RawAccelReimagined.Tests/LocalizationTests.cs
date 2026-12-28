using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class LocalizationTests
    {
        internal static void Run()
        {
            Test.Run("Language selection recognizes en and pt-BR and defaults to English", delegate
            {
                Check.Equal("en", Localization.NormalizeLanguage("en"), "English");
                Check.Equal("pt-BR", Localization.NormalizeLanguage("pt-BR"), "Brazilian Portuguese");
                foreach (string language in new[] { "fr", "pt", "PT-BR", "", null })
                    Check.Equal("en", Localization.NormalizeLanguage(language), "fallback for " + language);
            });

            Test.Run("Known English strings are translated to Portuguese", delegate
            {
                Check.Equal("Dispositivos conectados", Localization.Translate("Connected Devices", "pt-BR"), "direct translation");
                Check.Equal("  Dispositivos conectados", Localization.Translate("  Connected Devices", "pt-BR"), "leading whitespace");
                Check.Equal("Unknown label", Localization.Translate("Unknown label", "pt-BR"), "unknown text stays unchanged");
            });

            Test.Run("English strings stay unchanged in English and Portuguese labels can be restored", delegate
            {
                Check.Equal("Connected Devices", Localization.Translate("Connected Devices", "en"), "original English text");
                Check.Equal("Connected Devices", Localization.Translate("Connected Devices", "fr"), "fallback to English");
                Check.Equal("Connected Devices", Localization.Translate("Dispositivos conectados", "en"), "restore the original label");
            });

            Test.Run("Translation safely returns null, empty and whitespace strings", delegate
            {
                foreach (string language in new[] { "en", "pt-BR", null })
                {
                    Check.Equal<string>(null, Localization.Translate(null, language), "null text");
                    Check.Equal("", Localization.Translate("", language), "empty text");
                    Check.Equal(" \t ", Localization.Translate(" \t ", language), "whitespace text");
                }
            });

            Test.Run("Suffix translation preserves dynamic text in both directions", delegate
            {
                Check.Equal("Perfil FPS 42 - Dispositivos conectados",
                    Localization.Translate("Perfil FPS 42 - Connected Devices", "pt-BR"), "Portuguese suffix");
                Check.Equal("Perfil FPS 42 - Connected Devices",
                    Localization.Translate("Perfil FPS 42 - Dispositivos conectados", "en"), "English suffix");
            });

            Test.Run("Contextual help selects its language and preserves the missing-key messages", delegate
            {
                Check.True(Localization.GetHelpText("Connected Devices", "pt-BR").StartsWith("Lista"), "Portuguese help text");
                Check.True(Localization.GetHelpText("Connected Devices", "en").StartsWith("Lists"), "English help text");
                Check.Equal("Nenhuma explicação está disponível para esta função.",
                    Localization.GetHelpText("unknown", "pt-BR"), "Portuguese missing key");
                Check.Equal("No explanation is available for this function.",
                    Localization.GetHelpText(null, "unknown"), "English missing key");
            });
        }
    }
}
