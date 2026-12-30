// VoluHUD 2.x - single native .NET Framework executable (media card + volume bar for Windows 10/11).
// No PowerShell child process, no embedded/extracted script: the whole app runs in this one process.
// Command line: --install / --uninstall / --stop / --version / --help; -Lang cs|en; -LogFile <path>.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("VoluHUD")]
[assembly: AssemblyDescription("Media card and volume bar for Windows")]
[assembly: AssemblyProduct("VoluHUD")]
[assembly: AssemblyCompany("VoluHUD")]
[assembly: AssemblyCopyright("Copyright (c) 2026 VoluHUD contributors")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]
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
        public const string Version = "2.0.0";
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
                    if (!string.IsNullOrEmpty(loc)) return loc;
                }
                catch { }
                try { return Process.GetCurrentProcess().MainModule.FileName; } catch { return AppName + ".exe"; }
            }
        }

        static void Say(string s)
        {
            try { Console.WriteLine(s); } catch { }
        }

        // MTA: WinRT IAsyncOperation completions must not depend on an STA message pump; WinRt.Await polls
        // Status on the calling thread, so the app thread has to be MTA (WinForms UI itself works in MTA).
        [MTAThread]
        static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";

            if (mode == "--help" || mode == "-h" || mode == "/?" || mode == "-?")
            {
                AttachConsole(-1);
                PrintHelp();
                return 0;
            }
            if (mode == "--version" || mode == "-v")
            {
                AttachConsole(-1);
                Say(AppName + " " + Version);
                return 0;
            }
            if (mode == "--install")
            {
                AttachConsole(-1);
                return Install();
            }
            if (mode == "--uninstall")
            {
                AttachConsole(-1);
                return Uninstall();
            }
            if (mode == "--stop")
            {
                AttachConsole(-1);
                StopRunning();
                Say("VoluHUD stopped.");
                return 0;
            }

            return RunApp(args);
        }

        static void PrintHelp()
        {
            Say(AppName + " " + Version + " - media card + volume bar for Windows");
            Say("");
            Say("Usage:");
            Say("  VoluHUD.exe               start (single instance, stays in the background)");
            Say("  VoluHUD.exe --install     add to autostart (HKCU Run), remove legacy helper, start now");
            Say("  VoluHUD.exe --uninstall   remove from autostart and stop (settings are kept)");
            Say("  VoluHUD.exe --stop        stop the running instance");
            Say("  VoluHUD.exe --version     print version");
            Say("  VoluHUD.exe -Lang cs|en   force UI language (default: follows Windows)");
            Say("  VoluHUD.exe -LogFile path write a diagnostic log (optional)");
        }

        static int Install()
        {
            try
            {
                string exe = ExePath;
                StopRunning();
                if (!Autostart.SetEnabled(true)) throw new Exception("cannot write autostart entry");
                CleanupLegacyHelper();
                // ShellExecute = detached, so running "VoluHUD.exe --install" from a terminal returns immediately.
                ProcessStartInfo psi = new ProcessStartInfo(exe, "");
                psi.UseShellExecute = true;
                try { psi.WorkingDirectory = Path.GetDirectoryName(exe); } catch { }
                Process.Start(psi);
                Say("VoluHUD installed to autostart and started.");
                return 0;
            }
            catch (Exception ex)
            {
                Say("Install failed: " + ex.Message);
                return 1;
            }
        }

        static int Uninstall()
        {
            try
            {
                StopRunning();
                Autostart.SetEnabled(false);
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                    {
                        if (k != null) { try { k.DeleteValue(LegacyRunValueName, false); } catch { } }
                    }
                }
                catch { }
                try
                {
                    string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);
                    if (Directory.Exists(local)) Directory.Delete(local, true);
                }
                catch { }
                Say("VoluHUD removed from autostart and stopped. Settings in %APPDATA%\\VoluHUD were kept.");
                return 0;
            }
            catch (Exception ex)
            {
                Say("Uninstall failed: " + ex.Message);
                return 1;
            }
        }

        // Stops any running VoluHUD instance (and the legacy Volume2MediaHelper watchdog/helper, if present).
        // No WMI/PowerShell scanning: just processes with our own image name.
        static void StopRunning()
        {
            Process me = Process.GetCurrentProcess();
            int self = me.Id;
            int mySession = -1;
            try { mySession = me.SessionId; } catch { }
            string[] names = { AppName, "Volume2MediaHelper" };
            foreach (string name in names)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(name))
                    {
                        try
                        {
                            if (p.Id == self) continue;
                            // only our own logon session (another user's VoluHUD must not be killed)
                            if (mySession >= 0 && p.SessionId != mySession) continue;
                            p.Kill();
                        }
                        catch { }
                        finally { try { p.Dispose(); } catch { } }
                    }
                }
                catch { }
            }
            Thread.Sleep(600);
        }

        // v1.x extracted its helper script to %LOCALAPPDATA%\VoluHUD\VoluHUD.ps1; v2 no longer needs it.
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

        static void SplitAppArgs(string[] args, out string lang, out string logFile)
        {
            lang = ""; logFile = "";
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (string.Equals(a, "-Lang", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--lang", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/lang", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length) { lang = args[++i]; }
                }
                else if (string.Equals(a, "-LogFile", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--logfile", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/logfile", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length) { logFile = args[++i]; }
                }
            }
        }

        static int RunApp(string[] args)
        {
            string lang, logFile;
            SplitAppArgs(args, out lang, out logFile);

            using (Mutex mtx = new Mutex(false, MutexName))
            {
                bool got = false;
                try { got = mtx.WaitOne(2500); } // short grace period while a just-stopped instance is exiting
                catch (AbandonedMutexException) { got = true; }
                if (!got) return 0; // already running
                try
                {
                    CleanupLegacyHelper();
                    VoluHudApp app = new VoluHudApp(logFile, lang);
                    return app.Run();
                }
                finally
                {
                    try { mtx.ReleaseMutex(); } catch { }
                }
            }
        }
    }
}
