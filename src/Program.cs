// VoluHUD 3.x - single native .NET Framework executable (media card + volume bar + settings/about/uninstaller for Windows 10/11).
// No PowerShell child process, no embedded/extracted script: the whole app runs in this one process.
// Command line: --install / --uninstall [--quiet] [--purge] / --stop / --settings / --about / --version / --help; -Lang cs|en; -LogFile <path>.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("VoluHUD")]
[assembly: AssemblyDescription("Media card and volume bar for Windows")]
[assembly: AssemblyProduct("VoluHUD")]
[assembly: AssemblyCompany("VoluHUD")]
[assembly: AssemblyCopyright("Copyright (c) 2026 VoluHUD contributors")]
[assembly: AssemblyVersion(VoluHUD.Program.Version + ".0")]
[assembly: AssemblyFileVersion(VoluHUD.Program.Version + ".0")]
[assembly: ComVisible(false)]

namespace VoluHUD
{
    public static class Autostart
    {
        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Program.RunKeyPath))
                {
                    if (k == null) return false;
                    object v = k.GetValue(Program.RunValueName);
                    if (v == null) return false;
                    string s = Convert.ToString(v).Trim().Trim('"');
                    // the entry only counts when it starts this executable (a moved exe shows "off" until re-enabled)
                    return s.Length > 0 && string.Equals(s, Program.ExePath, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        // Adds/removes the HKCU Run entry ("<exe path>"). No admin rights needed, no scheduled task.
        public static bool SetEnabled(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Program.RunKeyPath))
                {
                    if (k == null) return false;
                    if (on)
                    {
                        k.SetValue(Program.RunValueName, "\"" + Program.ExePath + "\"", RegistryValueKind.String);
                        try { k.DeleteValue(Program.LegacyRunValueName, false); } catch { }
                    }
                    else
                    {
                        k.DeleteValue(Program.RunValueName, false); // throws when it cannot be removed -> SetEnabled returns false
                    }
                }
                return true;
            }
            catch { return false; }
        }
    }

    static class Program
    {
        public const string AppName = "VoluHUD";
        public const string Version = "0.6.0";
        public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string RunValueName = "VoluHUD";
        public const string LegacyRunValueName = "Volume2MediaOsdHelper";
        const string MutexName = @"Local\VoluHUD";

        [DllImport("kernel32.dll")] static extern bool AttachConsole(int dwProcessId);

        public static string ExePath
        {
            get
            {
                try
                {
                    string loc = Assembly.GetExecutingAssembly().Location;
                    if (!string.IsNullOrEmpty(loc)) return Path.GetFullPath(loc);
                }
                catch { }
                try { return Process.GetCurrentProcess().MainModule.FileName; } catch { return AppName + ".exe"; }
            }
        }

        static void Say(string s)
        {
            try { Console.WriteLine(s); } catch { }
        }
        static void SayErr(string s)
        {
            try { Console.Error.WriteLine(s); } catch { }
        }

        class Options
        {
            public string Mode = ""; // "" (run app) | help | version | install | uninstall | stop | settings | about
            public bool Quiet = false, Purge = false;
            public string Lang = "", LogFile = "";
            public string Error = null;
        }

        static void SetMode(Options o, string mode, string token)
        {
            if (o.Error != null) return;
            if (o.Mode.Length > 0 && o.Mode != mode)
            {
                o.Error = "Conflicting options (" + token + ")";
                return;
            }
            o.Mode = mode;
        }

        static Options ParseArgs(string[] args)
        {
            Options o = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                string al = a.ToLowerInvariant();
                if (al == "--help" || al == "-h" || al == "/?" || al == "-?") SetMode(o, "help", a);
                else if (al == "--version" || al == "-v") SetMode(o, "version", a);
                else if (al == "--install") SetMode(o, "install", a);
                else if (al == "--uninstall") SetMode(o, "uninstall", a);
                else if (al == "--stop") SetMode(o, "stop", a);
                else if (al == "--settings") SetMode(o, "settings", a);
                else if (al == "--about") SetMode(o, "about", a);
                else if (al == "--quiet" || al == "--silent" || al == "/s" || al == "-s") o.Quiet = true;
                else if (al == "--purge") o.Purge = true;
                else if (al == "-lang" || al == "--lang" || al == "/lang")
                {
                    if (i + 1 >= args.Length) { if (o.Error == null) o.Error = "Missing value for " + a; break; }
                    o.Lang = args[++i] ?? "";
                }
                else if (al == "-logfile" || al == "--logfile" || al == "/logfile")
                {
                    if (i + 1 >= args.Length) { if (o.Error == null) o.Error = "Missing value for " + a; break; }
                    o.LogFile = args[++i] ?? "";
                }
                else { if (o.Error == null) o.Error = "Unknown option: " + a; }
            }
            if (o.Error == null && (o.Quiet || o.Purge) && o.Mode != "uninstall")
                o.Error = "--quiet and --purge can only be used with --uninstall";
            if (o.Error == null && o.Lang.Length > 0 && o.Lang.Trim().ToLowerInvariant() != "auto" && Localization.NormalizeLang(o.Lang) == null)
                o.Error = "Invalid language: " + o.Lang + " (use cs or en)";
            if (o.Error == null)
            {
                if (Localization.NormalizeLang(o.Lang) != null) o.Lang = Localization.NormalizeLang(o.Lang);
                else if (o.Lang.Trim().ToLowerInvariant() == "auto") o.Lang = "";
            }
            return o;
        }

        // MTA: WinRT IAsyncOperation completions must not depend on an STA message pump; WinRt.Await polls
        // Status on the calling thread, so the app thread has to be MTA (WinForms UI itself works in MTA).
        [MTAThread]
        static int Main(string[] args)
        {
            Options o = ParseArgs(args);
            if (o.Error != null)
            {
                AttachConsole(-1);
                SayErr("VoluHUD: " + o.Error);
                SayErr("Run \"VoluHUD.exe --help\" for usage.");
                return 1;
            }
            if (o.Mode == "help") { AttachConsole(-1); PrintHelp(); return 0; }
            if (o.Mode == "version") { AttachConsole(-1); Say(AppName + " " + Version); return 0; }
            if (o.Mode == "install") { AttachConsole(-1); return Install(); }
            if (o.Mode == "uninstall") { AttachConsole(-1); return Uninstall(o.Quiet, o.Purge, o.Lang); }
            if (o.Mode == "stop") { AttachConsole(-1); return StopCommand(); }
            return RunApp(o);
        }

        static void PrintHelp()
        {
            Say(AppName + " " + Version + " - media card + volume bar for Windows");
            Say("");
            Say("Usage:");
            Say("  VoluHUD.exe                 start (single instance, stays in the notification area)");
            Say("  VoluHUD.exe --install       add to autostart, register uninstaller, start now");
            Say("  VoluHUD.exe --uninstall     show uninstall confirmation, then stop and remove VoluHUD");
            Say("      --quiet, /S             no confirmation dialog (keeps settings unless --purge)");
            Say("      --purge                 also delete settings (%APPDATA%\\VoluHUD and HKCU\\Software\\VoluHUD)");
            Say("  VoluHUD.exe --stop          stop the running instance");
            Say("  VoluHUD.exe --settings      open Settings (in the running instance, or start with it)");
            Say("  VoluHUD.exe --about         open About (in the running instance, or start with it)");
            Say("  VoluHUD.exe --version       print version");
            Say("  VoluHUD.exe -Lang cs|en     force UI language for this run (default: saved Language setting, else Windows)");
            Say("  VoluHUD.exe -LogFile path   write a diagnostic log (optional)");
            Say("");
            Say("--uninstall exit codes: 0 = uninstalled, 1 = error, 2 = canceled");
        }

        static int Install()
        {
            try
            {
                string exe = ExePath;
                bool stopped = InstanceControl.StopRunning(null, true);
                if (!stopped) throw new Exception("cannot stop the running VoluHUD instance");
                string err;
                if (!Autostart.SetEnabled(true)) throw new Exception("cannot write autostart entry");
                if (!Uninstaller.Register(exe, out err)) throw new Exception(err ?? "cannot register uninstaller entry");
                CleanupLegacyHelper();
                // ShellExecute = detached, so running "VoluHUD.exe --install" from a terminal returns immediately.
                ProcessStartInfo psi = new ProcessStartInfo(exe, "");
                psi.UseShellExecute = true;
                try { psi.WorkingDirectory = Path.GetDirectoryName(exe); } catch { }
                Process.Start(psi);
                Say("VoluHUD installed: autostart enabled, registered in Apps & features, started.");
                return 0;
            }
            catch (Exception ex)
            {
                Say("Install failed: " + ex.Message);
                return 1;
            }
        }

        static int Uninstall(bool quiet, bool purge, string langArg)
        {
            string exe = ExePath;
            bool deleteSettings = purge;
            if (!quiet)
            {
                // the uninstaller runs without the main app, so be DPI aware here too (crisp dialog, correct placement)
                try { CardNative.SetProcessDPIAware(); } catch { }
                AppSettings saved = SettingsStore.Load();
                string lang = Localization.FromSavedSetting(saved.Language, langArg, Environment.GetEnvironmentVariable("VOLUHUD_LANG"));
                UninstallForm.ApplyLanguage(lang);
                UninstallForm form = new UninstallForm();
                form.PrepareForShow(purge);
                form.CenterOnScreen(Cursor.Position);
                bool? choice = null;
                form.OnCancel = delegate { choice = false; form.Close(); };
                form.OnConfirm = delegate(bool del) { choice = true; deleteSettings = del; form.Close(); };
                form.Shown += delegate { InstanceControl.ForceForeground(form); };
                Application.Run(form);
                try { form.Dispose(); } catch { }
                if (choice != true)
                {
                    if (!quiet) Say("Uninstall canceled.");
                    return 2;
                }
            }
            else deleteSettings = purge;

            bool stopped = InstanceControl.StopRunning(exe, true);
            if (!stopped)
            {
                SayErr("Uninstall failed: could not stop the running VoluHUD instance.");
                return 1;
            }
            Uninstaller.RemovalResult r = Uninstaller.Remove(exe, deleteSettings, true);
            if (!r.Ok)
            {
                foreach (string e in r.Errors) SayErr("Uninstall error: " + e);
                if (!quiet) Say("Uninstall failed.");
                return 1;
            }
            if (!quiet)
            {
                if (deleteSettings) Say("VoluHUD was uninstalled and its settings were deleted.");
                else Say("VoluHUD was uninstalled. Settings in %APPDATA%\\VoluHUD were kept.");
                Say("The program file is being removed.");
            }
            return 0;
        }

        static int StopCommand()
        {
            bool ok = InstanceControl.StopRunning(null, true);
            Say(ok ? "VoluHUD stopped." : "VoluHUD: some processes could not be stopped.");
            return ok ? 0 : 1;
        }

        // 0.1/0.2 extracted a helper script to %LOCALAPPDATA%\VoluHUD\VoluHUD.ps1; 0.3+ no longer needs it.
        // Selective cleanup only: never deletes the folder recursively and never touches legacy Volume2MediaHelper data.
        public static void CleanupLegacyHelper()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
                foreach (string n in new string[] { "VoluHUD.ps1", "VoluHUD.ps1.tmp" })
                {
                    string f = Path.Combine(dir, n);
                    if (File.Exists(f)) File.Delete(f);
                }
                if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
            }
            catch { }
        }

        static void LogError(string kind, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(SettingsStore.Dir);
                File.AppendAllText(Path.Combine(SettingsStore.Dir, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + kind + "] " + (ex != null ? ex.ToString() : "unknown error") + "\r\n",
                    new UTF8Encoding(false));
            }
            catch { }
        }

        static void InstallCrashLog()
        {
            try
            {
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { LogError("ui", e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { LogError("domain", e.ExceptionObject as Exception); };
            }
            catch { }
        }

        static int RunApp(Options o)
        {
            string mutexName = MutexName;
            using (Mutex mtx = new Mutex(false, mutexName))
            {
                bool got = false;
                try { got = mtx.WaitOne(2500); } // short grace period while a just-stopped instance is exiting
                catch (AbandonedMutexException) { got = true; }
                if (!got)
                {
                    // already running: forward window commands to the running instance via named events
                    if (o.Mode == "settings") { InstanceControl.AllowForegroundFromCaller(); InstanceControl.Signal(InstanceControl.SettingsEventName); }
                    else if (o.Mode == "about") { InstanceControl.AllowForegroundFromCaller(); InstanceControl.Signal(InstanceControl.AboutEventName); }
                    return 0;
                }
                try
                {
                    CleanupLegacyHelper();
                    InstallCrashLog();
                    VoluHudApp app = new VoluHudApp(o.LogFile, o.Lang, o.Mode);
                    int rc = app.Run();
                    if (app.PendingUninstall)
                    {
                        Uninstaller.RemovalResult r = Uninstaller.Remove(ExePath, app.PendingUninstallDeleteSettings, true);
                        if (!r.Ok)
                        {
                            string lang = Localization.FromSavedSetting(app.SavedLanguage, o.Lang, Environment.GetEnvironmentVariable("VOLUHUD_LANG"));
                            string msg = (lang == "cs" ? "VoluHUD se nepoda\u0159ilo zcela odinstalovat:\r\n\r\n" : "VoluHUD could not be fully uninstalled:\r\n\r\n")
                                + string.Join("\r\n", r.Errors.ToArray());
                            try { MessageBox.Show(msg, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); } catch { }
                        }
                        return r.Ok ? 0 : 1;
                    }
                    return rc;
                }
                finally
                {
                    try { mtx.ReleaseMutex(); } catch { }
                }
            }
        }
    }
}
