// Uninstaller: per-user "Apps & features" registration (HKCU\...\Uninstall\VoluHUD, no admin needed),
// selective cleanup and safe self-deletion of the running executable via a detached hidden cmd helper.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace VoluHUD
{
    public static class Uninstaller
    {
        public const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\VoluHUD";

        public class RemovalResult
        {
            public bool Ok = true;
            public List<string> Errors = new List<string>();
            public string RenamedTo = "";
            public bool FileRemovalScheduled = false;
            public bool SettingsPurged = false;
        }

        static string ExeDir(string exePath)
        {
            try { return Path.GetDirectoryName(exePath) ?? ""; } catch { return ""; }
        }

        // Extracts the executable path from a command line like "\"C:\dir with spaces\VoluHUD.exe\" --uninstall".
        public static string ExePathFromCommand(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return null;
            cmd = cmd.Trim();
            if (cmd.StartsWith("\""))
            {
                int e = cmd.IndexOf('"', 1);
                if (e > 1) return cmd.Substring(1, e - 1);
                return null;
            }
            int sp = cmd.IndexOf(' ');
            return sp > 0 ? cmd.Substring(0, sp) : cmd;
        }

        public static bool Register(string exePath, out string error)
        {
            error = null;
            try
            {
                string exe = Path.GetFullPath(exePath);
                string dir = ExeDir(exe);
                string loc = dir.EndsWith("\\") ? dir : dir + "\\";
                long size = 0;
                try { FileInfo fi = new FileInfo(exe); if (fi.Exists) size = fi.Length; } catch { }
                int kb = (int)Math.Max(1, (size + 1023) / 1024);
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(KeyPath))
                {
                    if (k == null) { error = "cannot create uninstall registry key"; return false; }
                    k.SetValue("DisplayName", Program.AppName, RegistryValueKind.String);
                    k.SetValue("DisplayVersion", Program.Version, RegistryValueKind.String);
                    k.SetValue("Publisher", "VoluHUD", RegistryValueKind.String);
                    k.SetValue("InstallLocation", loc, RegistryValueKind.String);
                    k.SetValue("DisplayIcon", "\"" + exe + "\",0", RegistryValueKind.String);
                    k.SetValue("UninstallString", "\"" + exe + "\" --uninstall", RegistryValueKind.String);
                    k.SetValue("QuietUninstallString", "\"" + exe + "\" --uninstall --quiet --purge", RegistryValueKind.String);
                    k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture), RegistryValueKind.String);
                    k.SetValue("EstimatedSize", kb, RegistryValueKind.DWord);
                    k.SetValue("URLInfoAbout", UpdateChecker.RepoUrl, RegistryValueKind.String);
                    k.SetValue("URLUpdateInfo", UpdateChecker.RepoUrl + "/releases", RegistryValueKind.String);
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("Comments", "Media card and volume bar for Windows", RegistryValueKind.String);
                }
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static string RegisteredExePath()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    if (k == null) return null;
                    return ExePathFromCommand(Convert.ToString(k.GetValue("UninstallString")));
                }
            }
            catch { return null; }
        }

        // Called on app start: only refreshes an existing entry that already points to this exact executable
        // (so simply running a portable copy never "installs" it in Apps & features).
        public static void RefreshIfOwned(string exePath)
        {
            try
            {
                string reg = RegisteredExePath();
                if (reg == null) return;
                if (!InstanceControl.IsSamePath(reg, exePath)) return;
                string err;
                Register(exePath, out err);
            }
            catch { }
        }

        // Removes autostart (only when it points to this exe), the Apps & features entry (only when it points to
        // this exe), legacy 0.1/0.2 helper files, optional user settings and schedules the exe self-delete.
        public static RemovalResult Remove(string exePath, bool purgeSettings, bool scheduleSelfDelete)
        {
            RemovalResult r = new RemovalResult();
            string exe;
            try { exe = Path.GetFullPath(exePath); } catch { exe = exePath; }
            string dir = ExeDir(exe);

            // 1) autostart (HKCU Run) - only our own value; legacy 0.1/0.2 value is always removed
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Program.RunKeyPath, true))
                {
                    if (k != null)
                    {
                        try
                        {
                            object v = k.GetValue(Program.RunValueName);
                            if (v != null)
                            {
                                string p = ExePathFromCommand(Convert.ToString(v));
                                if (p != null && InstanceControl.IsSamePath(p, exe))
                                    k.DeleteValue(Program.RunValueName, false);
                            }
                        }
                        catch (Exception ex1) { r.Ok = false; r.Errors.Add("autostart: " + ex1.Message); }
                        try { k.DeleteValue(Program.LegacyRunValueName, false); } catch { }
                    }
                }
            }
            catch (Exception ex1) { r.Ok = false; r.Errors.Add("autostart: " + ex1.Message); }

            // 2) Apps & features entry - only when it points to this exe
            try
            {
                string reg = RegisteredExePath();
                if (reg != null && InstanceControl.IsSamePath(reg, exe))
                    Registry.CurrentUser.DeleteSubKeyTree(KeyPath, false);
            }
            catch (Exception ex1) { r.Ok = false; r.Errors.Add("uninstall entry: " + ex1.Message); }

            // 3) legacy 0.1/0.2 helper files (%LOCALAPPDATA%\VoluHUD\VoluHUD.ps1) - selective, never recursive
            Program.CleanupLegacyHelper();

            // 4) optional purge of our own settings (legacy Volume2MediaHelper data is never touched)
            if (purgeSettings)
            {
                r.SettingsPurged = true;
                try { Registry.CurrentUser.DeleteSubKeyTree(SettingsStore.RegKey, false); }
                catch (Exception ex1) { r.Ok = false; r.Errors.Add("settings registry: " + ex1.Message); }
                try
                {
                    if (Directory.Exists(SettingsStore.Dir)) Directory.Delete(SettingsStore.Dir, true);
                }
                catch (Exception ex1) { r.Ok = false; r.Errors.Add("settings folder: " + ex1.Message); }
            }

            // 5) exe removal: rename the running exe first (allowed on Windows), then a detached hidden cmd
            //    deletes the renamed file (or the original, if renaming was not possible) after this process exits.
            if (scheduleSelfDelete)
            {
                string toDelete = exe;
                string del = exe + ".del";
                if (File.Exists(exe))
                {
                    try
                    {
                        try { File.SetAttributes(exe, FileAttributes.Normal); } catch { }
                        if (File.Exists(del)) { try { File.Delete(del); } catch { } }
                        File.Move(exe, del);
                        toDelete = del;
                        r.RenamedTo = del;
                    }
                    catch (Exception exMove)
                    {
                        toDelete = exe;
                        // rename impossible: if the folder is writable, deletion after exit will most likely work
                        string probe = Path.Combine(dir, ".voluhud-write-test-" + Process.GetCurrentProcess().Id);
                        bool writable = false;
                        try { File.WriteAllText(probe, "x"); File.Delete(probe); writable = true; } catch { }
                        if (!writable)
                        {
                            r.Ok = false;
                            r.Errors.Add("program file could not be removed (folder is not writable): " + exMove.Message);
                        }
                    }
                }
                try
                {
                    string bat = WriteDeleteScript();
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe");
                    psi.Arguments = "/c \"\"" + bat + "\"\"";
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    psi.WorkingDirectory = Path.GetTempPath();
                    psi.EnvironmentVariables["VOLUHUD_DEL_TARGET"] = toDelete;
                    psi.EnvironmentVariables["VOLUHUD_DEL_DIR"] = dir;
                    Process.Start(psi);
                    r.FileRemovalScheduled = true;
                }
                catch (Exception ex1)
                {
                    r.Ok = false;
                    r.Errors.Add("file removal: " + ex1.Message);
                    // undo the rename so the program stays where it was
                    if (r.RenamedTo.Length > 0)
                    {
                        try { File.Move(r.RenamedTo, exe); r.RenamedTo = ""; } catch { }
                    }
                }
            }
            return r;
        }

        static string WriteDeleteScript()
        {
            string bat = Path.Combine(Path.GetTempPath(), "voluhud-uninstall-" + Process.GetCurrentProcess().Id + ".cmd");
            StringBuilder sb = new StringBuilder();
            sb.Append("@echo off\r\n");
            sb.Append("set \"T=%VOLUHUD_DEL_TARGET%\"\r\n");
            sb.Append("set \"D=%VOLUHUD_DEL_DIR%\"\r\n");
            sb.Append("for /L %%i in (1,1,20) do (\r\n");
            sb.Append("  if exist \"%T%\" (\r\n");
            sb.Append("    del /f /q \"%T%\" >nul 2>&1\r\n");
            sb.Append("    if exist \"%T%\" ping -n 2 127.0.0.1 >nul\r\n");
            sb.Append("  )\r\n");
            sb.Append(")\r\n");
            sb.Append("if exist \"%T%\" exit /b 1\r\n");
            sb.Append("if exist \"%D%\" rmdir \"%D%\" >nul 2>&1\r\n");
            sb.Append("del /f /q \"%~f0\" >nul 2>&1\r\n");
            File.WriteAllText(bat, sb.ToString(), Encoding.ASCII);
            return bat;
        }
    }
}
