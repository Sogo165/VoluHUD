// Single-instance IPC (named events for show-settings / show-about / graceful exit) and safe process targeting.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace VoluHUD
{
    public static class InstanceControl
    {
        public const string ExitEventName = @"Local\VoluHUD.Exit";
        public const string SettingsEventName = @"Local\VoluHUD.Cmd.Settings";
        public const string AboutEventName = @"Local\VoluHUD.Cmd.About";

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int dwProcessId);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr hWnd);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

        public static void Signal(string eventName)
        {
            try
            {
                using (EventWaitHandle ev = new EventWaitHandle(false, EventResetMode.AutoReset, eventName)) { ev.Set(); }
            }
            catch { }
        }

        public static bool OpenEvent(string name, out EventWaitHandle ev)
        {
            ev = null;
            try { ev = EventWaitHandle.OpenExisting(name); return true; }
            catch { return false; }
        }

        // Lets the already running VoluHUD bring its window to the foreground when we (a CLI process with
        // foreground rights) ask it to show Settings / About.
        public static void AllowForegroundFromCaller()
        {
            try { AllowSetForegroundWindow(-1); } catch { } // ASFW_ANY
        }

        public static void ForceForeground(Form f)
        {
            if (f == null || !f.IsHandleCreated) return;
            try
            {
                if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                IntPtr h = f.Handle;
                IntPtr fg = GetForegroundWindow();
                uint fgPid;
                uint fgThread = (fg != IntPtr.Zero) ? GetWindowThreadProcessId(fg, out fgPid) : 0;
                uint myThread = GetCurrentThreadId();
                bool attached = false;
                if (fgThread != 0 && fgThread != myThread)
                {
                    try { attached = AttachThreadInput(myThread, fgThread, true); } catch { }
                }
                try
                {
                    ShowWindow(h, 5); // SW_SHOW
                    BringWindowToTop(h);
                    SetForegroundWindow(h);
                    SetFocus(h);
                    f.Activate();
                }
                finally
                {
                    if (attached) { try { AttachThreadInput(myThread, fgThread, false); } catch { } }
                }
            }
            catch { }
        }

        public static bool IsSamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        }

        static string ProcessPath(Process p)
        {
            try { return Path.GetFullPath(p.MainModule.FileName); } catch { return null; }
        }

        // Stops VoluHUD processes of the current logon session.
        //   onlyExePath != null : only processes running that exact canonical executable (used by uninstall)
        //   onlyExePath == null : every VoluHUD process of this session (used by --install / --stop)
        // First asks the running instance to exit cleanly via the named Exit event, waits, and only then kills
        // whatever is still alive (e.g. an older version that does not listen to the event).
        // killLegacy also terminates the 0.1/0.2 Volume2MediaHelper watchdog/helper, if present.
        public static bool StopRunning(string onlyExePath, bool killLegacy)
        {
            Process me = Process.GetCurrentProcess();
            int self = me.Id;
            int mySession = -1;
            try { mySession = me.SessionId; } catch { }

            List<Process> targets = new List<Process>();
            try
            {
                foreach (Process p in Process.GetProcessesByName(Program.AppName))
                {
                    bool keep = false;
                    try
                    {
                        if (p.Id == self) continue;
                        if (mySession >= 0 && p.SessionId != mySession) continue;
                        if (onlyExePath != null)
                        {
                            string pp = ProcessPath(p);
                            if (pp == null || !IsSamePath(pp, onlyExePath)) continue;
                        }
                        targets.Add(p);
                        keep = true;
                    }
                    catch { }
                    if (!keep) { try { p.Dispose(); } catch { } }
                }
            }
            catch { }

            if (targets.Count > 0)
            {
                Signal(ExitEventName);
                foreach (Process p in targets) { try { p.WaitForExit(2200); } catch { } }
                // an older target may still be alive: give one more signal in case the first was consumed earlier
                bool anyAlive = false;
                foreach (Process p in targets) { try { if (!p.HasExited) anyAlive = true; } catch { } }
                if (anyAlive) { Signal(ExitEventName); }
                foreach (Process p in targets)
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            if (anyAlive) p.WaitForExit(800);
                            if (!p.HasExited) { try { p.Kill(); p.WaitForExit(1500); } catch { } }
                        }
                    }
                    catch { }
                }
            }

            bool ok = true;
            foreach (Process p in targets)
            {
                try { if (!p.HasExited) ok = false; } catch { }
                try { p.Dispose(); } catch { }
            }

            if (killLegacy)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName("Volume2MediaHelper"))
                    {
                        try
                        {
                            if (p.Id == self) continue;
                            if (mySession >= 0 && p.SessionId != mySession) continue;
                            p.Kill();
                            p.WaitForExit(1500);
                        }
                        catch { }
                        finally { try { p.Dispose(); } catch { } }
                    }
                }
                catch { }
            }
            return ok;
        }
    }
}
