// Win32 / CoreAudio / keyboard hook / layered-window primitives (moved from the 0.1/0.2 inline C# helper).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace VoluHUD
{
    public static class CardNative
    {
        public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr hWnd, bool altTab);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        public static void AssertTopMost(IntPtr h) { if (h != IntPtr.Zero) SetWindowPos(h, (IntPtr)(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }
        public static bool IsTopMost(IntPtr h) { return h != IntPtr.Zero && (GetWindowLong(h, -20) & 8) != 0; }
        public static void OpenWindow(IntPtr h)
        {
            if (h == IntPtr.Zero) return;
            if (IsIconic(h)) ShowWindow(h, 9); else ShowWindow(h, 5);
            try { SetForegroundWindow(h); } catch { }
            BringWindowToTop(h);
            SwitchToThisWindow(h, true);
        }
        public static IntPtr FindWindowByTitlePart(string part)
        {
            if (string.IsNullOrEmpty(part)) return IntPtr.Zero;
            IntPtr res = IntPtr.Zero;
            EnumWindows((h, l) =>
            {
                if (!IsWindowVisible(h)) return true;
                var sb = new StringBuilder(512); GetWindowText(h, sb, 512);
                string t = sb.ToString();
                if (t.Length == 0 || t.StartsWith("VoluHUD")) return true;
                if (t.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) { res = h; return false; }
                return true;
            }, IntPtr.Zero);
            return res;
        }
    }

    // Primary display refresh rate via EnumDisplaySettings (no WMI).
    public static class DisplayInfo
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion; public short dmDriverVersion; public short dmSize; public short dmDriverExtra; public int dmFields;
            public int dmPositionX; public int dmPositionY; public int dmDisplayOrientation; public int dmDisplayFixedOutput;
            public short dmColor; public short dmDuplex; public short dmYResolution; public short dmTTOption; public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels; public int dmBitsPerPel; public int dmPelsWidth; public int dmPelsHeight;
            public int dmDisplayFlags; public int dmDisplayFrequency;
            public int dmICMMethod; public int dmICMIntent; public int dmMediaType; public int dmDitherType; public int dmReserved1; public int dmReserved2; public int dmPanningWidth; public int dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);
        public static int PrimaryRefreshRate()
        {
            try
            {
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(null, -1, ref dm))
                {
                    int r = dm.dmDisplayFrequency;
                    if (r >= 30 && r <= 360) return r;
                }
            }
            catch { }
            return 60;
        }
    }

    // Lists processes that currently have an ACTIVE audio session on the default playback device (audible ones first).
    public static class AudioProbe
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorComObject { }
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator { int NotImpl1(); [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice); }
        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface); }
        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2 { int N1(); int N2(); [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum); }
        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int SessionCount); [PreserveSig] int GetSession(int SessionCount, out IAudioSessionControl2 Session); }
        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int pRetVal);
            int N2(); int N3(); int N4(); int N5(); int N6(); int N7(); int N8(); int N9(); int N10(); int N11();
            [PreserveSig] int GetProcessId(out uint pRetVal);
        }
        [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float pfPeak); }
        public static uint[] ActiveAudioPids()
        {
            var loud = new List<uint>();
            var quiet = new List<uint>();
            try
            {
                var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
                IMMDevice dev; if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return loud.ToArray();
                Guid iid = typeof(IAudioSessionManager2).GUID; object o;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || o == null) return loud.ToArray();
                var mgr = (IAudioSessionManager2)o;
                IAudioSessionEnumerator sessEnum; if (mgr.GetSessionEnumerator(out sessEnum) != 0 || sessEnum == null) return loud.ToArray();
                int count; if (sessEnum.GetCount(out count) != 0) return loud.ToArray();
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl2 ctl;
                    if (sessEnum.GetSession(i, out ctl) != 0 || ctl == null) continue;
                    int state; ctl.GetState(out state);
                    if (state != 1) continue;
                    uint pid; ctl.GetProcessId(out pid);
                    if (pid == 0) continue;
                    float peak = 0f;
                    try { var meter = ctl as IAudioMeterInformation; if (meter != null) meter.GetPeakValue(out peak); } catch { }
                    if (peak > 0.002f) { if (!loud.Contains(pid)) loud.Add(pid); }
                    else { if (!quiet.Contains(pid)) quiet.Add(pid); }
                }
            }
            catch { }
            loud.AddRange(quiet);
            return loud.ToArray();
        }
    }

    // Low-level keyboard hook. Media keys (play/pause, stop, next, prev) are only observed and passed on to Windows/players.
    // Volume keys (up/down/mute) are swallowed here and applied by the app itself via CoreAudio, so it is fully
    // self-contained and Windows never shows its own volume OSD.
    // The hook runs on its own thread with a dedicated GetMessage loop so the UI work (WinRT awaits, cover decoding,
    // shell lookups) can never delay the callback and make Windows silently drop the hook.
    public static class MediaKeys
    {
        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint idThread, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public int ptX; public int ptY; }
        static HookProc proc;
        static IntPtr hook = IntPtr.Zero;
        static Thread hookThread = null;
        static uint hookThreadId = 0;
        static ManualResetEvent hookReady = null;
        static int downMask = 0;
        static int pending = 0;
        static readonly object volLock = new object();
        static int pendUp = 0, pendDown = 0, pendMute = 0;
        public static bool Install()
        {
            if (hookThread != null && hookThread.IsAlive) return hook != IntPtr.Zero;
            proc = Hook;
            hookReady = new ManualResetEvent(false);
            hookThread = new Thread(HookThread);
            hookThread.IsBackground = true;
            hookThread.Name = "VoluHUD keyboard hook";
            hookThread.Start();
            try { hookReady.WaitOne(1500); } catch { }
            return hook != IntPtr.Zero;
        }
        static void HookThread()
        {
            try
            {
                hookThreadId = GetCurrentThreadId();
                hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
            }
            catch { hook = IntPtr.Zero; }
            try { if (hookReady != null) hookReady.Set(); } catch { }
            if (hook == IntPtr.Zero) return;
            try
            {
                MSG msg;
                while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { }
            }
            catch { }
            try { UnhookWindowsHookEx(hook); } catch { }
            hook = IntPtr.Zero;
        }
        public static void Uninstall()
        {
            try
            {
                if (hookThreadId != 0) PostThreadMessage(hookThreadId, 0x0012, IntPtr.Zero, IntPtr.Zero); // WM_QUIT
                if (hookThread != null && hookThread.IsAlive) hookThread.Join(500);
            }
            catch { }
            if (hook != IntPtr.Zero)
            {
                try { UnhookWindowsHookEx(hook); } catch { }
                hook = IntPtr.Zero;
            }
            hookThread = null;
            hookThreadId = 0;
        }
        static int KeyBit(uint vk)
        {
            switch (vk) { case 0xB3: return 1; case 0xB2: return 2; case 0xB0: return 4; case 0xB1: return 8; default: return 0; }
        }
        static bool IsVolKey(uint vk) { return vk == 0xAF || vk == 0xAE || vk == 0xAD; }
        static IntPtr Hook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    int msg = wParam.ToInt32();
                    if (msg == 0x0100 || msg == 0x0104)
                    {
                        KBDLLHOOKSTRUCT k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                        uint vk = k.vkCode;
                        if (vk == 0xAF) { lock (volLock) { pendUp++; } return (IntPtr)1; }
                        if (vk == 0xAE) { lock (volLock) { pendDown++; } return (IntPtr)1; }
                        if (vk == 0xAD) { lock (volLock) { pendMute++; } return (IntPtr)1; }
                        int bit = KeyBit(vk);
                        if (bit != 0 && (downMask & bit) == 0) { downMask |= bit; pending |= bit; }
                    }
                    else if (msg == 0x0101 || msg == 0x0105)
                    {
                        KBDLLHOOKSTRUCT k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                        uint vk = k.vkCode;
                        if (IsVolKey(vk)) return (IntPtr)1;
                        int bit = KeyBit(vk);
                        if (bit != 0) downMask &= ~bit;
                    }
                }
            }
            catch { }
            return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }
        public static int Take() { int m = pending; pending = 0; return m; }
        public static void TakeVolume(out int up, out int down, out int mute)
        {
            lock (volLock) { up = pendUp; down = pendDown; mute = pendMute; pendUp = 0; pendDown = 0; pendMute = 0; }
        }
    }

    // Reads and controls the master volume of the default playback device (the app draws its own volume bar).
    public static class VolumeProbe
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorComObject { }
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            int NotImpl1();
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
        }
        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }
        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            int N1(); int N2(); int N3(); int N4();
            [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            int N6();
            [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
            int N8(); int N9(); int N10(); int N11();
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }
        static IAudioEndpointVolume ep = null;
        static int lastRefresh = 0;
        static readonly object sync = new object();
        static IAudioEndpointVolume Get(bool force)
        {
            if (ep != null && !force) return ep;
            if (ep != null) { try { Marshal.ReleaseComObject(ep); } catch { } ep = null; }
            var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
            IMMDevice dev; int hr = en.GetDefaultAudioEndpoint(0, 1, out dev); if (hr != 0 || dev == null) throw new Exception("hr " + hr);
            Guid iid = typeof(IAudioEndpointVolume).GUID; object o; hr = dev.Activate(ref iid, 23, IntPtr.Zero, out o); if (hr != 0 || o == null) throw new Exception("act hr " + hr);
            ep = (IAudioEndpointVolume)o;
            lastRefresh = Environment.TickCount;
            try { Marshal.ReleaseComObject(dev); } catch { }
            try { Marshal.ReleaseComObject(en); } catch { }
            return ep;
        }
        public static bool Read(out float level, out bool mute)
        {
            level = 0f; mute = false;
            lock (sync)
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        bool force = (ep == null) || (unchecked(Environment.TickCount - lastRefresh) > 2000);
                        var v = Get(force);
                        float f; bool m;
                        if (v.GetMasterVolumeLevelScalar(out f) == 0 && v.GetMute(out m) == 0) { level = f; mute = m; return true; }
                        ep = null;
                    }
                    catch { ep = null; }
                }
            }
            return false;
        }
        public static bool Set(float level)
        {
            lock (sync)
            {
                if (level < 0f) level = 0f; if (level > 1f) level = 1f;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        var v = Get(ep == null);
                        Guid g = Guid.Empty;
                        if (v.SetMasterVolumeLevelScalar(level, ref g) == 0) return true;
                        ep = null;
                    }
                    catch { ep = null; }
                }
            }
            return false;
        }
        public static bool SetMute(bool mute)
        {
            lock (sync)
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        var v = Get(ep == null);
                        Guid g = Guid.Empty;
                        if (v.SetMute(mute, ref g) == 0) return true;
                        ep = null;
                    }
                    catch { ep = null; }
                }
            }
            return false;
        }
    }

    public static class Layered
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
        public static void Apply(IntPtr hwnd, Bitmap bmp, int x, int y, double opacity)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(memDc, hBitmap);
                POINT dst; dst.X = x; dst.Y = y;
                SIZE sz; sz.cx = bmp.Width; sz.cy = bmp.Height;
                POINT src; src.X = 0; src.Y = 0;
                BLENDFUNCTION bf; bf.BlendOp = 0; bf.BlendFlags = 0;
                int a = (int)Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, opacity)));
                bf.SourceConstantAlpha = (byte)a; bf.AlphaFormat = 1;
                UpdateLayeredWindow(hwnd, screenDc, ref dst, ref sz, memDc, ref src, 0, ref bf, 2);
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memDc, old);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }
}
