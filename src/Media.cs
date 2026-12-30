// SMTC (WinRT) helpers, cover decoding and "open player" window lookup.
// WinRT projections come straight from Windows.Foundation/Media/Storage winmd files; async operations are
// polled via IAsyncOperation.Status (no System.Runtime.WindowsRuntime dependency).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace VoluHUD
{
    public static class WinRt
    {
        public static T Await<T>(IAsyncOperation<T> op, int timeoutMs)
        {
            if (op == null) return default(T);
            try
            {
                Stopwatch sw = Stopwatch.StartNew();
                while (op.Status == AsyncStatus.Started)
                {
                    if (sw.ElapsedMilliseconds > timeoutMs)
                    {
                        try { ((IAsyncInfo)op).Cancel(); } catch { }
                        return default(T);
                    }
                    Thread.Sleep(4);
                }
                if (op.Status != AsyncStatus.Completed) return default(T);
                return op.GetResults();
            }
            catch { return default(T); }
        }
    }

    public static class MediaHelpers
    {
        public static string FormatTime(long ticks)
        {
            if (ticks < 0) ticks = 0;
            TimeSpan ts = TimeSpan.FromTicks(ticks);
            if (ts.TotalHours >= 1) return string.Format("{0}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            return string.Format("{0}:{1:00}", (int)ts.TotalMinutes, ts.Seconds);
        }

        // Downloads the thumbnail into a 128x128 bitmap (same cover cache size as 0.1/0.2).
        public static Image DecodeCover(IRandomAccessStreamReference thumb)
        {
            if (thumb == null) return null;
            try
            {
                IRandomAccessStreamWithContentType stream = WinRt.Await(thumb.OpenReadAsync(), 400);
                if (stream == null) return null;
                try
                {
                    DataReader dr = new DataReader(stream);
                    try
                    {
                        uint len = WinRt.Await(dr.LoadAsync(4194304), 400);
                        if (len == 0) return null;
                        byte[] bytes = new byte[len];
                        dr.ReadBytes(bytes);
                        using (MemoryStream ms = new MemoryStream(bytes))
                        using (Image img = Image.FromStream(ms))
                        {
                            Bitmap bmp = new Bitmap(128, 128);
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.DrawImage(img, 0, 0, 128, 128);
                            }
                            return bmp;
                        }
                    }
                    finally { try { dr.Dispose(); } catch { } }
                }
                finally { try { System.Runtime.InteropServices.Marshal.ReleaseComObject(stream); } catch { } }
            }
            catch { return null; }
        }
    }

    // Finds the window of the app that is currently playing (for the "open player" arrow on the card).
    public static class PlayerLocator
    {
        public static IntPtr GetWindowForProcessName(string procName)
        {
            if (string.IsNullOrEmpty(procName) || procName.Length < 2) return IntPtr.Zero;
            try
            {
                Process[] list = Process.GetProcessesByName(procName);
                IntPtr first = IntPtr.Zero;
                IntPtr fg = CardNative.GetForegroundWindow();
                foreach (Process pr in list)
                {
                    try
                    {
                        IntPtr h = pr.MainWindowHandle;
                        if (h != IntPtr.Zero)
                        {
                            if (h == fg) return h;
                            if (first == IntPtr.Zero) first = h;
                        }
                    }
                    catch { }
                }
                return first;
            }
            catch { return IntPtr.Zero; }
        }

        // Hashed AUMIDs (LibreWolf/Firefox, Edge, packaged apps...) are resolved through the Start Menu shortcut
        // that carries that System.AppUserModel.ID. Shell.Application is an STA COM object, so the lookup runs on a
        // short-lived STA thread with a timeout (the caller's UI thread is MTA because of WinRT polling).
        public static string ResolveAumidToExe(string aumid, Dictionary<string, string> cache)
        {
            if (string.IsNullOrEmpty(aumid)) return null;
            string cached;
            if (cache.TryGetValue(aumid, out cached)) return cached;
            string res = null;
            try
            {
                Thread t = new Thread(delegate() { res = ResolveAumidToExeSta(aumid); });
                t.IsBackground = true;
                t.Name = "VoluHUD shell lookup";
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
                if (!t.Join(2500)) res = null;
            }
            catch { }
            cache[aumid] = res;
            return res;
        }

        static string ResolveAumidToExeSta(string aumid)
        {
            string res = null;
            try
            {
                Type st = Type.GetTypeFromProgID("Shell.Application");
                if (st != null)
                {
                    dynamic shell = Activator.CreateInstance(st);
                    string[] dirs = {
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs")
                    };
                    foreach (string d in dirs)
                    {
                        if (res != null) break;
                        if (!Directory.Exists(d)) continue;
                        Stack<string> stack = new Stack<string>();
                        stack.Push(d);
                        while (stack.Count > 0 && res == null)
                        {
                            string cur = stack.Pop();
                            dynamic folder = null;
                            try { folder = shell.NameSpace(cur); } catch { }
                            if (folder == null) continue;
                            try
                            {
                                dynamic items = folder.Items();
                                int n = (int)items.Count;
                                for (int i = 0; i < n; i++)
                                {
                                    try
                                    {
                                        dynamic item = items.Item(i);
                                        bool isFolder = (bool)item.IsFolder;
                                        if (isFolder) { stack.Push((string)item.Path); continue; }
                                        bool isLink = (bool)item.IsLink;
                                        if (isLink)
                                        {
                                            string am = "";
                                            try { am = (string)item.ExtendedProperty("System.AppUserModel.ID"); } catch { }
                                            if (am == aumid)
                                            {
                                                dynamic link = item.GetLink;
                                                string lp = "";
                                                try { lp = (string)link.Path; } catch { }
                                                if (!string.IsNullOrEmpty(lp)) { res = lp; break; }
                                            }
                                        }
                                    }
                                    catch { }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            return res;
        }

        public static IntPtr FindPlayerWindow(string appId, string lastTitle, GlobalSystemMediaTransportControlsSession activeSession,
            string lastPlayAppId, Dictionary<string, string> cache)
        {
            if (string.IsNullOrEmpty(appId) && activeSession != null)
            {
                try { appId = activeSession.SourceAppUserModelId; } catch { }
            }
            if (string.IsNullOrEmpty(appId)) appId = lastPlayAppId ?? "";

            // 1) AUMID that directly contains the process name (e.g. "Spotify.exe", "Chrome", packaged "App!Name")
            if (!string.IsNullOrEmpty(appId))
            {
                List<string> cands = new List<string>();
                cands.Add(appId);
                int bang = appId.IndexOf('!');
                if (bang >= 0) { string[] parts = appId.Split('!'); cands.Add(parts[0]); cands.Add(parts[parts.Length - 1]); }
                foreach (string c in cands)
                {
                    string n = c ?? "";
                    int bs = n.LastIndexOf('\\');
                    if (bs >= 0) n = n.Substring(bs + 1);
                    if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                    if (n.Length >= 3 && !Regex.IsMatch(n, "^[0-9A-Fa-f]{16,}$"))
                    {
                        IntPtr h = GetWindowForProcessName(n);
                        if (h != IntPtr.Zero) return h;
                    }
                }
                // 2) hashed AUMID -> Start Menu shortcut -> exe -> process window
                string exe = ResolveAumidToExe(appId, cache);
                if (!string.IsNullOrEmpty(exe))
                {
                    string n2 = Path.GetFileNameWithoutExtension(exe);
                    IntPtr h = GetWindowForProcessName(n2);
                    if (h != IntPtr.Zero) return h;
                }
            }

            // 3) fallback: the process that is actually producing sound right now -> its window (or a window of the same process)
            try
            {
                foreach (uint apid in AudioProbe.ActiveAudioPids())
                {
                    try
                    {
                        Process pr = Process.GetProcessById((int)apid);
                        if (pr.MainWindowHandle != IntPtr.Zero) return pr.MainWindowHandle;
                        IntPtr h = GetWindowForProcessName(pr.ProcessName);
                        if (h != IntPtr.Zero) return h;
                    }
                    catch { }
                }
            }
            catch { }

            // 4) last resort: a visible window whose title contains the media title
            try
            {
                string t = lastTitle ?? "";
                if (t.Length >= 6)
                {
                    if (t.Length > 24) t = t.Substring(0, 24);
                    IntPtr h = CardNative.FindWindowByTitlePart(t.Trim());
                    if (h != IntPtr.Zero) return h;
                }
            }
            catch { }
            return IntPtr.Zero;
        }
    }
}
