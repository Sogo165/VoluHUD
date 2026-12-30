// Language resolution helpers (CLI override > VOLUHUD_LANG env > saved Language setting > Windows UI language).
using System;
using System.Globalization;

namespace VoluHUD
{
    public static class Localization
    {
        // Accepts "cs"/"en" (case-insensitive, with whitespace); returns null for anything else ("auto" included).
        public static string NormalizeLang(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string t = s.Trim().ToLowerInvariant();
            if (t == "cs" || t == "cz" || t == "czech") return "cs";
            if (t == "en" || t == "english") return "en";
            return null;
        }

        // Follow Windows display language (cs-CZ -> cs, everything else -> en).
        public static string AutoLang()
        {
            try { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "cs" ? "cs" : "en"; }
            catch { return "en"; }
        }

        public static string FromSavedSetting(string saved, string cliOverride, string envOverride)
        {
            string l = NormalizeLang(cliOverride);
            if (l != null) return l;
            l = NormalizeLang(envOverride);
            if (l != null) return l;
            l = SettingsStore.NormalizeLanguage(saved);
            if (l == "cs" || l == "en") return l;
            return AutoLang();
        }
    }
}
