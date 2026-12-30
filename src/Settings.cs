// Settings storage for VoluHUD: %APPDATA%\VoluHUD\settings.ini + HKCU\Software\VoluHUD mirror,
// with read-only fallback to the legacy Volume2MediaHelper locations (first start after upgrade).
using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace VoluHUD
{
    public class AppSettings
    {
        public double Scale = 1.0;
        public string Position = "bottom-center";
        public int Step = 2;
        public string Curve = "windows";
        public bool UpdateCheck = true;
        public bool Glass = true; // frosted glass effect (false = plain translucent surface)
        public string Language = "auto"; // auto = follow Windows, cs = Czech, en = English

        public void Normalize()
        {
            if (Scale < 0.8 || Scale > 1.6 || double.IsNaN(Scale)) Scale = 1.0;
            string p = SettingsStore.NormalizePosition(Position);
            Position = p != null ? p : "bottom-center";
            if (!SettingsStore.IsValidStep(Step)) Step = 2;
            string c = SettingsStore.NormalizeCurve(Curve);
            Curve = c != null ? c : "windows";
            string l = SettingsStore.NormalizeLanguage(Language);
            Language = l != null ? l : "auto";
        }
    }

    public static class SettingsStore
    {
        public const string RegKey = @"Software\VoluHUD";
        public const string LegacyRegKey = @"Software\Volume2MediaHelper";
        static readonly string[] Positions = { "top-left", "top-right", "bottom-right", "bottom-left", "bottom-center", "top-center" };
        static readonly int[] Steps = { 1, 2, 5, 10 };
        static readonly string[] Curves = { "windows", "db" };
        static readonly string[] Languages = { "auto", "cs", "en" };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoluHUD"); }
        }
        public static string SettingsFile
        {
            get { return Path.Combine(Dir, "settings.ini"); }
        }
        static string LegacyFile
        {
            get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Volume2MediaHelper"), "settings.ini"); }
        }

        public static string NormalizePosition(string k)
        {
            if (string.IsNullOrEmpty(k)) return null;
            string t = k.Trim().ToLowerInvariant();
            for (int i = 0; i < Positions.Length; i++) if (Positions[i] == t) return t;
            return null;
        }
        public static string NormalizeCurve(string k)
        {
            if (string.IsNullOrEmpty(k)) return null;
            string t = k.Trim().ToLowerInvariant();
            for (int i = 0; i < Curves.Length; i++) if (Curves[i] == t) return t;
            return null;
        }
        public static string NormalizeLanguage(string k)
        {
            if (string.IsNullOrEmpty(k)) return null;
            string t = k.Trim().ToLowerInvariant();
            for (int i = 0; i < Languages.Length; i++) if (Languages[i] == t) return t;
            return null;
        }
        public static bool IsValidStep(int pct)
        {
            for (int i = 0; i < Steps.Length; i++) if (Steps[i] == pct) return true;
            return false;
        }
        // Tolerant decimal parsing: accepts "1.20", "1,20" (Czech locale), surrounding spaces, and
        // old integer-percent values like 120 in the registry.
        static bool TryParseScale(string s, out double v)
        {
            v = 0;
            if (string.IsNullOrEmpty(s)) return false;
            string t = s.Trim().Replace(',', '.');
            if (!double.TryParse(t, NumberStyles.Float, Inv, out v)) return false;
            if (v > 1.6 && v <= 160.0) v = v / 100.0;
            return v >= 0.8 && v <= 1.6;
        }
        static bool? ParseOnOff(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            switch (s.Trim().ToLowerInvariant())
            {
                case "on": case "true": case "1": case "yes": return true;
                case "off": case "false": case "0": case "no": return false;
                default: return null;
            }
        }

        class Partial
        {
            public double? Scale;
            public string Position;
            public int? Step;
            public string Curve;
            public bool? UpdateCheck;
            public bool? Glass;
            public string Language;
            public int Count
            {
                get
                {
                    int c = 0;
                    if (Scale.HasValue) c++;
                    if (Position != null) c++;
                    if (Step.HasValue) c++;
                    if (Curve != null) c++;
                    if (UpdateCheck.HasValue) c++;
                    if (Glass.HasValue) c++;
                    if (Language != null) c++;
                    return c;
                }
            }
            public void MergeMissingFrom(Partial o)
            {
                if (!Scale.HasValue && o.Scale.HasValue) Scale = o.Scale;
                if (Position == null && o.Position != null) Position = o.Position;
                if (!Step.HasValue && o.Step.HasValue) Step = o.Step;
                if (Curve == null && o.Curve != null) Curve = o.Curve;
                if (!UpdateCheck.HasValue && o.UpdateCheck.HasValue) UpdateCheck = o.UpdateCheck;
                if (!Glass.HasValue && o.Glass.HasValue) Glass = o.Glass;
                if (Language == null && o.Language != null) Language = o.Language;
            }
        }

        static Partial ReadFile(string path)
        {
            Partial res = new Partial();
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return res;
                foreach (string line in File.ReadAllLines(path))
                {
                    Match m;
                    m = Regex.Match(line, @"^\s*Scale\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        double v;
                        if (TryParseScale(m.Groups[1].Value, out v)) res.Scale = v;
                        continue;
                    }
                    m = Regex.Match(line, @"^\s*Position\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase);
                    if (m.Success) { string pk = NormalizePosition(m.Groups[1].Value); if (pk != null) res.Position = pk; continue; }
                    m = Regex.Match(line, @"^\s*Step\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        int sv;
                        if (int.TryParse(m.Groups[1].Value, NumberStyles.Integer, Inv, out sv) && IsValidStep(sv)) res.Step = sv;
                        continue;
                    }
                    m = Regex.Match(line, @"^\s*Curve\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase);
                    if (m.Success) { string ck = NormalizeCurve(m.Groups[1].Value); if (ck != null) res.Curve = ck; continue; }
                    m = Regex.Match(line, @"^\s*UpdateCheck\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase);
                    if (m.Success) { bool? b = ParseOnOff(m.Groups[1].Value); if (b.HasValue) res.UpdateCheck = b.Value; continue; }
                    m = Regex.Match(line, @"^\s*Glass\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase);
                    if (m.Success) { bool? b = ParseOnOff(m.Groups[1].Value); if (b.HasValue) res.Glass = b.Value; continue; }
                    m = Regex.Match(line, @"^\s*Language\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase);
                    if (m.Success) { string lk = NormalizeLanguage(m.Groups[1].Value); if (lk != null) res.Language = lk; continue; }
                }
            }
            catch { }
            return res;
        }

        static Partial ReadRegistry(string name)
        {
            Partial res = new Partial();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(name))
                {
                    if (k == null) return res;
                    object raw = k.GetValue("Scale");
                    if (raw != null)
                    {
                        double v;
                        if (TryParseScale(Convert.ToString(raw, Inv), out v)) res.Scale = v;
                    }
                    object rawP = k.GetValue("Position");
                    if (rawP != null) { string pk = NormalizePosition(Convert.ToString(rawP, Inv)); if (pk != null) res.Position = pk; }
                    object rawS = k.GetValue("Step");
                    if (rawS != null)
                    {
                        int sv;
                        if (int.TryParse(Convert.ToString(rawS, Inv), NumberStyles.Integer, Inv, out sv) && IsValidStep(sv)) res.Step = sv;
                    }
                    object rawC = k.GetValue("Curve");
                    if (rawC != null) { string ck = NormalizeCurve(Convert.ToString(rawC, Inv)); if (ck != null) res.Curve = ck; }
                    object rawU = k.GetValue("UpdateCheck");
                    if (rawU != null) { bool? b = ParseOnOff(Convert.ToString(rawU, Inv)); if (b.HasValue) res.UpdateCheck = b.Value; }
                    object rawG = k.GetValue("Glass");
                    if (rawG != null) { bool? b = ParseOnOff(Convert.ToString(rawG, Inv)); if (b.HasValue) res.Glass = b.Value; }
                    object rawL = k.GetValue("Language");
                    if (rawL != null) { string lk = NormalizeLanguage(Convert.ToString(rawL, Inv)); if (lk != null) res.Language = lk; }
                }
            }
            catch { }
            return res;
        }

        // True when both stores already hold a complete, valid set of values (so startup does not need to rewrite them).
        public static bool IsComplete()
        {
            return ReadFile(SettingsFile).Count == 7 && ReadRegistry(RegKey).Count == 7;
        }

        public static AppSettings Load()
        {
            Partial file = ReadFile(SettingsFile);
            Partial reg = ReadRegistry(RegKey);
            // legacy Volume2MediaHelper file is only a fallback when neither new settings file nor new registry exists
            if (!File.Exists(SettingsFile) && reg.Count == 0) file.MergeMissingFrom(ReadFile(LegacyFile));
            if (reg.Count == 0) reg = ReadRegistry(LegacyRegKey);
            AppSettings s = new AppSettings();
            s.Scale = file.Scale ?? reg.Scale ?? 1.0;
            s.Position = file.Position ?? reg.Position ?? "bottom-center";
            s.Step = file.Step ?? reg.Step ?? 2;
            s.Curve = file.Curve ?? reg.Curve ?? "windows";
            s.UpdateCheck = file.UpdateCheck ?? reg.UpdateCheck ?? true;
            s.Glass = file.Glass ?? reg.Glass ?? true;
            s.Language = file.Language ?? reg.Language ?? "auto";
            s.Normalize();
            return s;
        }

        // Saves to both stores; returns true only when both the INI file and the registry mirror were updated.
        // error describes the first failure (null on success).
        public static bool Save(double scale, string position, int step, string curve, bool updateCheck, bool glass, string language)
        {
            string err;
            return Save(scale, position, step, curve, updateCheck, glass, language, out err);
        }

        public static bool Save(double scale, string position, int step, string curve, bool updateCheck, bool glass, string language, out string error)
        {
            error = null;
            string str = scale.ToString("F2", Inv);
            string pos = position ?? "bottom-center";
            string stepStr = step.ToString(Inv);
            string curveStr = curve ?? "windows";
            string chkStr = updateCheck ? "on" : "off";
            string glassStr = glass ? "on" : "off";
            string langStr = NormalizeLanguage(language) ?? "auto";
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = SettingsFile + ".tmp";
                File.WriteAllText(tmp, "Scale=" + str + "\r\nPosition=" + pos + "\r\nStep=" + stepStr + "\r\nCurve=" + curveStr + "\r\nUpdateCheck=" + chkStr + "\r\nGlass=" + glassStr + "\r\nLanguage=" + langStr + "\r\n", new UTF8Encoding(false));
                if (File.Exists(SettingsFile))
                {
                    // atomic replace: no window where settings.ini does not exist
                    try { File.Replace(tmp, SettingsFile, null); }
                    catch
                    {
                        File.Copy(tmp, SettingsFile, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else File.Move(tmp, SettingsFile);
            }
            catch (Exception ex) { if (error == null) error = "settings file: " + ex.Message; }
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RegKey))
                {
                    if (k == null) { if (error == null) error = "settings registry: cannot open key"; }
                    else
                    {
                        k.SetValue("Scale", str, RegistryValueKind.String);
                        k.SetValue("Position", pos, RegistryValueKind.String);
                        k.SetValue("Step", stepStr, RegistryValueKind.String);
                        k.SetValue("Curve", curveStr, RegistryValueKind.String);
                        k.SetValue("UpdateCheck", chkStr, RegistryValueKind.String);
                        k.SetValue("Glass", glassStr, RegistryValueKind.String);
                        k.SetValue("Language", langStr, RegistryValueKind.String);
                    }
                }
            }
            catch (Exception ex) { if (error == null) error = "settings registry: " + ex.Message; }
            return error == null;
        }
    }
}
