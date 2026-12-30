// VoluHUD launcher / watchdog.
// Small .NET Framework executable (no runtime to install, built into Windows 10/11) that:
//   - embeds VoluHUD.ps1 as a resource and extracts it to %LOCALAPPDATA%\VoluHUD\VoluHUD.ps1 when it changes,
//   - keeps the hidden PowerShell helper running (single instance, restarts it ~2 s after it exits),
//   - handles --install / --uninstall / --stop / --version / --help.
// Extra arguments (e.g. -Lang cs, -LogFile path) are passed through to the helper.

using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("VoluHUD")]
[assembly: AssemblyDescription("Media card and volume bar for Windows")]
[assembly: AssemblyProduct("VoluHUD")]
[assembly: AssemblyCopyright("Copyright (c) 2026 VoluHUD contributors")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: ComVisible(false)]

static class Program
{
    const string AppName = "VoluHUD";
    const string Version = "1.1.0";
    const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunValueName = "VoluHUD";
    const string LegacyRunValueName = "Volume2MediaOsdHelper";
    const string WatchdogMutexName = @"Local\VoluHUD.Watchdog";
    const string ScriptResourceName = "VoluHUD.ps1";

    [DllImport("kernel32.dll")] static extern bool AttachConsole(int dwProcessId);

    static string LocalDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName); }
    }

    static string ScriptPath
    {
        get { return Path.Combine(LocalDir, AppName + ".ps1"); }
    }

    static void Say(string s)
    {
        try { Console.WriteLine(s); } catch { }
    }

    [STAThread]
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
            return Install(Assembly.GetExecutingAssembly().Location);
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

        return RunWatchdog(args);
    }

    static void PrintHelp()
    {
        Say(AppName + " " + Version + " - media card + volume bar for Windows");
        Say("");
        Say("Usage:");
        Say("  VoluHUD.exe               start (stays in the background and keeps the helper alive)");
        Say("  VoluHUD.exe --install     add to autostart (HKCU Run) and start now");
        Say("  VoluHUD.exe --uninstall   remove from autostart and stop (settings are kept)");
        Say("  VoluHUD.exe --stop        stop the running instance");
        Say("  VoluHUD.exe --version     print version");
        Say("  VoluHUD.exe -Lang cs|en   force UI language (default: follows Windows)");
    }

    static int Install(string exePath)
    {
        try
        {
            StopRunning();
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKeyPath))
            {
                if (k == null) throw new Exception("cannot open Run key");
                k.SetValue(RunValueName, "\"" + exePath + "\"", RegistryValueKind.String);
                // remove the autostart entry of the pre-VoluHUD helper, if any
                try { k.DeleteValue(LegacyRunValueName, false); } catch { }
            }
            // ShellExecute = detached: the watchdog does not inherit this process's stdout/stderr,
            // so running "VoluHUD.exe --install" from a terminal returns immediately.
            ProcessStartInfo psi = new ProcessStartInfo(exePath, "");
            psi.UseShellExecute = true;
            psi.WorkingDirectory = Path.GetDirectoryName(exePath);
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
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (k != null)
                {
                    try { k.DeleteValue(RunValueName, false); } catch { }
                    try { k.DeleteValue(LegacyRunValueName, false); } catch { }
                }
            }
            try { if (Directory.Exists(LocalDir)) Directory.Delete(LocalDir, true); } catch { }
            Say("VoluHUD removed from autostart and stopped. Settings in %APPDATA%\\VoluHUD were kept.");
            return 0;
        }
        catch (Exception ex)
        {
            Say("Uninstall failed: " + ex.Message);
            return 1;
        }
    }

    // Stops any running VoluHUD watchdog + helper (and the legacy Volume2MediaHelper watchdog + helper, if present).
    static void StopRunning()
    {
        int self = Process.GetCurrentProcess().Id;
        try
        {
            foreach (Process p in Process.GetProcessesByName("VoluHUD"))
            {
                if (p.Id == self) continue;
                try { p.Kill(); } catch { }
            }
        }
        catch { }
        try
        {
            foreach (Process p in Process.GetProcessesByName("Volume2MediaHelper"))
            {
                try { p.Kill(); } catch { }
            }
        }
        catch { }
        try
        {
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'powershell.exe'"))
            {
                foreach (ManagementObject mo in searcher.Get())
                {
                    string cmd = Convert.ToString(mo["CommandLine"]);
                    if (IsHelperCommandLine(cmd))
                    {
                        try
                        {
                            int pid = Convert.ToInt32(mo["ProcessId"]);
                            Process.GetProcessById(pid).Kill();
                        }
                        catch { }
                    }
                }
            }
        }
        catch { }
        Thread.Sleep(600);
    }

    // True only for a PowerShell process that actually runs one of our helper scripts via -File
    // (so unrelated shells that merely mention the script name in a command are never touched).
    static bool IsHelperCommandLine(string cmd)
    {
        if (string.IsNullOrEmpty(cmd)) return false;
        int i = cmd.IndexOf("-File", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return false;
        string rest = cmd.Substring(i + 5).TrimStart();
        string file;
        if (rest.StartsWith("\""))
        {
            int end = rest.IndexOf('"', 1);
            if (end < 0) return false;
            file = rest.Substring(1, end - 1);
        }
        else
        {
            int end = rest.IndexOf(' ');
            file = end < 0 ? rest : rest.Substring(0, end);
        }
        file = file.Trim().TrimEnd('"');
        string name = Path.GetFileName(file);
        return string.Equals(name, "VoluHUD.ps1", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(name, "Volume2MediaHelper.ps1", StringComparison.OrdinalIgnoreCase);
    }

    static int RunWatchdog(string[] args)
    {
        bool created;
        using (Mutex mtx = new Mutex(true, WatchdogMutexName, out created))
        {
            if (!created) return 0; // already running

            try
            {
                Directory.CreateDirectory(LocalDir);
                byte[] data = ReadEmbeddedScript();
                if (data == null || data.Length == 0) return 1;
                EnsureScript(data);
            }
            catch
            {
                return 1;
            }

            StringBuilder extra = new StringBuilder();
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                extra.Append(' ');
                if (a.Length == 0 || a.IndexOf(' ') >= 0 || a.IndexOf('"') >= 0)
                {
                    extra.Append('"').Append(a.Replace("\"", "\\\"")).Append('"');
                }
                else
                {
                    extra.Append(a);
                }
            }

            while (true)
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(
                        "powershell.exe",
                        "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ScriptPath + "\"" + extra.ToString());
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.WorkingDirectory = LocalDir;
                    Process p = Process.Start(psi);
                    p.WaitForExit();
                }
                catch { }
                long ran = sw.ElapsedMilliseconds;
                // quick exit usually means "another helper instance holds the mutex" - back off longer
                Thread.Sleep(ran < 3000 ? 8000 : 2000);
            }
        }
    }

    static byte[] ReadEmbeddedScript()
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ScriptResourceName))
        {
            if (s == null) return null;
            using (MemoryStream ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }
    }

    static void EnsureScript(byte[] data)
    {
        bool same = false;
        try
        {
            if (File.Exists(ScriptPath))
            {
                byte[] cur = File.ReadAllBytes(ScriptPath);
                if (cur.Length == data.Length)
                {
                    using (SHA256 sha = SHA256.Create())
                    {
                        same = BytesEqual(sha.ComputeHash(cur), sha.ComputeHash(data));
                    }
                }
            }
        }
        catch { }

        if (!same)
        {
            string tmp = ScriptPath + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(ScriptPath)) File.Delete(ScriptPath);
            File.Move(tmp, ScriptPath);
        }
    }

    static bool BytesEqual(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }
}
