param([string]$LogFile = '', [string]$Lang = '')

# VoluHUD - compact, DPI-aware, 120fps-smoothed media card + volume bar.
#  - fully self-contained: volume keys, mute, media card and volume bar are all handled by this script (Windows APIs only)
#  - buttons centered on the card, volume bar content centered too
#  - collapse chevron -> tiny strip, strip click -> expand again
#  - open-player arrow (no minimize)
#  - UI language follows Windows (Czech on cs-CZ, English otherwise); override with -Lang cs|en or VOLUHUD_LANG

$ErrorActionPreference = 'Stop'
function Log([string]$m) {
    if ($LogFile) { try { Add-Content -Path $LogFile -Value ("{0} {1}" -f (Get-Date -Format HH:mm:ss.fff), $m) -Encoding UTF8 } catch { } }
}

$mutex = New-Object System.Threading.Mutex($false, 'Local\VoluHUDHelper')
if (-not $mutex.WaitOne(0)) { Log 'already running, exiting'; exit }

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Runtime.WindowsRuntime

Add-Type -Language CSharp @"
using System;
using System.Collections.Generic;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public static class CardNative {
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
    public static void OpenWindow(IntPtr h) {
        if (h == IntPtr.Zero) return;
        if (IsIconic(h)) ShowWindow(h, 9); else ShowWindow(h, 5);
        try { SetForegroundWindow(h); } catch { }
        BringWindowToTop(h);
        SwitchToThisWindow(h, true);
    }
    public static IntPtr FindWindowByTitlePart(string part) {
        if (string.IsNullOrEmpty(part)) return IntPtr.Zero;
        IntPtr res = IntPtr.Zero;
        EnumWindows((h, l) => {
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

// Lists processes that currently have an ACTIVE audio session on the default playback device (audible ones first).
public static class AudioProbe {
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
    interface IAudioSessionControl2 {
        [PreserveSig] int GetState(out int pRetVal);
        int N2(); int N3(); int N4(); int N5(); int N6(); int N7(); int N8(); int N9(); int N10(); int N11();
        [PreserveSig] int GetProcessId(out uint pRetVal);
    }
    [Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float pfPeak); }
    public static uint[] ActiveAudioPids() {
        var loud = new List<uint>();
        var quiet = new List<uint>();
        try {
            var en = (IMMDeviceEnumerator)(new MMDeviceEnumeratorComObject());
            IMMDevice dev; if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return loud.ToArray();
            Guid iid = typeof(IAudioSessionManager2).GUID; object o;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || o == null) return loud.ToArray();
            var mgr = (IAudioSessionManager2)o;
            IAudioSessionEnumerator sessEnum; if (mgr.GetSessionEnumerator(out sessEnum) != 0 || sessEnum == null) return loud.ToArray();
            int count; if (sessEnum.GetCount(out count) != 0) return loud.ToArray();
            for (int i = 0; i < count; i++) {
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
        } catch { }
        loud.AddRange(quiet);
        return loud.ToArray();
    }
}

// Low-level keyboard hook. Media keys (play/pause, stop, next, prev) are only observed and passed on to Windows/players.
// Volume keys (up/down/mute) are swallowed here and applied by the helper itself via CoreAudio, so the app is fully
// self-contained (no third-party volume utility needed) and Windows never shows its own volume OSD.
public static class MediaKeys {
    public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string lpModuleName);
    [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr dwExtraInfo; }
    static HookProc proc;
    static IntPtr hook = IntPtr.Zero;
    static int downMask = 0;
    static int pending = 0;
    static readonly object volLock = new object();
    static int pendUp = 0, pendDown = 0, pendMute = 0;
    public static bool Install() {
        if (hook != IntPtr.Zero) return true;
        proc = Hook;
        hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
        return hook != IntPtr.Zero;
    }
    static int KeyBit(uint vk) {
        switch (vk) { case 0xB3: return 1; case 0xB2: return 2; case 0xB0: return 4; case 0xB1: return 8; default: return 0; }
    }
    static bool IsVolKey(uint vk) { return vk == 0xAF || vk == 0xAE || vk == 0xAD; }
    static IntPtr Hook(int nCode, IntPtr wParam, IntPtr lParam) {
        try {
            if (nCode >= 0) {
                int msg = wParam.ToInt32();
                if (msg == 0x0100 || msg == 0x0104) {
                    KBDLLHOOKSTRUCT k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    uint vk = k.vkCode;
                    if (vk == 0xAF) { lock (volLock) { pendUp++; } return (IntPtr)1; }
                    if (vk == 0xAE) { lock (volLock) { pendDown++; } return (IntPtr)1; }
                    if (vk == 0xAD) { lock (volLock) { pendMute++; } return (IntPtr)1; }
                    int bit = KeyBit(vk);
                    if (bit != 0 && (downMask & bit) == 0) { downMask |= bit; pending |= bit; }
                } else if (msg == 0x0101 || msg == 0x0105) {
                    KBDLLHOOKSTRUCT k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    uint vk = k.vkCode;
                    if (IsVolKey(vk)) return (IntPtr)1;
                    int bit = KeyBit(vk);
                    if (bit != 0) downMask &= ~bit;
                }
            }
        } catch { }
        return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }
    public static int Take() { int m = pending; pending = 0; return m; }
    public static void TakeVolume(out int up, out int down, out int mute) {
        lock (volLock) { up = pendUp; down = pendDown; mute = pendMute; pendUp = 0; pendDown = 0; pendMute = 0; }
    }
}

// Reads and controls the master volume of the default playback device (the helper draws its own volume bar).
public static class VolumeProbe {
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorComObject { }
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator {
        int NotImpl1();
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }
    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume {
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
    static IAudioEndpointVolume Get(bool force) {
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
    public static bool Read(out float level, out bool mute) {
        level = 0f; mute = false;
        lock (sync) {
            for (int attempt = 0; attempt < 2; attempt++) {
                try {
                    bool force = (ep == null) || (unchecked(Environment.TickCount - lastRefresh) > 2000);
                    var v = Get(force);
                    float f; bool m;
                    if (v.GetMasterVolumeLevelScalar(out f) == 0 && v.GetMute(out m) == 0) { level = f; mute = m; return true; }
                    ep = null;
                } catch { ep = null; }
            }
        }
        return false;
    }
    public static bool Set(float level) {
        lock (sync) {
            if (level < 0f) level = 0f; if (level > 1f) level = 1f;
            for (int attempt = 0; attempt < 2; attempt++) {
                try {
                    var v = Get(ep == null);
                    Guid g = Guid.Empty;
                    if (v.SetMasterVolumeLevelScalar(level, ref g) == 0) return true;
                    ep = null;
                } catch { ep = null; }
            }
        }
        return false;
    }
    public static bool SetMute(bool mute) {
        lock (sync) {
            for (int attempt = 0; attempt < 2; attempt++) {
                try {
                    var v = Get(ep == null);
                    Guid g = Guid.Empty;
                    if (v.SetMute(mute, ref g) == 0) return true;
                    ep = null;
                } catch { ep = null; }
            }
        }
        return false;
    }
}

public class PumpForm : System.Windows.Forms.Form {
    public PumpForm() { ShowInTaskbar = false; FormBorderStyle = System.Windows.Forms.FormBorderStyle.None; }
    protected override void SetVisibleCore(bool value) { if (!IsHandleCreated) { CreateHandle(); } base.SetVisibleCore(false); }
}

public static class Layered {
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
    public static void Apply(IntPtr hwnd, Bitmap bmp, int x, int y, double opacity) {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = IntPtr.Zero, old = IntPtr.Zero;
        try {
            hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            old = SelectObject(memDc, hBitmap);
            POINT dst; dst.X = x; dst.Y = y;
            SIZE sz; sz.cx = bmp.Width; sz.cy = bmp.Height;
            POINT src; src.X = 0; src.Y = 0;
            BLENDFUNCTION bf; bf.BlendOp = 0; bf.BlendFlags = 0;
            int a = (int)Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, opacity)));
            bf.SourceConstantAlpha = (byte)a; bf.AlphaFormat = 1;
            UpdateLayeredWindow(hwnd, screenDc, ref dst, ref sz, memDc, ref src, 0, ref bf, 2);
        } finally {
            if (old != IntPtr.Zero) SelectObject(memDc, old);
            if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
}

public class MediaCardForm : System.Windows.Forms.Form {
    public const int CardW = 300, CardH = 90, StripW = 96, StripH = 24, Pad = 14;
    public bool Collapsed = false;
    public bool SettingsMode = false;
    public double UiScale = 1.0;
    public double VisualOpacity = 1.0;
    public string Title = "", Artist = "";
    public bool HasMedia = false, IsPlaying = false, ButtonsEnabled = false;
    public double Progress = 0;
    public string TimeElapsed = "0:00", TimeTotal = "0:00";
    public Image Cover = null;
    public Action OnPrev, OnPlayPause, OnNext, OnOpenPlayer, OnCollapseToggle, OnSettingsToggle, OnClose;
    public Action<double> OnSeek;

    static readonly Color BgColor = Color.FromArgb(43, 43, 43);
    static readonly Color AccentColor = Color.FromArgb(180, 142, 173);
    Font fTitle, fArtist, fSmall, fNote, fIcon;
    int hot = -1;
    double hoverFx = 0.0, hoverTarget = 0.0;
    System.Windows.Forms.Timer hoverTimer;
    Bitmap buf = null;
    public static string LastPaintError = "";
    public static string NoMediaText = "Nothing playing";

    public MediaCardForm() {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        Size = new Size(CardW + 2 * Pad, CardH + 2 * Pad);
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        Text = "VoluHUDCard";
        fTitle = new Font("Segoe UI", 14f, FontStyle.Bold, GraphicsUnit.Pixel);
        fArtist = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
        fSmall = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Pixel);
        fNote = new Font("Segoe UI Symbol", 21f, FontStyle.Regular, GraphicsUnit.Pixel);
        fIcon = new Font("Segoe MDL2 Assets", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
        hoverTimer = new System.Windows.Forms.Timer();
        hoverTimer.Interval = 8;
        hoverTimer.Tick += delegate(object s, EventArgs ev) {
            double d = hoverTarget - hoverFx;
            if (Math.Abs(d) < 0.02) { hoverFx = hoverTarget; hoverTimer.Stop(); }
            else hoverFx += d * 0.22;
            Render();
        };
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x80000; return cp; }
    }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }
    public void SetScale(double s) {
        if (s < 0.8) s = 0.8; if (s > 1.6) s = 1.6;
        UiScale = s;
        int vw = Collapsed ? StripW : CardW, vh = Collapsed ? StripH : CardH;
        ClientSize = new Size((int)Math.Round((vw + 2 * Pad) * s), (int)Math.Round((vh + 2 * Pad) * s));
        Render();
    }
    public void SetCollapsed(bool c) { Collapsed = c; SetScale(UiScale); }
    public void ClearHover() {
        hoverTarget = 0.0; hoverFx = 0.0; hot = -1;
        try { hoverTimer.Stop(); } catch { }
        Cursor = Cursors.Default;
        Render();
    }
    protected override void OnMouseEnter(EventArgs e) { hoverTarget = 1.0; if (!hoverTimer.Enabled) hoverTimer.Start(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) {
        Cursor = Cursors.Default;
        if (hot != -1) { hot = -1; }
        hoverTarget = 0.0; if (!hoverTimer.Enabled) hoverTimer.Start();
        base.OnMouseLeave(e);
    }
    static GraphicsPath Rounded(RectangleF r, float radius) {
        float d = radius * 2f; var p = new GraphicsPath();
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    static Rectangle RPrev { get { return new Rectangle(112, 62, 24, 22); } }
    static Rectangle RPlay { get { return new Rectangle(138, 62, 24, 22); } }
    static Rectangle RNext { get { return new Rectangle(164, 62, 24, 22); } }
    static Rectangle RCollapse { get { return new Rectangle(234, 7, 20, 20); } }
    static Rectangle ROpen { get { return new Rectangle(256, 7, 20, 20); } }
    static Rectangle RGear { get { return new Rectangle(212, 7, 20, 20); } }
    static Rectangle RClose { get { return new Rectangle(278, 7, 20, 20); } }
    static Rectangle RProg { get { return new Rectangle(62, 38, 228, 16); } }
    static readonly Color CloseHoverColor = Color.FromArgb(132, 58, 62);
    int HitTest(int x, int y) {
        if (Collapsed) return x >= 48 ? 8 : 6;
        if (RPrev.Contains(x, y)) return 0;
        if (RPlay.Contains(x, y)) return 1;
        if (RNext.Contains(x, y)) return 2;
        if (RCollapse.Contains(x, y)) return 3;
        if (ROpen.Contains(x, y)) return 4;
        if (RProg.Contains(x, y)) return 5;
        if (RGear.Contains(x, y)) return 7;
        if (RClose.Contains(x, y)) return 8;
        return -1;
    }
    bool MapPoint(int px, int py, out int bx, out int by) {
        double x = px / UiScale - Pad, y = py / UiScale - Pad;
        float vw = Collapsed ? StripW : CardW, vh = Collapsed ? StripH : CardH;
        float hs = 1f + 0.035f * (float)hoverFx;
        bx = (int)Math.Floor((x - vw / 2f) / hs + vw / 2f);
        by = (int)Math.Floor((y - vh / 2f) / hs + vh / 2f);
        return bx >= 0 && by >= 0 && bx < vw && by < vh;
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        int bx, by; MapPoint(e.X, e.Y, out bx, out by);
        int h = HitTest(bx, by);
        Cursor = (h >= 0) ? Cursors.Hand : Cursors.Default;
        if (h != hot) { hot = h; Render(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        if (e.Button == MouseButtons.Left) {
            int bx, by; MapPoint(e.X, e.Y, out bx, out by);
            int h = HitTest(bx, by);
            if (h == 6) { var a = OnCollapseToggle; if (a != null) a(); }
            else if (h == 0 && ButtonsEnabled) { var a = OnPrev; if (a != null) a(); }
            else if (h == 1 && ButtonsEnabled) { var a = OnPlayPause; if (a != null) a(); }
            else if (h == 2 && ButtonsEnabled) { var a = OnNext; if (a != null) a(); }
            else if (h == 3) { var a = OnCollapseToggle; if (a != null) a(); }
            else if (h == 4 && HasMedia) { var a = OnOpenPlayer; if (a != null) a(); }
            else if (h == 5 && ButtonsEnabled) {
                double f = (bx - 62.0) / 228.0; if (f < 0) f = 0; if (f > 1) f = 1;
                var a = OnSeek; if (a != null) a(f);
            }
            else if (h == 7) { var a = OnSettingsToggle; if (a != null) a(); }
            else if (h == 8) { var a = OnClose; if (a != null) a(); }
        }
        base.OnMouseDown(e);
    }
    static void FillRounded(Graphics g, RectangleF r, float radius, Color c) { using (var p = Rounded(r, radius)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
    static void HoverBg(Graphics g, Rectangle r, bool on) { if (on) FillRounded(g, new RectangleF(r.X, r.Y, r.Width, r.Height), 5f, Color.FromArgb(63, 63, 63)); }
    void IconPrev(Graphics g, int cx, int cy, Color c) { using (var b = new SolidBrush(c)) { g.FillRectangle(b, cx - 8, cy - 5, 2, 10); g.FillPolygon(b, new Point[] { new Point(cx + 5, cy - 5), new Point(cx + 5, cy + 5), new Point(cx - 4, cy) }); } }
    void IconNext(Graphics g, int cx, int cy, Color c) { using (var b = new SolidBrush(c)) { g.FillRectangle(b, cx + 6, cy - 5, 2, 10); g.FillPolygon(b, new Point[] { new Point(cx - 5, cy - 5), new Point(cx - 5, cy + 5), new Point(cx + 4, cy) }); } }
    void IconPlay(Graphics g, int cx, int cy, Color c) { using (var b = new SolidBrush(c)) g.FillPolygon(b, new Point[] { new Point(cx - 4, cy - 6), new Point(cx + 6, cy), new Point(cx - 4, cy + 6) }); }
    void IconPause(Graphics g, int cx, int cy, Color c) { using (var b = new SolidBrush(c)) { g.FillRectangle(b, cx - 5, cy - 6, 3, 12); g.FillRectangle(b, cx + 2, cy - 6, 3, 12); } }
    void IconChevronDown(Graphics g, int cx, int cy, Color c) { using (var p = new Pen(c, 1.4f)) { g.DrawLine(p, cx - 4, cy - 2, cx, cy + 2); g.DrawLine(p, cx, cy + 2, cx + 4, cy - 2); } }
    void IconChevronUp(Graphics g, int cx, int cy, Color c) { using (var p = new Pen(c, 1.6f)) { g.DrawLine(p, cx - 5, cy + 2, cx, cy - 3); g.DrawLine(p, cx, cy - 3, cx + 5, cy + 2); } }
    void IconOpen(Graphics g, int cx, int cy, Color c) { using (var p = new Pen(c, 1.4f)) { g.DrawLine(p, cx - 4, cy + 4, cx + 4, cy - 4); g.DrawLine(p, cx - 1, cy - 4, cx + 4, cy - 4); g.DrawLine(p, cx + 4, cy - 4, cx + 4, cy + 1); } }
    void IconGear(Graphics g, int cx, int cy, Color c) {
        using (var b = new SolidBrush(c))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString("\uE713", fIcon, b, new RectangleF(cx - 8, cy - 8, 16, 16), sf);
    }
    void IconClose(Graphics g, int cx, int cy, Color c) {
        using (var p = new Pen(c, 1.5f)) {
            p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
            g.DrawLine(p, cx - 4, cy - 4, cx + 4, cy + 4);
            g.DrawLine(p, cx - 4, cy + 4, cx + 4, cy - 4);
        }
    }

    public void Render() {
        try { RenderCore(); } catch (Exception ex) { LastPaintError = ex.Message; }
    }
    void RenderCore() {
        if (!IsHandleCreated || !Visible) return;
        int w = Width, h = Height;
        if (w <= 1 || h <= 1) return;
        if (buf == null || buf.Width != w || buf.Height != h) {
            if (buf != null) { try { buf.Dispose(); } catch { } }
            buf = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }
        using (Graphics g = Graphics.FromImage(buf)) {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform((float)UiScale, (float)UiScale);

            int vw = Collapsed ? StripW : CardW, vh = Collapsed ? StripH : CardH;
            float gcx = Pad + vw / 2f, gcy = Pad + vh / 2f;
            float hs = 1f + 0.035f * (float)hoverFx;
            g.TranslateTransform(gcx, gcy); g.ScaleTransform(hs, hs); g.TranslateTransform(-gcx, -gcy);

            double fx = hoverFx;
            if (fx > 0.02) {
                for (int i = 9; i >= 1; i--) {
                    float grow = i * 1.0f;
                    double fall = 1.0 - i / 10.0;
                    int a = (int)(27.0 * fx * fall * fall);
                    if (a > 0) using (var gp = Rounded(new RectangleF(Pad - grow, Pad - grow, vw + 2 * grow, vh + 2 * grow), 8f + grow))
                    using (var gb = new SolidBrush(Color.FromArgb(Math.Min(255, a), 195, 155, 190))) g.FillPath(gb, gp);
                }
            }
            g.TranslateTransform(Pad, Pad);

            if (Collapsed) {
                using (var bp = Rounded(new RectangleF(0.5f, 0.5f, StripW - 1f, StripH - 1f), 7f))
                using (var b = new SolidBrush(hot == 6 ? Color.FromArgb(58, 58, 58) : BgColor))
                using (var pen = new Pen(Color.FromArgb((int)(70 + 90 * fx), (int)(70 + 70 * fx), (int)(70 + 90 * fx)), 1f))
                {
                    g.FillPath(b, bp);
                    g.DrawPath(pen, bp);
                }
                HoverBg(g, new Rectangle(16, 2, 20, 20), hot == 6);
                IconChevronUp(g, 26, 12, Color.FromArgb(215, 215, 215));
                if (hot == 8) FillRounded(g, new RectangleF(60, 2, 20, 20), 5f, CloseHoverColor);
                IconClose(g, 70, 12, hot == 8 ? Color.White : Color.FromArgb(215, 215, 215));
                goto done;
            }

            {
                int br = (int)(70 + 90 * fx), bgc = (int)(70 + 70 * fx), bb = (int)(70 + 90 * fx);
                using (var bp = Rounded(new RectangleF(0.5f, 0.5f, CardW - 1f, CardH - 1f), 8f))
                using (var b = new SolidBrush(BgColor))
                using (var pen = new Pen(Color.FromArgb(br, bgc, bb), 1f))
                {
                    g.FillPath(b, bp);
                    g.DrawPath(pen, bp);
                }

                Rectangle cr = new Rectangle(10, 10, 44, 44);
                using (var cp = Rounded(new RectangleF(cr.X, cr.Y, cr.Width, cr.Height), 5f)) {
                    if (Cover != null) {
                        var st = g.Save(); g.SetClip(cp); g.DrawImage(Cover, cr); g.Restore(st);
                    } else {
                        using (var b = new SolidBrush(Color.FromArgb(60, 60, 60))) g.FillPath(b, cp);
                        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        using (var b = new SolidBrush(Color.FromArgb(190, 190, 190)))
                            g.DrawString("\u266A", fNote, b, new RectangleF(cr.X, cr.Y, cr.Width, cr.Height), sf);
                    }
                }

                using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center }) {
                    using (var b = new SolidBrush(Color.White))
                        g.DrawString(HasMedia ? Title : NoMediaText, fTitle, b, new RectangleF(62, 5, 146, 19), sf);
                    using (var b = new SolidBrush(Color.FromArgb(198, 198, 198)))
                        g.DrawString(HasMedia ? Artist : "", fArtist, b, new RectangleF(62, 23, 146, 15), sf);
                }

                using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                using (var sfR = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(Color.FromArgb(190, 190, 190))) {
                    g.DrawString(TimeElapsed, fSmall, b, new RectangleF(62, 48, 110, 12), sfL);
                    g.DrawString(TimeTotal, fSmall, b, new RectangleF(180, 48, 110, 12), sfR);
                }

                FillRounded(g, new RectangleF(62, 44, 228, 3), 1.5f, Color.FromArgb(85, 85, 85));
                double pr = Progress; if (pr < 0) pr = 0; if (pr > 1) pr = 1;
                float fw = (float)Math.Round(228 * pr);
                if (fw > 0) FillRounded(g, new RectangleF(62, 44, Math.Max(fw, 3f), 3), 1.5f, AccentColor);

                bool en = ButtonsEnabled;
                Color ic = en ? Color.White : Color.FromArgb(120, 120, 120);
                HoverBg(g, RPrev, en && hot == 0); IconPrev(g, RPrev.X + 12, RPrev.Y + 11, ic);
                HoverBg(g, RPlay, en && hot == 1); if (IsPlaying) IconPause(g, RPlay.X + 12, RPlay.Y + 11, ic); else IconPlay(g, RPlay.X + 12, RPlay.Y + 11, ic);
                HoverBg(g, RNext, en && hot == 2); IconNext(g, RNext.X + 12, RNext.Y + 11, ic);

                Color tc = Color.FromArgb(200, 200, 200);
                HoverBg(g, RGear, hot == 7 || SettingsMode); IconGear(g, RGear.X + 10, RGear.Y + 10, SettingsMode ? Color.White : tc);
                HoverBg(g, RCollapse, hot == 3); IconChevronDown(g, RCollapse.X + 10, RCollapse.Y + 10, tc);
                HoverBg(g, ROpen, HasMedia && hot == 4); IconOpen(g, ROpen.X + 10, ROpen.Y + 10, HasMedia ? tc : Color.FromArgb(110, 110, 110));
                if (hot == 8) FillRounded(g, new RectangleF(RClose.X, RClose.Y, RClose.Width, RClose.Height), 5f, CloseHoverColor);
                IconClose(g, RClose.X + 10, RClose.Y + 10, hot == 8 ? Color.White : tc);
            }
        done: ;
        }
        Layered.Apply(Handle, buf, Left, Top, VisualOpacity);
    }
}

public class SizePanelForm : System.Windows.Forms.Form {
    // rows: Size slider (0..48), Position (48..96), Step (96..144), Curve (144..192)
    public const int PW = 270, PH = 192;
    public const int PosX0 = 84, PosY0 = 59, PosW = 26, PosH = 26, PosStep = 29;
    public const int StepX0 = 84, StepY0 = 107, StepW = 40, OptH = 26, StepGap = 3;
    public const int CurveX0 = 84, CurveY0 = 155, CurveW = 84, CurveGap = 4;
    public static readonly string[] PosKeys = { "top-left", "top-right", "bottom-right", "bottom-left", "bottom-center", "top-center" };
    public static string[] PosNames = { "top left", "top right", "bottom right", "bottom left", "bottom center", "top center" };
    public static readonly int[] StepVals = { 1, 2, 5, 10 };
    public static readonly string[] CurveKeys = { "windows", "db" };
    public static string[] CurveNames = { "Windows", "dB" };
    public static string LabelSize = "Size", LabelPosition = "Position", LabelStep = "Step", LabelCurve = "Curve";
    public double UiScale = 1.0, MinS = 0.8, MaxS = 1.6;
    public int UiPos = 4;
    public int UiStep = 2;   // volume step in % per key press (one of StepVals)
    public int UiCurve = 0;  // 0 = windows (linear, same as Windows), 1 = db (logarithmic -60..0 dB)
    public Action<double> OnScaleChanged;
    public Action<int> OnPosChanged;
    public Action<int> OnStepChanged;
    public Action<int> OnCurveChanged;
    Font fLabel, fPct, fBtn;
    bool dragging = false;
    int hoverPos = -1, hoverStep = -1, hoverCurve = -1;
    Bitmap buf = null;
    public bool IsDragging { get { return dragging; } }
    public SizePanelForm() {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        Size = new Size(PW, PH);
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        Text = "VoluHUDPanel";
        fLabel = new Font("Segoe UI", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        fPct = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
        fBtn = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x80000; return cp; }
    }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }
    public static int KeyToIndex(string key) {
        if (key == null) return -1;
        string k = key.Trim().ToLowerInvariant();
        for (int i = 0; i < PosKeys.Length; i++) { if (PosKeys[i] == k) return i; }
        return -1;
    }
    public void SetPos(int i) { if (i < 0) i = 0; if (i >= PosKeys.Length) i = PosKeys.Length - 1; UiPos = i; Render(); }
    public static int CurveToIndex(string key) {
        if (key == null) return 0;
        string k = key.Trim().ToLowerInvariant();
        for (int i = 0; i < CurveKeys.Length; i++) { if (CurveKeys[i] == k) return i; }
        return 0;
    }
    public static bool IsValidStep(int pct) {
        for (int i = 0; i < StepVals.Length; i++) { if (StepVals[i] == pct) return true; }
        return false;
    }
    public void SetStep(int pct) { if (!IsValidStep(pct)) pct = 2; UiStep = pct; Render(); }
    public void SetCurve(int i) { if (i < 0) i = 0; if (i >= CurveKeys.Length) i = CurveKeys.Length - 1; UiCurve = i; Render(); }
    public void ResetHover() { hoverPos = -1; hoverStep = -1; hoverCurve = -1; if (Visible) Render(); }
    public void SetScale(double s) { if (s < MinS) s = MinS; if (s > MaxS) s = MaxS; UiScale = s; Render(); }
    static GraphicsPath Rounded(RectangleF r, float radius) {
        float d = radius * 2f; var p = new GraphicsPath();
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    void UpdateFromX(int cx) {
        double f = (cx - 84.0) / 118.0; if (f < 0) f = 0; if (f > 1) f = 1;
        double s = MinS + f * (MaxS - MinS);
        s = Math.Round(s * 20.0) / 20.0;
        if (s < MinS) s = MinS; if (s > MaxS) s = MaxS;
        if (Math.Abs(s - UiScale) > 0.0001) { UiScale = s; Render(); var a = OnScaleChanged; if (a != null) a(s); }
    }
    int HitPos(int x, int y) {
        if (y < PosY0 || y >= PosY0 + PosH) return -1;
        for (int i = 0; i < PosKeys.Length; i++) {
            int bx = PosX0 + i * PosStep;
            if (x >= bx && x < bx + PosW) return i;
        }
        return -1;
    }
    int HitStep(int x, int y) {
        if (y < StepY0 || y >= StepY0 + OptH) return -1;
        for (int i = 0; i < StepVals.Length; i++) {
            int bx = StepX0 + i * (StepW + StepGap);
            if (x >= bx && x < bx + StepW) return i;
        }
        return -1;
    }
    int HitCurve(int x, int y) {
        if (y < CurveY0 || y >= CurveY0 + OptH) return -1;
        for (int i = 0; i < CurveKeys.Length; i++) {
            int bx = CurveX0 + i * (CurveW + CurveGap);
            if (x >= bx && x < bx + CurveW) return i;
        }
        return -1;
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        if (e.Button == MouseButtons.Left) {
            int hp = HitPos(e.X, e.Y);
            int hs = HitStep(e.X, e.Y);
            int hc = HitCurve(e.X, e.Y);
            if (hp >= 0) {
                if (hp != UiPos) { UiPos = hp; Render(); var a = OnPosChanged; if (a != null) a(hp); }
            } else if (hs >= 0) {
                int pct = StepVals[hs];
                if (pct != UiStep) { UiStep = pct; Render(); var a = OnStepChanged; if (a != null) a(pct); }
            } else if (hc >= 0) {
                if (hc != UiCurve) { UiCurve = hc; Render(); var a = OnCurveChanged; if (a != null) a(hc); }
            } else if (e.Y < 52) {
                dragging = true; Capture = true; UpdateFromX(e.X);
            }
        }
        base.OnMouseDown(e);
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        if (dragging) UpdateFromX(e.X);
        int hp = HitPos(e.X, e.Y);
        int hs = HitStep(e.X, e.Y);
        int hc = HitCurve(e.X, e.Y);
        if (hp != hoverPos || hs != hoverStep || hc != hoverCurve) { hoverPos = hp; hoverStep = hs; hoverCurve = hc; Render(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Capture = false; base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) dragging = false; base.OnMouseCaptureChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { Render(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hoverPos = -1; hoverStep = -1; hoverCurve = -1; Render(); base.OnMouseLeave(e); }
    void DrawOption(Graphics g, float bx, float by, float bw, float bh, bool sel, bool hov, string text) {
        Color accent = Color.FromArgb(180, 142, 173);
        RectangleF br = new RectangleF(bx + 0.5f, by + 0.5f, bw - 1f, bh - 1f);
        using (var p = Rounded(br, 6f))
        using (var b = new SolidBrush(sel ? accent : (hov ? Color.FromArgb(68, 68, 68) : Color.FromArgb(54, 54, 54))))
            g.FillPath(b, p);
        if (sel) using (var p = Rounded(br, 6f)) using (var pen = new Pen(Color.FromArgb(214, 184, 208), 1f)) g.DrawPath(pen, p);
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
        using (var b = new SolidBrush(sel ? Color.White : Color.FromArgb(210, 210, 210)))
            g.DrawString(text, fBtn, b, new RectangleF(bx, by, bw, bh), sf);
    }
    public void Render() {
        try { RenderCore(); } catch { }
    }
    void RenderCore() {
        if (!IsHandleCreated || !Visible) return;
        int w = PW, h = PH;
        if (buf == null || buf.Width != w || buf.Height != h) {
            if (buf != null) { try { buf.Dispose(); } catch { } }
            buf = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }
        using (Graphics g = Graphics.FromImage(buf)) {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var bp = Rounded(new RectangleF(0.5f, 0.5f, PW - 1f, PH - 1f), 8f))
            using (var b = new SolidBrush(Color.FromArgb(43, 43, 43)))
            using (var pen = new Pen(Color.FromArgb(76, 76, 76), 1f))
            {
                g.FillPath(b, bp);
                g.DrawPath(pen, bp);
            }
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Color.FromArgb(210, 210, 210)))
                g.DrawString(LabelSize, fLabel, b, new RectangleF(14, 10, 62, 34), sf);

            using (var p = Rounded(new RectangleF(84, 25, 118, 4), 2f))
            using (var b = new SolidBrush(Color.FromArgb(85, 85, 85)))
                g.FillPath(b, p);
            double f = (UiScale - MinS) / (MaxS - MinS); if (f < 0) f = 0; if (f > 1) f = 1;
            float fw = (float)(118 * f);
            if (fw > 0) using (var p = Rounded(new RectangleF(84, 25, Math.Max(fw, 4f), 4), 2f)) using (var b = new SolidBrush(Color.FromArgb(180, 142, 173))) g.FillPath(b, p);
            float cx = 84 + fw; if (cx < 84) cx = 84; if (cx > 202) cx = 202;
            using (var b = new SolidBrush(Color.FromArgb(235, 235, 235))) g.FillEllipse(b, cx - 5, 22, 10, 10);
            using (var b = new SolidBrush(Color.FromArgb(180, 142, 173))) g.FillEllipse(b, cx - 3, 24, 6, 6);

            using (var sfR = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Color.White))
                g.DrawString(((int)Math.Round(UiScale * 100)).ToString() + " %", fPct, b, new RectangleF(208, 10, 50, 34), sfR);

            // divider
            using (var pen = new Pen(Color.FromArgb(62, 62, 62), 1f)) g.DrawLine(pen, 14, 48, PW - 14, 48);

            // position row: label + 6 mini screen buttons (order: top-left, top-right, bottom-right, bottom-left, bottom-center, top-center)
            using (var sf2 = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Color.FromArgb(210, 210, 210)))
                g.DrawString(LabelPosition, fLabel, b, new RectangleF(14, PosY0, 66, PosH), sf2);

            Color accent = Color.FromArgb(180, 142, 173);
            for (int i = 0; i < PosKeys.Length; i++) {
                float bx = PosX0 + i * PosStep, by = PosY0;
                bool sel = (i == UiPos), hov = (i == hoverPos);
                RectangleF br = new RectangleF(bx + 0.5f, by + 0.5f, PosW - 1f, PosH - 1f);
                using (var p = Rounded(br, 6f))
                using (var b = new SolidBrush(sel ? accent : (hov ? Color.FromArgb(68, 68, 68) : Color.FromArgb(54, 54, 54))))
                    g.FillPath(b, p);
                if (sel) using (var p = Rounded(br, 6f)) using (var pen = new Pen(Color.FromArgb(214, 184, 208), 1f)) g.DrawPath(pen, p);

                float sx = bx + 5f, sy = by + 7f, sw = 16f, sh = 11f;
                Color gc = sel ? Color.White : Color.FromArgb(205, 205, 205);
                using (var p = Rounded(new RectangleF(sx, sy, sw, sh), 2f))
                using (var pen = new Pen(gc, 1.4f)) g.DrawPath(pen, p);
                using (var pen = new Pen(sel ? Color.FromArgb(230, 230, 230) : Color.FromArgb(150, 150, 150), 1.2f)) {
                    g.DrawLine(pen, bx + 13f, sy + sh, bx + 13f, sy + sh + 2.5f);
                    g.DrawLine(pen, bx + 10f, sy + sh + 2.5f, bx + 16f, sy + sh + 2.5f);
                }
                float dx, dy;
                switch (i) {
                    case 0: dx = sx + 3.5f; dy = sy + 3.0f; break;
                    case 1: dx = sx + sw - 3.5f; dy = sy + 3.0f; break;
                    case 2: dx = sx + sw - 3.5f; dy = sy + sh - 3.0f; break;
                    case 3: dx = sx + 3.5f; dy = sy + sh - 3.0f; break;
                    case 4: dx = sx + sw / 2f; dy = sy + sh - 3.0f; break;
                    default: dx = sx + sw / 2f; dy = sy + 3.0f; break;
                }
                using (var b = new SolidBrush(sel ? Color.White : accent)) g.FillEllipse(b, dx - 2.0f, dy - 2.0f, 4.0f, 4.0f);
            }

            // divider + volume step row (how much one volume key press moves the volume: 1 / 2 / 5 / 10 %)
            using (var pen = new Pen(Color.FromArgb(62, 62, 62), 1f)) g.DrawLine(pen, 14, 96, PW - 14, 96);
            using (var sf3 = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Color.FromArgb(210, 210, 210)))
                g.DrawString(LabelStep, fLabel, b, new RectangleF(14, StepY0, 66, OptH), sf3);
            for (int i = 0; i < StepVals.Length; i++) {
                float bx = StepX0 + i * (StepW + StepGap);
                DrawOption(g, bx, StepY0, StepW, OptH, StepVals[i] == UiStep, i == hoverStep, StepVals[i].ToString() + " %");
            }

            // divider + volume curve row: Windows (linear, same as Windows) vs dB (logarithmic -60..0 dB)
            using (var pen = new Pen(Color.FromArgb(62, 62, 62), 1f)) g.DrawLine(pen, 14, 144, PW - 14, 144);
            using (var sf4 = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Color.FromArgb(210, 210, 210)))
                g.DrawString(LabelCurve, fLabel, b, new RectangleF(14, CurveY0, 66, OptH), sf4);
            for (int i = 0; i < CurveKeys.Length; i++) {
                float bx = CurveX0 + i * (CurveW + CurveGap);
                DrawOption(g, bx, CurveY0, CurveW, OptH, i == UiCurve, i == hoverCurve, CurveNames[i]);
            }
        }
        Layered.Apply(Handle, buf, Left, Top, 1.0);
    }
}

// VoluHUD's own volume bar (same dark/lavender look as the media card). It follows the chosen screen position
// together with the card and replaces the Windows volume OSD.
public class VolumeBarForm : System.Windows.Forms.Form {
    public const int BarW = 300, BarH = 50, Pad = 14;
    public double UiScale = 1.0;
    public double VisualOpacity = 1.0;
    public float Level = 0.5f;      // slider position 0..1 (curve-mapped to the CoreAudio scalar by the helper)
    public bool Muted = false;
    public bool DbMode = false;     // true -> readout in dB (-60..0 dB), false -> readout in % (Windows/linear curve)
    public Action<double> OnSeek;
    public Action OnToggleMute;

    static readonly Color BgColor = Color.FromArgb(43, 43, 43);
    static readonly Color AccentColor = Color.FromArgb(180, 142, 173);
    static readonly Color MuteHoverColor = Color.FromArgb(120, 58, 62);
    Font fPct, fIcon;
    int hot = -1;
    bool dragging = false;
    double hoverFx = 0.0, hoverTarget = 0.0;
    System.Windows.Forms.Timer hoverTimer;
    Bitmap buf = null;

    public VolumeBarForm() {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        Size = new Size(BarW + 2 * Pad, BarH + 2 * Pad);
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        Text = "VoluHUDVolumeBar";
        fPct = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        fIcon = new Font("Segoe MDL2 Assets", 17f, FontStyle.Regular, GraphicsUnit.Pixel);
        hoverTimer = new System.Windows.Forms.Timer();
        hoverTimer.Interval = 8;
        hoverTimer.Tick += delegate(object s, EventArgs ev) {
            double d = hoverTarget - hoverFx;
            if (Math.Abs(d) < 0.02) { hoverFx = hoverTarget; hoverTimer.Stop(); }
            else hoverFx += d * 0.22;
            Render();
        };
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x80000; return cp; }
    }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }
    public bool IsDragging { get { return dragging; } }
    public void SetScale(double s) {
        if (s < 0.8) s = 0.8; if (s > 1.6) s = 1.6;
        UiScale = s;
        ClientSize = new Size((int)Math.Round((BarW + 2 * Pad) * s), (int)Math.Round((BarH + 2 * Pad) * s));
        Render();
    }
    public void SetState(float level, bool muted) {
        if (level < 0f) level = 0f; if (level > 1f) level = 1f;
        Level = level; Muted = muted;
        if (Visible) Render();
    }
    public void ClearHover() {
        hoverTarget = 0.0; hoverFx = 0.0; hot = -1; dragging = false;
        try { hoverTimer.Stop(); } catch { }
        Cursor = Cursors.Default;
        Render();
    }
    protected override void OnMouseEnter(EventArgs e) { hoverTarget = 1.0; if (!hoverTimer.Enabled) hoverTimer.Start(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) {
        if (!dragging) {
            Cursor = Cursors.Default;
            if (hot != -1) { hot = -1; Render(); }
            hoverTarget = 0.0; if (!hoverTimer.Enabled) hoverTimer.Start();
        }
        base.OnMouseLeave(e);
    }
    static GraphicsPath Rounded(RectangleF r, float radius) {
        float d = radius * 2f; var p = new GraphicsPath();
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    static void FillRounded(Graphics g, RectangleF r, float radius, Color c) { using (var p = Rounded(r, radius)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
    // inner layout is centered inside the 300x50 bar: content spans x=8..292 (margins 8/8), track centered on x=150, everything on y=25
    static Rectangle RSpeaker { get { return new Rectangle(8, 8, 34, 34); } }
    static Rectangle RTrack { get { return new Rectangle(50, 16, 200, 18); } }
    int HitTest(int bx, int by) {
        if (RSpeaker.Contains(bx, by)) return 0;
        if (RTrack.Contains(bx, by)) return 1;
        return -1;
    }
    double LevelFromX(int bx) {
        double f = (bx - 56.0) / 188.0; if (f < 0) f = 0; if (f > 1) f = 1;
        return Math.Round(f * 100.0) / 100.0;
    }
    bool MapPoint(int px, int py, out int bx, out int by) {
        double x = px / UiScale - Pad, y = py / UiScale - Pad;
        float hs = 1f + 0.035f * (float)hoverFx;
        bx = (int)Math.Floor((x - BarW / 2f) / hs + BarW / 2f);
        by = (int)Math.Floor((y - BarH / 2f) / hs + BarH / 2f);
        return bx >= 0 && by >= 0 && bx < BarW && by < BarH;
    }
    void SeekTo(int bx) {
        double f = LevelFromX(bx);
        if (Math.Abs(f - Level) < 0.0001) return;
        var a = OnSeek; if (a != null) a(f);
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        int bx, by; MapPoint(e.X, e.Y, out bx, out by);
        if (dragging) { SeekTo(bx); base.OnMouseMove(e); return; }
        int h = HitTest(bx, by);
        Cursor = (h >= 0) ? Cursors.Hand : Cursors.Default;
        if (h != hot) { hot = h; Render(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        if (e.Button == MouseButtons.Left) {
            int bx, by; MapPoint(e.X, e.Y, out bx, out by);
            int h = HitTest(bx, by);
            if (h == 0) { var a = OnToggleMute; if (a != null) a(); }
            else if (h == 1) { dragging = true; Capture = true; SeekTo(bx); }
        }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        if (dragging) {
            dragging = false; Capture = false;
            int bx, by; MapPoint(e.X, e.Y, out bx, out by);
            hot = HitTest(bx, by);
            Cursor = (hot >= 0) ? Cursors.Hand : Cursors.Default;
            Render();
        }
        base.OnMouseUp(e);
    }
    protected override void OnMouseCaptureChanged(EventArgs e) {
        if (!Capture && dragging) { dragging = false; Render(); }
        base.OnMouseCaptureChanged(e);
    }
    public void Render() {
        try { RenderCore(); } catch { }
    }
    void RenderCore() {
        if (!IsHandleCreated || !Visible) return;
        int w = Width, h = Height;
        if (w <= 1 || h <= 1) return;
        if (buf == null || buf.Width != w || buf.Height != h) {
            if (buf != null) { try { buf.Dispose(); } catch { } }
            buf = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        }
        using (Graphics g = Graphics.FromImage(buf)) {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform((float)UiScale, (float)UiScale);

            float gcx = Pad + BarW / 2f, gcy = Pad + BarH / 2f;
            float hs = 1f + 0.035f * (float)hoverFx;
            g.TranslateTransform(gcx, gcy); g.ScaleTransform(hs, hs); g.TranslateTransform(-gcx, -gcy);

            double fx = hoverFx;
            if (fx > 0.02) {
                for (int i = 9; i >= 1; i--) {
                    float grow = i * 1.0f;
                    double fall = 1.0 - i / 10.0;
                    int a = (int)(27.0 * fx * fall * fall);
                    if (a > 0) using (var gp = Rounded(new RectangleF(Pad - grow, Pad - grow, BarW + 2 * grow, BarH + 2 * grow), 8f + grow))
                    using (var gb = new SolidBrush(Color.FromArgb(Math.Min(255, a), 195, 155, 190))) g.FillPath(gb, gp);
                }
            }
            g.TranslateTransform(Pad, Pad);

            int br = (int)(70 + 90 * fx), bgc = (int)(70 + 70 * fx), bb = (int)(70 + 90 * fx);
            using (var bp = Rounded(new RectangleF(0.5f, 0.5f, BarW - 1f, BarH - 1f), 8f))
            using (var b = new SolidBrush(BgColor))
            using (var pen = new Pen(Color.FromArgb(br, bgc, bb), 1f))
            {
                g.FillPath(b, bp);
                g.DrawPath(pen, bp);
            }

            // speaker / mute button
            if (hot == 0) FillRounded(g, new RectangleF(RSpeaker.X, RSpeaker.Y, RSpeaker.Width, RSpeaker.Height), 6f, Muted ? MuteHoverColor : Color.FromArgb(63, 63, 63));
            else if (Muted) FillRounded(g, new RectangleF(RSpeaker.X, RSpeaker.Y, RSpeaker.Width, RSpeaker.Height), 6f, Color.FromArgb(70, 44, 46));
            Color ic = Muted ? (hot == 0 ? Color.White : Color.FromArgb(235, 110, 115)) : Color.FromArgb(235, 235, 235);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var b = new SolidBrush(ic))
                g.DrawString(Muted ? "\uE74F" : "\uE767", fIcon, b, new RectangleF(RSpeaker.X, RSpeaker.Y, RSpeaker.Width, RSpeaker.Height), sf);

            // track (x 56..244 = centered on 150, y 22..28 = centered on 25)
            FillRounded(g, new RectangleF(56, 22, 188, 6), 3f, Color.FromArgb(85, 85, 85));
            float lv = Level; if (lv < 0f) lv = 0f; if (lv > 1f) lv = 1f;
            float fw = 188f * lv;
            if (fw > 0) FillRounded(g, new RectangleF(56, 22, Math.Max(fw, 3f), 6f), 3f, Muted ? Color.FromArgb(140, 140, 140) : AccentColor);
            float cx = 56f + fw; if (cx < 56f) cx = 56f; if (cx > 244f) cx = 244f;
            using (var b = new SolidBrush(Color.FromArgb(238, 238, 238))) g.FillEllipse(b, cx - 6f, 19f, 12f, 12f);
            using (var b = new SolidBrush(Muted ? Color.FromArgb(150, 150, 150) : AccentColor)) g.FillEllipse(b, cx - 3.6f, 21.4f, 7.2f, 7.2f);

            // value readout (right-aligned at x=292, same 8 px margin as the speaker on the left):
            // "NN %" on the Windows/linear curve, "-NN.N dB" on the logarithmic dB curve
            string valText;
            if (DbMode) {
                double db = -60.0 * (1.0 - lv);
                if (db > -0.05) db = 0.0;
                valText = db.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " dB";
            } else {
                int pct = (int)Math.Round(lv * 100.0);
                valText = pct.ToString() + " %";
            }
            using (var sfR = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Muted ? Color.FromArgb(170, 170, 170) : Color.White))
                g.DrawString(valText, fPct, b, new RectangleF(236, 8, 56, 34), sfR);
        }
        Layered.Apply(Handle, buf, Left, Top, VisualOpacity);
    }
}

"@ -ReferencedAssemblies System.Windows.Forms, System.Drawing

# UI language: Czech on Czech Windows, English everywhere else.
# Override (e.g. for testing or personal preference) with -Lang cs|en or the VOLUHUD_LANG environment variable.
$script:uiLang = ([string]$Lang).Trim().ToLowerInvariant()
if (-not $script:uiLang) { $script:uiLang = ([string]$env:VOLUHUD_LANG).Trim().ToLowerInvariant() }
if ($script:uiLang -ne 'cs' -and $script:uiLang -ne 'en') {
    if ([System.Globalization.CultureInfo]::InstalledUICulture.TwoLetterISOLanguageName -eq 'cs') { $script:uiLang = 'cs' } else { $script:uiLang = 'en' }
}
if ($script:uiLang -eq 'cs') {
    [MediaCardForm]::NoMediaText = 'Nic se nepřehrává'
    [SizePanelForm]::PosNames = [string[]]@('vlevo nahoře', 'vpravo nahoře', 'vpravo dole', 'vlevo dole', 'uprostřed dole', 'uprostřed nahoře')
    [SizePanelForm]::LabelSize = 'Velikost'
    [SizePanelForm]::LabelPosition = 'Poloha'
    [SizePanelForm]::LabelStep = 'Krok'
    [SizePanelForm]::LabelCurve = 'Křivka'
    [SizePanelForm]::CurveNames = [string[]]@('Windows', 'dB')
}

[CardNative]::SetProcessDPIAware() | Out-Null
[CardNative]::timeBeginPeriod(1) | Out-Null
try {
    if (-not [MediaKeys]::Install()) { throw 'SetWindowsHookEx failed' }
} catch { Log ("media key hook install error: " + $_.Exception.Message) }

$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
$script:winrtTimeouts = 0
function Await($WinRtTask, $ResultType, [int]$TimeoutMs = 250) {
    $asTask = $asTaskGeneric.MakeGenericMethod($ResultType)
    $netTask = $asTask.Invoke($null, @($WinRtTask))
    if (-not $netTask.Wait($TimeoutMs)) {
        $script:winrtTimeouts++
        Log ("winrt timeout ({0})" -f $ResultType.Name)
        return $null
    }
    return $netTask.Result
}
function Format-Time([long]$ticks) {
    if ($ticks -lt 0) { $ticks = 0 }
    $ts = [TimeSpan]::FromTicks($ticks)
    if ($ts.TotalHours -ge 1) { return ("{0}:{1:00}:{2:00}" -f [int]$ts.TotalHours, $ts.Minutes, $ts.Seconds) }
    return ("{0}:{1:00}" -f [int]$ts.TotalMinutes, $ts.Seconds)
}

$null = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType=WindowsRuntime]
$null = [Windows.Storage.Streams.IRandomAccessStreamWithContentType, Windows.Storage.Streams, ContentType=WindowsRuntime]
$null = [Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType=WindowsRuntime]

$script:sw = [System.Diagnostics.Stopwatch]::StartNew()
$script:refresh = 60
try {
    $vc = Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object { $_.CurrentRefreshRate -gt 0 } | Select-Object -First 1
    if ($vc) { $r = [int]$vc.CurrentRefreshRate; if ($r -ge 30 -and $r -le 360) { $script:refresh = $r } }
} catch { }
$script:frameMs = 1000.0 / $script:refresh
$script:lastFrameMs = -1000.0

$script:mgr = $null
try { $script:mgr = Await ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]::RequestAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]) 1500 } catch { Log "SMTC manager error: $($_.Exception.Message)" }

$script:card = New-Object MediaCardForm
$script:panel = New-Object SizePanelForm
$script:vol = New-Object VolumeBarForm
$script:pump = New-Object PumpForm
$script:activeSession = $null
$script:lastPlayAppId = ''
$script:lastMedia = @{ HasData = $false; Title = ''; Artist = ''; AppId = ''; CoverKey = ''; Cover = $null; Progress = 0.0; TimeElapsed = '0:00'; TimeTotal = '0:00'; IsPlaying = $false }
$script:tlStart = [long]0; $script:tlEnd = [long]0; $script:basePos = [long]0; $script:baseStamp = [long]0; $script:playing = $false
$script:lastTotalTicks = [long]-1; $script:lastPlayState = $null

# animation state
$script:wasVis = $false
$script:cardShown = $false
$script:collapsed = $false
$script:opacity = 0.0
$script:fadeStart = 0.0
$script:fadeFrom = 0.0
$script:fadeMode = 0   # 0 steady, 1 fade-in, 2 fade-out hide, 3 fade-out toggle
$script:visualX = 0.0
$script:visualY = 0.0
$script:exitY0 = 0.0
$script:animFrames = 0
$script:lastProgressPaint = 0.0
$script:lastRefresh = 0.0
$script:tickAll = 0
$script:quick1 = 0.0
$script:quick2 = 0.0
$script:panelShown = $false
$script:scale = 1.0
$script:positionKey = 'bottom-center'
$script:positionIdx = 4
$script:hoverHoldUntil = 0.0
$script:forceUntil = 0.0
$script:dismissed = $false
$script:dismissedAt = 0.0
$script:restLeft = 0; $script:restTop = 0; $script:restRight = 0; $script:restBottom = 0; $script:restCx = 0
$script:restValid = $false
$script:lastWant = $null
$script:lastVis = $false
$script:lastHeld = $false
$script:leaveUntil = 0.0
$script:leaveLinger = 1400.0
# own volume bar state (replaces the Windows volume OSD; follows the chosen screen position together with the card)
$script:volActive = $false
$script:volUntil = 0.0
$script:volShowTime = 2000.0
$script:volKeepAlive = 1400.0
$script:volShown = $false
$script:volFadeMode = 0   # 0 steady, 1 fade-in, 2 fade-out hide
$script:volFadeStart = 0.0
$script:volFadeFrom = 0.0
$script:volOpacity = 0.0
$script:volVisualX = 0.0
$script:volVisualY = 0.0
$script:volAnimFrames = 0
$script:volLevel = -1.0
$script:volMute = $false
$script:volStep = 2        # % of slider range per volume-key press: 1, 2, 5 or 10
$script:volCurve = 'windows'  # 'windows' = linear scalar (same curve as Windows), 'db' = logarithmic -60..0 dB
$script:volInit = $false
$script:nextVolPoll = 0.0
$script:lastVolLogAt = -1000.0
$script:settingsDir = Join-Path $env:APPDATA 'VoluHUD'
$script:settingsFile = Join-Path $script:settingsDir 'settings.ini'
$script:regKey = 'Software\VoluHUD'
# legacy locations of the pre-VoluHUD helper (read-only fallback, so upgrades keep the user's scale/position)
$script:legacySettingsFile = Join-Path (Join-Path $env:APPDATA 'Volume2MediaHelper') 'settings.ini'
$script:legacyRegKey = 'Software\Volume2MediaHelper'

function Normalize-PositionKey([string]$k) {
    if (-not $k) { return $null }
    $t = $k.Trim().ToLowerInvariant()
    foreach ($x in [SizePanelForm]::PosKeys) { if ([string]$x -eq $t) { return $t } }
    return $null
}
function Normalize-CurveKey([string]$k) {
    if (-not $k) { return $null }
    $t = $k.Trim().ToLowerInvariant()
    foreach ($x in [SizePanelForm]::CurveKeys) { if ([string]$x -eq $t) { return $t } }
    return $null
}
# Slider position p (0..1, what the bar shows) <-> CoreAudio master volume scalar s (0..1 linear amplitude):
#   windows: s = p                     (same response as Windows: 50 % = 0.5 amplitude)
#   db:      p is linear in decibels, -60 dB at 0 % .. 0 dB at 100 %  ->  s = 10^(-60*(1-p)/20)
function Volume-PositionFromScalar([double]$s) {
    if ($s -le 0.0) { return 0.0 }
    if ($s -ge 1.0) { return 1.0 }
    if ($script:volCurve -eq 'db') {
        $p = 1.0 + (20.0 * [Math]::Log10($s)) / 60.0
        if ($p -lt 0.0) { $p = 0.0 }
        if ($p -gt 1.0) { $p = 1.0 }
        return $p
    }
    return $s
}
function Volume-ScalarFromPosition([double]$p) {
    if ($p -le 0.0) { return 0.0 }
    if ($p -ge 1.0) { return 1.0 }
    if ($script:volCurve -eq 'db') {
        return [Math]::Pow(10.0, (-60.0 * (1.0 - $p)) / 20.0)
    }
    return $p
}
function Get-VolumeReadout([double]$p) {
    if ($script:volCurve -eq 'db') {
        $db = -60.0 * (1.0 - $p)
        if ($db -gt -0.05) { $db = 0.0 }
        return ($db.ToString('0.0', [System.Globalization.CultureInfo]::InvariantCulture) + ' dB')
    }
    return ('{0:N0} %' -f ($p * 100.0))
}
function Update-VolumeBar([double]$scalar, [bool]$mute) {
    $script:vol.DbMode = ($script:volCurve -eq 'db')
    $p = Volume-PositionFromScalar $scalar
    try { $script:vol.SetState([single]$p, [bool]$mute) } catch { }
    return $p
}
function Read-SettingsFileFrom([string]$path) {
    $res = @{}
    try {
        if ($path -and (Test-Path -LiteralPath $path)) {
            foreach ($line in @(Get-Content -LiteralPath $path -ErrorAction SilentlyContinue)) {
                if ($line -match '^\s*Scale\s*=\s*(.+?)\s*$') {
                    $v = 0.0
                    if ([double]::TryParse($Matches[1], [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$v)) {
                        if ($v -ge 0.8 -and $v -le 1.6) { $res['scale'] = [double]$v }
                    }
                } elseif ($line -match '^\s*Position\s*=\s*(.+?)\s*$') {
                    $pk = Normalize-PositionKey $Matches[1]
                    if ($pk) { $res['position'] = $pk }
                } elseif ($line -match '^\s*Step\s*=\s*(.+?)\s*$') {
                    $sv = 0
                    if ([int]::TryParse($Matches[1], [ref]$sv) -and [SizePanelForm]::IsValidStep($sv)) { $res['step'] = $sv }
                } elseif ($line -match '^\s*Curve\s*=\s*(.+?)\s*$') {
                    $ck = Normalize-CurveKey $Matches[1]
                    if ($ck) { $res['curve'] = $ck }
                }
            }
        }
    } catch { }
    return $res
}
function Read-SettingsFile {
    $res = Read-SettingsFileFrom $script:settingsFile
    if (-not (Test-Path -LiteralPath $script:settingsFile)) {
        $old = Read-SettingsFileFrom $script:legacySettingsFile
        foreach ($k in $old.Keys) { $res[$k] = $old[$k] }
    }
    return $res
}
function Read-SettingsRegistryFrom([string]$name) {
    $res = @{}
    try {
        $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($name)
        if ($k) {
            $raw = $k.GetValue('Scale')
            if ($null -ne $raw) {
                $v = 0.0
                if ([double]::TryParse([string]$raw, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$v)) {
                    if ($v -ge 0.8 -and $v -le 1.6) { $res['scale'] = [double]$v }
                }
            }
            $rawP = $k.GetValue('Position')
            if ($null -ne $rawP) {
                $pk = Normalize-PositionKey ([string]$rawP)
                if ($pk) { $res['position'] = $pk }
            }
            $rawS = $k.GetValue('Step')
            if ($null -ne $rawS) {
                $sv = 0
                if ([int]::TryParse([string]$rawS, [ref]$sv) -and [SizePanelForm]::IsValidStep($sv)) { $res['step'] = $sv }
            }
            $rawC = $k.GetValue('Curve')
            if ($null -ne $rawC) {
                $ck = Normalize-CurveKey ([string]$rawC)
                if ($ck) { $res['curve'] = $ck }
            }
            $k.Close()
        }
    } catch { }
    return $res
}
function Read-SettingsRegistry {
    $res = Read-SettingsRegistryFrom $script:regKey
    if ($res.Count -eq 0) {
        $old = Read-SettingsRegistryFrom $script:legacyRegKey
        foreach ($k in $old.Keys) { $res[$k] = $old[$k] }
    }
    return $res
}
function Save-Settings {
    $inv = [System.Globalization.CultureInfo]::InvariantCulture
    $str = $script:scale.ToString('F2', $inv)
    $pos = [string]$script:positionKey
    $stepStr = [string]$script:volStep
    $curveStr = [string]$script:volCurve
    try {
        if (-not (Test-Path -LiteralPath $script:settingsDir)) { New-Item -ItemType Directory -Path $script:settingsDir -Force | Out-Null }
        $tmp = $script:settingsFile + '.tmp'
        [System.IO.File]::WriteAllText($tmp, ("Scale=" + $str + "`r`nPosition=" + $pos + "`r`nStep=" + $stepStr + "`r`nCurve=" + $curveStr + "`r`n"), (New-Object System.Text.UTF8Encoding($false)))
        if (Test-Path -LiteralPath $script:settingsFile) { [System.IO.File]::Delete($script:settingsFile) }
        [System.IO.File]::Move($tmp, $script:settingsFile)
    } catch { }
    try {
        $k = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($script:regKey)
        if ($k) {
            $k.SetValue('Scale', $str, [Microsoft.Win32.RegistryValueKind]::String)
            $k.SetValue('Position', $pos, [Microsoft.Win32.RegistryValueKind]::String)
            $k.SetValue('Step', $stepStr, [Microsoft.Win32.RegistryValueKind]::String)
            $k.SetValue('Curve', $curveStr, [Microsoft.Win32.RegistryValueKind]::String)
            $k.Close()
        }
    } catch { }
}

$setFile = Read-SettingsFile
$setReg = Read-SettingsRegistry
if ($setFile.ContainsKey('scale')) { $script:scale = [double]$setFile['scale'] }
elseif ($setReg.ContainsKey('scale')) { $script:scale = [double]$setReg['scale'] }
if ($setFile.ContainsKey('position')) { $script:positionKey = [string]$setFile['position'] }
elseif ($setReg.ContainsKey('position')) { $script:positionKey = [string]$setReg['position'] }
if ($setFile.ContainsKey('step')) { $script:volStep = [int]$setFile['step'] }
elseif ($setReg.ContainsKey('step')) { $script:volStep = [int]$setReg['step'] }
if ($setFile.ContainsKey('curve')) { $script:volCurve = [string]$setFile['curve'] }
elseif ($setReg.ContainsKey('curve')) { $script:volCurve = [string]$setReg['curve'] }
if (-not [SizePanelForm]::IsValidStep($script:volStep)) { $script:volStep = 2 }
$ckNow = Normalize-CurveKey $script:volCurve
if ($ckNow) { $script:volCurve = $ckNow } else { $script:volCurve = 'windows' }
$script:positionIdx = [SizePanelForm]::KeyToIndex($script:positionKey)
if ($script:positionIdx -lt 0) { $script:positionIdx = 4; $script:positionKey = 'bottom-center' }
$script:card.SetScale($script:scale)
$script:panel.SetScale($script:scale)
$script:panel.SetPos($script:positionIdx)
$script:panel.SetStep($script:volStep)
$script:panel.SetCurve([SizePanelForm]::CurveToIndex($script:volCurve))
$script:vol.SetScale($script:scale)
$script:vol.DbMode = ($script:volCurve -eq 'db')
# make sure both stores (settings.ini in %APPDATA% + HKCU backup) hold the values, so updates/restarts never reset them
Save-Settings
Log ("settings: scale={0:P0}, position={1}, step={2}%, curve={3}, lang={4}" -f $script:scale, $script:positionKey, $script:volStep, $script:volCurve, $script:uiLang)
function Request-QuickRefresh {
    $n = $script:sw.Elapsed.TotalMilliseconds
    $script:quick1 = $n + 200.0
    $script:quick2 = $n + 650.0
}
function Hide-SettingsPanel {
    if ($script:panelShown) {
        $script:panelShown = $false
        try { $script:panel.Hide() } catch { }
        $script:card.SettingsMode = $false
        try { $script:card.Render() } catch { }
    }
}
function Get-GroupPos {
    # Layout of the helper's own volume bar + media card for the chosen screen position.
    # Returns (vx, vy, cx, cy) = window top-left corners of the volume bar and of the card.
    # top-*:    volume bar at the very top, media card right below it
    # bottom-*: volume bar at the very bottom, media card right above it
    # (both windows carry Pad*scale px of transparent padding around the visible content)
    $s = [double]$script:scale
    $pad = [MediaCardForm]::Pad * $s
    $barVh = [VolumeBarForm]::BarH * $s
    $cardVh = $(if ($script:collapsed) { [MediaCardForm]::StripH } else { [MediaCardForm]::CardH }) * $s
    $vw = [double]$script:vol.Width; $vh = [double]$script:vol.Height
    $cw = [double]$script:card.Width; $ch = [double]$script:card.Height
    $wa = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $m = 16.0
    $gap = if ($script:collapsed) { 0.0 } else { 10.0 * $s }
    $isTop = $script:positionKey -like 'top-*'
    $vx = 0.0
    switch ($script:positionKey) {
        'top-left'     { $vx = $wa.Left + $m - $pad }
        'bottom-left'  { $vx = $wa.Left + $m - $pad }
        'top-right'    { $vx = $wa.Right - $m + $pad - $vw }
        'bottom-right' { $vx = $wa.Right - $m + $pad - $vw }
        default        { $vx = $wa.Left + ($wa.Width - $vw) / 2.0 }
    }
    if ($isTop) {
        $vy = $wa.Top + $m - $pad
        $cy = $vy + $barVh + $gap
    } else {
        $vy = $wa.Bottom - $m - $pad - $barVh
        $cy = $vy - $gap - $cardVh
    }
    $cx = $vx + ($vw - $cw) / 2.0
    return @([double][Math]::Round($vx), [double][Math]::Round($vy), [double][Math]::Round($cx), [double][Math]::Round($cy))
}
function Get-CardPos {
    $gp = Get-GroupPos
    return @($gp[2], $gp[3])
}
function Get-PanelPos {
    $padPx = [int][Math]::Round([MediaCardForm]::Pad * $script:scale)
    $wa = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $pcx = $script:card.Location.X + ($script:card.Width - $script:panel.Width) / 2.0
    $above = $script:card.Location.Y + $padPx - 8 - $script:panel.Height
    $below = $script:card.Location.Y + $script:card.Height - $padPx + 8
    if ($script:positionKey -like 'top-*') {
        # top positions: the volume bar sits above the card, so the panel always goes below the card
        $pcy = $below
    } elseif ($above -ge ($wa.Top + 8)) {
        $pcy = $above
    } else {
        $pcy = $below
    }
    if ($pcx -lt ($wa.Left + 8)) { $pcx = $wa.Left + 8 }
    elseif ($pcx -gt ($wa.Right - $script:panel.Width - 8)) { $pcx = $wa.Right - $script:panel.Width - 8 }
    if ($pcy -lt ($wa.Top + 8)) { $pcy = $wa.Top + 8 }
    elseif ($pcy -gt ($wa.Bottom - $script:panel.Height - 8)) { $pcy = $wa.Bottom - $script:panel.Height - 8 }
    return @([int][Math]::Round($pcx), [int][Math]::Round($pcy))
}
function Test-PointerInHotArea([int]$x, [int]$y) {
    try {
        $s = [double]$script:scale
        $padPx = [int][Math]::Round([MediaCardForm]::Pad * $s)
        $mvw = if ($script:collapsed) { 96 } else { 300 }
        $mvh = if ($script:collapsed) { 24 } else { 90 }
        $cl = $script:card.Left + $padPx - 4; $ct = $script:card.Top + $padPx - 4
        $cr = $cl + $mvw * $s + 8; $cb = $ct + $mvh * $s + 8
        if ($x -ge $cl -and $x -lt $cr -and $y -ge $ct -and $y -lt $cb) { return $true }
        if ($script:panelShown) {
            $pl = $script:panel.Left; $pt = $script:panel.Top
            if ($x -ge $pl -and $x -lt ($pl + $script:panel.Width) -and $y -ge $pt -and $y -lt ($pt + $script:panel.Height)) { return $true }
        }
        if ($script:volShown) {
            # over the helper's own volume bar (visible area)
            $vl = $script:vol.Left + $padPx - 4; $vt = $script:vol.Top + $padPx - 4
            $vr = $vl + 300 * $s + 8; $vb = $vt + 50 * $s + 8
            if ($x -ge $vl -and $x -lt $vr -and $y -ge $vt -and $y -lt $vb) { return $true }
            # narrow gap between the card and the volume bar (expanded card has the same virtual width as the bar)
            if (-not $script:collapsed) {
                $gy1 = [Math]::Min($ct, $vt); $gy2 = [Math]::Max($cb, $vb)
                if ($x -ge $cl -and $x -lt $cr -and $y -ge $gy1 -and $y -lt $gy2) { return $true }
            }
        }
    } catch { }
    return $false
}
function Get-HoverHeld([double]$now) {
    try {
        if (-not $script:cardShown) { return $false }
        if ($script:dismissed) { return $false }
        if ($script:panelShown -and $script:panel.IsDragging) { return $true }
        if ($script:volShown -and $script:vol.IsDragging) { return $true }
        if ($now -lt $script:hoverHoldUntil) { return $true }
        $p = [System.Windows.Forms.Cursor]::Position
        if (Test-PointerInHotArea $p.X $p.Y) { return $true }
    } catch { }
    return $false
}
$script:aumidCache = @{}
function Resolve-AumidToExe([string]$aumid) {
    if (-not $aumid) { return $null }
    if ($script:aumidCache.ContainsKey($aumid)) { return $script:aumidCache[$aumid] }
    $res = $null
    try {
        $shell = New-Object -ComObject Shell.Application
        $dirs = @((Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'), (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'))
        foreach ($d in $dirs) {
            if ($res -or -not (Test-Path -LiteralPath $d)) { continue }
            $stack = New-Object System.Collections.Stack
            $stack.Push($d)
            while ($stack.Count -gt 0 -and -not $res) {
                $cur = [string]$stack.Pop()
                $folder = $null
                try { $folder = $shell.NameSpace($cur) } catch { }
                if (-not $folder) { continue }
                foreach ($item in @($folder.Items())) {
                    try {
                        if ($item.IsFolder) { $stack.Push([string]$item.Path); continue }
                        if ($item.IsLink) {
                            $am = [string]$item.ExtendedProperty('System.AppUserModel.ID')
                            if ($am -eq $aumid) {
                                $link = $item.GetLink
                                $lp = [string]$link.Path
                                if ($lp) { $res = $lp; break }
                            }
                        }
                    } catch { }
                }
            }
        }
    } catch { }
    $script:aumidCache[$aumid] = $res
    return $res
}
function Get-WindowForProcessName([string]$procName) {
    if (-not $procName -or $procName.Length -lt 2) { return [IntPtr]::Zero }
    try {
        $list = @(Get-Process -Name $procName -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 })
        if ($list.Count -gt 0) {
            $fg = [CardNative]::GetForegroundWindow()
            foreach ($pr in $list) { if ($pr.MainWindowHandle -eq $fg) { return [IntPtr]$pr.MainWindowHandle } }
            return [IntPtr]$list[0].MainWindowHandle
        }
    } catch { }
    return [IntPtr]::Zero
}
function Get-PlayerWindow {
    $appId = ''
    if ($script:activeSession) { try { $appId = [string]$script:activeSession.SourceAppUserModelId } catch { } }
    if (-not $appId) { $appId = [string]$script:lastPlayAppId }
    # 1) AUMID that directly contains the process name (e.g. "Spotify.exe", "Chrome", packaged "App!Name")
    if ($appId) {
        $cands = @($appId)
        if ($appId -match '!') { $cands += ($appId -split '!')[0]; $cands += ($appId -split '!')[-1] }
        foreach ($c in $cands) {
            $n = [string]$c
            if ($n -match '\\') { $n = ($n -split '\\')[-1] }
            $n = $n -replace '\.exe$', ''
            if ($n.Length -ge 3 -and $n -notmatch '^[0-9A-Fa-f]{16,}$') {
                $h = Get-WindowForProcessName $n
                if ($h -ne [IntPtr]::Zero) { return $h }
            }
        }
    }
    # 2) hashed AUMID (LibreWolf/Firefox, Edge, ...): resolve through the Start Menu shortcut that carries that AppUserModel.ID
    if ($appId) {
        $exe = Resolve-AumidToExe $appId
        if ($exe) {
            $n2 = [System.IO.Path]::GetFileNameWithoutExtension($exe)
            $h = Get-WindowForProcessName $n2
            if ($h -ne [IntPtr]::Zero) { return $h }
        }
    }
    # 3) fallback: the process that is actually producing sound right now -> its window (or a window of the same exe)
    try {
        foreach ($apid in @([AudioProbe]::ActiveAudioPids())) {
            $pr = Get-Process -Id ([int]$apid) -ErrorAction SilentlyContinue
            if (-not $pr) { continue }
            if ($pr.MainWindowHandle -ne 0) { return [IntPtr]$pr.MainWindowHandle }
            $h = Get-WindowForProcessName $pr.ProcessName
            if ($h -ne [IntPtr]::Zero) { return $h }
        }
    } catch { }
    # 4) last resort: a visible window whose title contains the media title
    try {
        $t = [string]$script:lastMedia.Title
        if ($t.Length -ge 6) {
            if ($t.Length -gt 24) { $t = $t.Substring(0, 24) }
            $h = [CardNative]::FindWindowByTitlePart($t.Trim())
            if ($h -ne [IntPtr]::Zero) { return $h }
        }
    } catch { }
    return [IntPtr]::Zero
}

$script:card.OnPrev = [Action] { $s = $script:activeSession; if ($s) { try { $ok = Await ($s.TrySkipPreviousAsync()) ([bool]) 300; if ($ok) { Request-QuickRefresh } } catch { } } }
$script:card.OnPlayPause = [Action] {
    $s = $script:activeSession
    if ($s) {
        try {
            $ok = Await ($s.TryTogglePlayPauseAsync()) ([bool]) 300
            if ($ok) {
                $nowTick = [System.Diagnostics.Stopwatch]::GetTimestamp()
                $pos = $script:basePos
                if ($script:playing) { $pos += [long](($nowTick - $script:baseStamp) * 10000000.0 / [System.Diagnostics.Stopwatch]::Frequency) }
                if ($script:tlEnd -gt $script:tlStart -and $pos -gt $script:tlEnd) { $pos = $script:tlEnd }
                $script:basePos = $pos; $script:baseStamp = $nowTick
                $script:playing = -not $script:playing
                $script:card.IsPlaying = $script:playing
                $script:card.Render()
                Request-QuickRefresh
                Log ("click playpause -> playing={0}" -f $script:playing)
            }
        } catch { }
    }
}
$script:card.OnNext = [Action] { $s = $script:activeSession; if ($s) { try { $ok = Await ($s.TrySkipNextAsync()) ([bool]) 300; if ($ok) { Request-QuickRefresh } } catch { } } }
$script:card.OnSeek = [Action[double]] {
    param($f)
    $s = $script:activeSession
    if ($s -and $script:tlEnd -gt $script:tlStart) {
        try {
            $ticks = [long]($script:tlStart + $f * ($script:tlEnd - $script:tlStart))
            Await ($s.TryChangePlaybackPositionAsync($ticks)) ([bool]) | Out-Null
            $script:basePos = $ticks; $script:baseStamp = [System.Diagnostics.Stopwatch]::GetTimestamp()
            Request-QuickRefresh
            Log "click seek $f"
        } catch { }
    }
}
$script:vol.OnSeek = [Action[double]] {
    param($f)
    try {
        # f is the slider position (0..1); the curve maps it to the CoreAudio scalar
        if ($f -lt 0.0) { $f = 0.0 }; if ($f -gt 1.0) { $f = 1.0 }
        $now = $script:sw.Elapsed.TotalMilliseconds
        $scalar = Volume-ScalarFromPosition $f
        if ($script:volMute) { [VolumeProbe]::SetMute($false) | Out-Null; $script:volMute = $false }
        [VolumeProbe]::Set([single]$scalar) | Out-Null
        $script:volLevel = [double]$scalar
        $script:vol.DbMode = ($script:volCurve -eq 'db')
        $script:vol.SetState([single]$f, $false)
        $script:volActive = $true
        $script:volUntil = $now + $script:volShowTime
        $script:hoverHoldUntil = $now + 1500.0
        if (($now - $script:lastVolLogAt) -gt 150.0) {
            $script:lastVolLogAt = $now
            Log ("volume slider -> {0} (scalar {1:F3})" -f (Get-VolumeReadout $f), $scalar)
        }
    } catch { Log ("volume slider error: " + $_.Exception.Message) }
}
$script:vol.OnToggleMute = [Action] {
    try {
        $now = $script:sw.Elapsed.TotalMilliseconds
        $m = -not $script:volMute
        [VolumeProbe]::SetMute($m) | Out-Null
        $script:volMute = $m
        $lv = if ($script:volLevel -lt 0.0) { 0.0 } else { $script:volLevel }
        $script:vol.DbMode = ($script:volCurve -eq 'db')
        $script:vol.SetState([single](Volume-PositionFromScalar $lv), [bool]$m)
        $script:volActive = $true
        $script:volUntil = $now + $script:volShowTime
        $script:hoverHoldUntil = $now + 1500.0
        Log ("volume mute -> {0}" -f $m)
    } catch { Log ("volume mute error: " + $_.Exception.Message) }
}
$script:card.OnOpenPlayer = [Action] {
    try {
        $h = Get-PlayerWindow
        if ($h -ne [IntPtr]::Zero) { [CardNative]::OpenWindow($h); Log ("click open player -> hwnd=0x{0:X}" -f $h.ToInt64()) }
        else { Log 'click open player -> no window found' }
    } catch { Log ("click open player error: " + $_.Exception.Message) }
}
$script:card.OnCollapseToggle = [Action] {
    try {
        Hide-SettingsPanel
        if ($script:cardShown -and $script:fadeMode -ne 3) {
            $script:fadeFrom = $script:opacity
            $script:fadeStart = $script:sw.Elapsed.TotalMilliseconds
            $script:fadeMode = 3
            $script:animFrames = 0
            Log ("toggle collapse requested; now collapsed={0}" -f $script:collapsed)
        }
    } catch { }
}
$script:card.OnSettingsToggle = [Action] {
    try {
        if (-not $script:cardShown -or $script:collapsed) { return }
        if ($script:panelShown) { Hide-SettingsPanel; Log 'settings panel hidden' }
        else {
            $script:panel.SetScale($script:scale)
            $script:panel.SetPos($script:positionIdx)
            $script:panel.SetStep($script:volStep)
            $script:panel.SetCurve([SizePanelForm]::CurveToIndex($script:volCurve))
            $script:panel.ResetHover()
            $script:panelShown = $true
            $script:card.SettingsMode = $true
            $script:card.Render()
            $pp = Get-PanelPos
            $script:panel.Location = New-Object System.Drawing.Point -ArgumentList ([int]$pp[0]), ([int]$pp[1])
            $script:panel.Show()
            $script:panel.Render()
            $script:panel.TopMost = $false; $script:panel.TopMost = $true
            [CardNative]::AssertTopMost($script:panel.Handle)
            Log 'settings panel shown'
        }
    } catch { }
}
$script:panel.OnScaleChanged = [Action[double]] {
    param($s)
    try {
        $script:scale = $s
        $script:card.SetScale($s)
        $script:vol.SetScale($s)
        $script:hoverHoldUntil = $script:sw.Elapsed.TotalMilliseconds + 1500.0
        Save-Settings
        Log ("scale -> {0:P0}" -f $s)
    } catch { }
}
$script:panel.OnPosChanged = [Action[int]] {
    param($i)
    try {
        if ($i -lt 0 -or $i -ge [SizePanelForm]::PosKeys.Length) { return }
        $script:positionIdx = $i
        $script:positionKey = [string][SizePanelForm]::PosKeys[$i]
        $script:hoverHoldUntil = $script:sw.Elapsed.TotalMilliseconds + 1500.0
        try { $script:panel.ResetHover() } catch { }
        Save-Settings
        Log ("position -> {0} ({1})" -f $script:positionKey, [SizePanelForm]::PosNames[$i])
    } catch { }
}
$script:panel.OnStepChanged = [Action[int]] {
    param($pct)
    try {
        if (-not [SizePanelForm]::IsValidStep($pct)) { return }
        $script:volStep = [int]$pct
        $script:hoverHoldUntil = $script:sw.Elapsed.TotalMilliseconds + 1500.0
        try { $script:panel.ResetHover() } catch { }
        Save-Settings
        Log ("volume step -> {0}%" -f $pct)
    } catch { }
}
$script:panel.OnCurveChanged = [Action[int]] {
    param($i)
    try {
        if ($i -lt 0 -or $i -ge [SizePanelForm]::CurveKeys.Length) { return }
        $script:volCurve = [string][SizePanelForm]::CurveKeys[$i]
        $script:vol.DbMode = ($script:volCurve -eq 'db')
        $script:hoverHoldUntil = $script:sw.Elapsed.TotalMilliseconds + 1500.0
        try { $script:panel.ResetHover() } catch { }
        Save-Settings
        $lvNow = if ($script:volLevel -lt 0.0) { 0.0 } else { $script:volLevel }
        $pNow = Volume-PositionFromScalar $lvNow
        $script:vol.DbMode = ($script:volCurve -eq 'db')
        $script:vol.SetState([single]$pNow, [bool]$script:volMute)
        Log ("volume curve -> {0} (now {1}, scalar {2:F3})" -f $script:volCurve, (Get-VolumeReadout $pNow), $lvNow)
    } catch { }
}
$script:card.OnClose = [Action] {
    try {
        # the X button closes everything right away: our card, the settings panel and the helper's volume bar (no waiting for the auto-hide timer)
        Hide-SettingsPanel
        $script:forceUntil = 0.0; $script:leaveUntil = 0.0; $script:hoverHoldUntil = 0.0
        $script:dismissed = $true
        $script:dismissedAt = $script:sw.Elapsed.TotalMilliseconds
        $script:opacity = 0.0; $script:fadeMode = 0; $script:animFrames = 0
        $script:quick1 = 0.0; $script:quick2 = 0.0
        $script:card.VisualOpacity = 0.0
        try { $script:card.Hide(); $script:card.ClearHover() } catch { }
        $script:cardShown = $false
        $script:wasVis = $false
        $script:volActive = $false; $script:volUntil = 0.0
        $script:volOpacity = 0.0; $script:volFadeMode = 0; $script:volAnimFrames = 0
        $script:vol.VisualOpacity = 0.0
        try { $script:vol.Hide(); $script:vol.ClearHover() } catch { }
        $script:volShown = $false
        $script:lastWant = $null; $script:lastVis = $false; $script:lastHeld = $false
        Log "click close -> card + panel + volume bar hidden"
    } catch { Log ("click close error: " + $_.Exception.Message) }
}

function Update-MediaState {
    try {
        $nowMs = $script:sw.Elapsed.TotalMilliseconds
        $script:lastRefresh = $nowMs
        if (-not $script:mgr) {
            $script:mgr = Await ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]::RequestAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]) 500
        }
        if (-not $script:mgr) { return }
        $mgr = $script:mgr
        $cur = $null; try { $cur = $mgr.GetCurrentSession() } catch { }
        $sessions = @(); foreach ($x in $mgr.GetSessions()) { $sessions += $x }
        $pick = $null
        if ($cur -and $cur.GetPlaybackInfo().PlaybackStatus.ToString() -eq 'Playing') { $pick = $cur }
        if (-not $pick) { foreach ($s in $sessions) { if ($s.GetPlaybackInfo().PlaybackStatus.ToString() -eq 'Playing') { $pick = $s; break } } }
        if (-not $pick -and $script:lastPlayAppId) { foreach ($s in $sessions) { if ([string]$s.SourceAppUserModelId -eq $script:lastPlayAppId) { $pick = $s; break } } }
        if (-not $pick) { $pick = $cur }
        if ($pick) {
            $script:activeSession = $pick
            $playing = ($pick.GetPlaybackInfo().PlaybackStatus.ToString() -eq 'Playing')
            $props = $null
            try { $props = Await ($pick.TryGetMediaPropertiesAsync()) ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties]) 200 } catch { }
            $title = ''; $artist = ''; $thumb = $null
            if ($props) {
                $title = [string]$props.Title; $artist = [string]$props.Artist; $thumb = $props.Thumbnail
                if (-not $title) { $title = [string]$props.AlbumTitle }
            } else {
                $title = $script:lastMedia.Title; $artist = $script:lastMedia.Artist
            }
            $appId = [string]$pick.SourceAppUserModelId
            if ($playing) { $script:lastPlayAppId = $appId }
            $tl = $null; try { $tl = $pick.GetTimelineProperties() } catch { }
            $startT = [long]0; $endT = [long]0; $posT = [long]0
            if ($tl) { $startT = [long]$tl.StartTime.Ticks; $endT = [long]$tl.EndTime.Ticks; $posT = [long]$tl.Position.Ticks }
            $total = $endT - $startT; if ($total -lt 0) { $total = 0 }
            $elapsedActual = $posT - $startT; if ($elapsedActual -lt 0) { $elapsedActual = 0 }; if ($total -gt 0 -and $elapsedActual -gt $total) { $elapsedActual = $total }

            $key = $title + '|' + $artist + '|' + $appId
            $keyChanged = ($key -ne $script:lastMedia.CoverKey)
            $freq = [double][System.Diagnostics.Stopwatch]::Frequency
            $nowTick = [System.Diagnostics.Stopwatch]::GetTimestamp()

            $snap = $false
            if ($keyChanged -or $script:lastPlayState -eq $null -or $script:lastTotalTicks -ne $total -or -not $playing -or ($script:lastPlayState -ne $playing)) { $snap = $true }
            if (-not $snap) {
                $expPos = $script:basePos + [long](($nowTick - $script:baseStamp) * 10000000.0 / $freq)
                $drift = $posT - $expPos
                if ([Math]::Abs($drift) -gt 15000000) { $snap = $true }
                elseif ([Math]::Abs($drift) -gt 2500000) { $script:basePos = $script:basePos + [long]($drift * 0.15) }
            }
            if ($snap) { $script:basePos = $posT; $script:baseStamp = $nowTick }
            $script:tlStart = $startT; $script:tlEnd = $endT; $script:playing = $playing
            $script:lastPlayState = $playing; $script:lastTotalTicks = $total

            $elapsed = $script:basePos + [long](($nowTick - $script:baseStamp) * 10000000.0 / $freq) - $startT
            if ($playing) { if ($elapsed -lt 0) { $elapsed = 0 }; if ($total -gt 0 -and $elapsed -gt $total) { $elapsed = $total } } else { $elapsed = $elapsedActual }

            if ($keyChanged) {
                $newCover = $null
                if ($thumb) {
                    try {
                        $stream = Await ($thumb.OpenReadAsync()) ([Windows.Storage.Streams.IRandomAccessStreamWithContentType]) 200
                        if ($null -eq $stream) { throw 'cover stream timeout' }
                        $dr = [Activator]::CreateInstance([Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType=WindowsRuntime], @($stream))
                        $lenRes = Await ($dr.LoadAsync(4194304)) ([uint32]) 200
                        if ($null -eq $lenRes) { throw 'cover read timeout' }
                        $len = [uint32]$lenRes
                        if ($len -gt 0) {
                            $bytes = New-Object byte[] $len
                            $dr.ReadBytes($bytes)
                            $ms = New-Object System.IO.MemoryStream(,$bytes)
                            $img = [System.Drawing.Image]::FromStream($ms)
                            $bmp = New-Object System.Drawing.Bitmap -ArgumentList 128, 128
                            $g = [System.Drawing.Graphics]::FromImage($bmp)
                            $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
                            $g.DrawImage($img, 0, 0, 128, 128)
                            $g.Dispose(); $img.Dispose(); $ms.Dispose()
                            $newCover = $bmp
                        }
                    } catch { Log "cover error: $($_.Exception.Message)" }
                }
                if ($script:lastMedia.Cover) { try { $script:lastMedia.Cover.Dispose() } catch { } }
                $script:lastMedia.Cover = $newCover
                $script:lastMedia.CoverKey = $key
            }
            $turn = 0.0; if ($total -gt 0) { $turn = [double]$elapsed / [double]$total }
            $script:lastMedia.HasData = $true
            $script:lastMedia.Title = $title
            $script:lastMedia.Artist = $artist
            $script:lastMedia.AppId = $appId
            $script:lastMedia.IsPlaying = $playing
            $script:lastMedia.TimeTotal = Format-Time $total
            $script:lastMedia.TimeElapsed = Format-Time $elapsed
            $script:lastMedia.Progress = $turn
            $script:lastMedia.Cover = $script:lastMedia.Cover

            $script:card.Title = $title; $script:card.Artist = $artist; $script:card.Cover = $script:lastMedia.Cover
            $script:card.HasMedia = $true; $script:card.ButtonsEnabled = $true; $script:card.IsPlaying = $playing
            $script:card.TimeTotal = $script:lastMedia.TimeTotal; $script:card.TimeElapsed = $script:lastMedia.TimeElapsed; $script:card.Progress = $turn
            return
        }
        $script:activeSession = $null
        $script:lastPlayState = $null
        if ($script:lastMedia.HasData) {
            $script:card.Title = $script:lastMedia.Title; $script:card.Artist = $script:lastMedia.Artist; $script:card.Cover = $script:lastMedia.Cover
            $script:card.HasMedia = $true; $script:card.ButtonsEnabled = $false; $script:card.IsPlaying = $false
            $script:card.Progress = $script:lastMedia.Progress; $script:card.TimeElapsed = $script:lastMedia.TimeElapsed; $script:card.TimeTotal = $script:lastMedia.TimeTotal
        } else {
            $script:card.Title = ''; $script:card.Artist = ''; $script:card.Cover = $null
            $script:card.HasMedia = $false; $script:card.ButtonsEnabled = $false; $script:card.IsPlaying = $false
            $script:card.Progress = 0; $script:card.TimeElapsed = ''; $script:card.TimeTotal = ''
        }
        $script:playing = $false
    } catch { Log "Update-MediaState error: $($_.Exception.Message)" }
}

function Update-Progress {
    if ($script:activeSession) {
        $total = $script:tlEnd - $script:tlStart
        if ($total -gt 0) {
            $pos = $script:basePos
            if ($script:playing) {
                $now = [System.Diagnostics.Stopwatch]::GetTimestamp()
                $pos += [long](($now - $script:baseStamp) * 10000000.0 / [System.Diagnostics.Stopwatch]::Frequency)
            }
            $el = $pos - $script:tlStart; if ($el -lt 0) { $el = 0 }; if ($el -gt $total) { $el = $total }
            $frac = [double]$el / [double]$total
            $script:card.Progress = $frac
            $script:card.TimeElapsed = Format-Time $el
            $script:lastMedia.Progress = $frac
            $script:lastMedia.TimeElapsed = $script:card.TimeElapsed
        }
    }
    $script:card.Render()
}

function Invoke-Frame([double]$now) {
    $dtMs = $now - $script:lastFrameMs
    $script:lastFrameMs = $now
    if ($dtMs -gt 100) { $dtMs = $script:frameMs }
    $dt = $dtMs / 1000.0
    if ($LogFile) { try { $pe = [MediaCardForm]::LastPaintError; if ($pe) { [MediaCardForm]::LastPaintError = ''; Log ("paint error: " + $pe) } } catch { } }
    $script:tickAll++

    # only the keyboard media keys (play/pause, stop, next, prev) show the card on their own;
    # background playback changes (YouTube previews, next track, other apps) never pop it up
    try {
        $mk = [MediaKeys]::Take()
        if ($mk -ne 0) {
            $script:forceUntil = $now + 3200.0
            Request-QuickRefresh
            try { Update-MediaState } catch { }
            $script:lastProgressPaint = $now
            if ($script:cardShown) { try { $script:card.Render() } catch { } }
            if ($LogFile) { Log ("media key pressed (mask={0}) -> show card (playing={1}, title='{2}')" -f $mk, $script:playing, $script:card.Title) }
        }
    } catch { }

    # volume keys (volume up/down/mute): swallowed by our keyboard hook, applied here directly via CoreAudio.
    # Step size (1/2/5/10 % of the slider range, key auto-repeat gives repeated steps) and curve (Windows linear
    # or logarithmic dB) come from the settings panel; volume change unmutes, mute key toggles mute.
    try {
        $vup = 0; $vdn = 0; $vmt = 0
        [MediaKeys]::TakeVolume([ref]$vup, [ref]$vdn, [ref]$vmt)
        if ($vup -ne 0 -or $vdn -ne 0 -or $vmt -ne 0) {
            $lv = [single]0; $mu = $false
            $okR = $false
            try { $okR = [VolumeProbe]::Read([ref]$lv, [ref]$mu) } catch { }
            if ($okR) {
                $newMute = [bool]$mu
                $scalar = [double]$lv
                if ($vmt -ne 0) {
                    if (($vmt % 2) -eq 1) { $newMute = -not $newMute }
                    [VolumeProbe]::SetMute([bool]$newMute) | Out-Null
                }
                if ($vup -ne 0 -or $vdn -ne 0) {
                    $steps = $vup - $vdn
                    $pos = Volume-PositionFromScalar $scalar
                    $pos = $pos + $steps * ($script:volStep / 100.0)
                    if ($pos -lt 0.0) { $pos = 0.0 }; if ($pos -gt 1.0) { $pos = 1.0 }
                    $pos = [Math]::Round($pos * 100.0) / 100.0
                    $scalar = Volume-ScalarFromPosition $pos
                    if ($newMute) { [VolumeProbe]::SetMute($false) | Out-Null; $newMute = $false }
                    [VolumeProbe]::Set([single]$scalar) | Out-Null
                }
                $script:volLevel = $scalar; $script:volMute = $newMute
                $pos = Update-VolumeBar $scalar $newMute
                $script:volActive = $true
                $script:volUntil = $now + $script:volShowTime
                if ($LogFile -and ($now - $script:lastVolLogAt) -gt 150.0) {
                    $script:lastVolLogAt = $now
                    Log ("volume key (up={0}, down={1}, mute={2}) -> {3} (scalar {4:F3}) mute={5}" -f $vup, $vdn, $vmt, (Get-VolumeReadout $pos), $scalar, $newMute)
                }
            }
        }
    } catch { }

    # rest rect = the helper's own volume bar window (follows the chosen screen position)
    $gp = Get-GroupPos
    $script:restLeft = [int]$gp[0]; $script:restTop = [int]$gp[1]
    $script:restRight = $script:restLeft + $script:vol.Width; $script:restBottom = $script:restTop + $script:vol.Height
    $script:restCx = [int]($script:restLeft + $script:vol.Width / 2)
    $script:restValid = $true

    # master volume via CoreAudio: any change (volume keys, mute key, slider, Volume mixer, other apps) pops our own volume bar
    if ($now -ge $script:nextVolPoll) {
        $script:nextVolPoll = $now + 25.0
        $lv = [single]0; $mu = $false
        $okRead = $false
        try { $okRead = [VolumeProbe]::Read([ref]$lv, [ref]$mu) } catch { }
        if ($okRead) {
            if (-not $script:volInit) {
                $script:volInit = $true
                $script:volLevel = [double]$lv; $script:volMute = [bool]$mu
                Update-VolumeBar ([double]$lv) ([bool]$mu) | Out-Null
            } else {
                $chg = [Math]::Abs([double]$lv - [double]$script:volLevel)
                if ($chg -gt 0.0006 -or [bool]$mu -ne [bool]$script:volMute) {
                    $script:volLevel = [double]$lv; $script:volMute = [bool]$mu
                    $pNow = Update-VolumeBar ([double]$lv) ([bool]$mu)
                    $script:volActive = $true
                    $script:volUntil = $now + $script:volShowTime
                    if ($LogFile -and ($now - $script:lastVolLogAt) -gt 150.0) {
                        $script:lastVolLogAt = $now
                        Log ("volume change -> {0} (scalar {1:F3}) mute={2} shown={3}" -f (Get-VolumeReadout $pNow), ([double]$lv), $mu, $script:volShown)
                    }
                }
            }
        }
    }

    # after the X button closed everything, stay closed while the cursor still rests over the card / panel / volume bar area;
    # a media key press, a fresh volume change or leaving the area clears the dismissal
    if ($script:dismissed) {
        $cp = [System.Windows.Forms.Cursor]::Position
        $inZone = Test-PointerInHotArea $cp.X $cp.Y
        if (($now -lt $script:forceUntil) -or ($now -lt $script:volUntil) -or -not $inZone) {
            $script:dismissed = $false
        }
    }

    $held = Get-HoverHeld $now
    if ($held) {
        $script:leaveUntil = $now + $script:leaveLinger
        # the volume bar stays alive as long as the mouse rests on the card / panel / bar (fades out together with the card after leaving)
        if ($script:volActive) { $script:volUntil = $now + $script:volKeepAlive }
    }
    $vis = $script:volActive -and ($now -lt $script:volUntil)
    $osdAppeared = ($vis -and -not $script:wasVis)
    $script:wasVis = $vis
    $linger = ($now -lt $script:leaveUntil)
    $want = $vis -or ($now -lt $script:forceUntil) -or $held -or $linger
    if ($LogFile) {
        if ($vis -ne $script:lastVis) {
            $script:lastVis = $vis
            $cp = [System.Windows.Forms.Cursor]::Position
            Log ("volBarVis={0} (cursor={1},{2}, restTop={3})" -f $vis, $cp.X, $cp.Y, $script:restTop)
        }
        if ($held -ne $script:lastHeld) {
            $script:lastHeld = $held
            $cp = [System.Windows.Forms.Cursor]::Position
            Log ("held={0} (cursor={1},{2})" -f $held, $cp.X, $cp.Y)
        }
        if ($want -ne $script:lastWant) {
            $script:lastWant = $want
            Log ("want={0} (vis={1}, held={2}, linger={3}, force={4}, mode={5}, shown={6})" -f $want, $vis, $held, $linger, ($now -lt $script:forceUntil), $script:fadeMode, $script:cardShown)
        }
    }

    if ($want) {
        if (-not $script:cardShown) {
            $script:cardShown = $true
            $script:card.ClearHover()
            $tp = Get-CardPos
            $tx = $tp[0]; $ty = $tp[1]
            $script:visualX = $tx
            $script:visualY = $ty + 8.0
            $script:opacity = 0.0
            $script:card.VisualOpacity = 0.0
            $script:card.Location = New-Object System.Drawing.Point -ArgumentList ([int]$script:visualX), ([int][Math]::Round($script:visualY))
            Update-Progress
            $script:card.Show()
            $script:card.Render()
            $script:card.TopMost = $false; $script:card.TopMost = $true
            [CardNative]::AssertTopMost($script:card.Handle)
            $script:fadeFrom = 0.0; $script:fadeStart = $now; $script:fadeMode = 1; $script:animFrames = 0
        } elseif ($osdAppeared -and $script:fadeMode -eq 2) {
            $script:fadeFrom = $script:opacity; $script:fadeStart = $now; $script:fadeMode = 1; $script:animFrames = 0
        }
    } elseif ($script:cardShown) {
        if ($script:fadeMode -eq 0 -or $script:fadeMode -eq 1 -or $script:fadeMode -eq 3) {
            if ($script:fadeMode -ne 3) { Hide-SettingsPanel }
            $script:fadeMode = 2; $script:fadeStart = $now; $script:fadeFrom = $script:opacity; $script:exitY0 = $script:visualY; $script:animFrames = 0
        }
    }

    # own volume bar: show / fade / follow the group position (mirrors the card animation)
    $vxPos = [double]$gp[0]; $vyPos = [double]$gp[1]
    if ($vis) {
        if (-not $script:volShown) {
            $script:volShown = $true
            $script:vol.ClearHover()
            $script:volVisualX = $vxPos
            $script:volVisualY = $vyPos + 8.0
            $script:volOpacity = 0.0
            $script:vol.VisualOpacity = 0.0
            $script:vol.Location = New-Object System.Drawing.Point -ArgumentList ([int]$script:volVisualX), ([int][Math]::Round($script:volVisualY))
            $script:vol.Show()
            $script:vol.Render()
            $script:vol.TopMost = $false; $script:vol.TopMost = $true
            [CardNative]::AssertTopMost($script:vol.Handle)
            $script:volFadeFrom = 0.0; $script:volFadeStart = $now; $script:volFadeMode = 1; $script:volAnimFrames = 0
        } elseif ($script:volFadeMode -eq 2) {
            $script:volFadeFrom = $script:volOpacity; $script:volFadeStart = $now; $script:volFadeMode = 1; $script:volAnimFrames = 0
        }
    } elseif ($script:volShown -and $script:volFadeMode -ne 2) {
        $script:volFadeMode = 2; $script:volFadeStart = $now; $script:volFadeFrom = $script:volOpacity; $script:volAnimFrames = 0
    }
    if ($script:volShown) {
        $script:volVisualX = $vxPos
        $k = 1.0 - [Math]::Exp(-$dt * 26.0)
        $script:volVisualY += ($vyPos - $script:volVisualY) * $k
        if ([Math]::Abs($vyPos - $script:volVisualY) -lt 0.3) { $script:volVisualY = $vyPos }
        $vNeed = $false
        if ($script:volFadeMode -eq 1) {
            $script:volAnimFrames++
            $t = ($now - $script:volFadeStart) / 180.0
            if ($t -ge 1.0) {
                $script:volOpacity = 1.0; $script:volFadeMode = 0
                if ($LogFile) { $dur = $now - $script:volFadeStart; Log ("volume bar fade-in: {0} frames / {1:N0} ms" -f $script:volAnimFrames, $dur) }
            } else {
                $e = 1.0 - [Math]::Pow(1.0 - $t, 3.0)
                $script:volOpacity = $script:volFadeFrom + (1.0 - $script:volFadeFrom) * $e
            }
            $script:vol.VisualOpacity = $script:volOpacity
            $vNeed = $true
        } elseif ($script:volFadeMode -eq 2) {
            $script:volAnimFrames++
            $t = ($now - $script:volFadeStart) / 150.0
            if ($t -ge 1.0) {
                if ($LogFile) { $dur = $now - $script:volFadeStart; Log ("volume bar fade-out: {0} frames / {1:N0} ms" -f $script:volAnimFrames, $dur) }
                $script:volOpacity = 0.0; $script:volFadeMode = 0
                $script:vol.VisualOpacity = 0.0
                try { $script:vol.Hide() } catch { }
                $script:volShown = $false
                $script:volActive = $false
                $script:vol.ClearHover()
            } else {
                $e = $t * $t
                $script:volOpacity = $script:volFadeFrom * (1.0 - $e)
                $script:vol.VisualOpacity = $script:volOpacity
                $vNeed = $true
            }
        } else {
            if ($script:volOpacity -lt 1.0) { $script:volOpacity = 1.0; $script:vol.VisualOpacity = 1.0; $vNeed = $true }
        }
        if ($script:volShown) {
            $vix = [int][Math]::Round($script:volVisualX); $viy = [int][Math]::Round($script:volVisualY)
            if ($script:vol.Location.X -ne $vix -or $script:vol.Location.Y -ne $viy) {
                $script:vol.Location = New-Object System.Drawing.Point -ArgumentList $vix, $viy
                $vNeed = $true
            }
            if ($vNeed) { try { $script:vol.Render() } catch { } }
            try {
                if (-not [CardNative]::IsTopMost($script:vol.Handle)) { [CardNative]::AssertTopMost($script:vol.Handle) }
                if (($script:tickAll % 10) -eq 0) { [CardNative]::AssertTopMost($script:vol.Handle) }
            } catch { }
        }
    }

    if ($script:cardShown) {
        $tp = Get-CardPos
        $tx = $tp[0]; $ty = $tp[1]
        $script:visualX = $tx
        if ($script:fadeMode -eq 1) {
            $script:animFrames++
            $t = ($now - $script:fadeStart) / 220.0
            if ($t -ge 1.0) {
                $script:opacity = 1.0; $script:fadeMode = 0
                if ($LogFile) { $dur = $now - $script:fadeStart; Log ("fade-in: {0} frames / {1:N0} ms (~{2:N0} fps)" -f $script:animFrames, $dur, (1000.0 * $script:animFrames / [Math]::Max(1.0, $dur))) }
                $script:visualY = $ty
                Update-MediaState
                $script:card.Render()
            } else {
                $e = 1.0 - [Math]::Pow(1.0 - $t, 3.0)
                $script:opacity = $script:fadeFrom + (1.0 - $script:fadeFrom) * $e
                $k = 1.0 - [Math]::Exp(-$dt * 26.0)
                $script:visualY += ($ty - $script:visualY) * $k
            }
            $script:card.VisualOpacity = $script:opacity
        } elseif ($script:fadeMode -eq 3) {
            $script:animFrames++
            $t = ($now - $script:fadeStart) / 90.0
            if ($t -ge 1.0) {
                if ($LogFile) { $dur = $now - $script:fadeStart; Log ("toggle-out: {0} frames / {1:N0} ms" -f $script:animFrames, $dur) }
                $script:collapsed = -not $script:collapsed
                $script:card.ClearHover()
                $script:card.SetCollapsed($script:collapsed)
                $tp = Get-CardPos
                $tx = $tp[0]; $ty = $tp[1]
                $script:visualX = $tx; $script:visualY = $ty
                $script:opacity = 0.0; $script:card.VisualOpacity = 0.0
                $script:card.Location = New-Object System.Drawing.Point -ArgumentList ([int]$script:visualX), ([int]$script:visualY)
                $script:card.Render()
                $script:fadeFrom = 0.0; $script:fadeStart = $now; $script:fadeMode = 1; $script:animFrames = 0
            } else {
                $e = $t * $t
                $script:opacity = $script:fadeFrom * (1.0 - $e)
                $script:card.VisualOpacity = $script:opacity
                $k = 1.0 - [Math]::Exp(-$dt * 26.0)
                $script:visualY += ($ty - $script:visualY) * $k
            }
        } elseif ($script:fadeMode -eq 2) {
            $script:animFrames++
            $t = ($now - $script:fadeStart) / 150.0
            if ($t -ge 1.0) {
                if ($LogFile) { $dur = $now - $script:fadeStart; Log ("fade-out: {0} frames / {1:N0} ms (~{2:N0} fps)" -f $script:animFrames, $dur, (1000.0 * $script:animFrames / [Math]::Max(1.0, $dur))) }
                $script:opacity = 0.0; $script:fadeMode = 0
                $script:card.VisualOpacity = 0.0
                $script:card.Hide(); $script:card.ClearHover(); $script:cardShown = $false
                $script:quick1 = 0.0; $script:quick2 = 0.0
                Hide-SettingsPanel
            } else {
                $e = $t * $t
                $script:opacity = $script:fadeFrom * (1.0 - $e)
                $script:card.VisualOpacity = $script:opacity
                $iy = [int][Math]::Round($script:exitY0 + 10.0 * $e)
                if ($script:card.Location.Y -ne $iy) {
                    $script:card.Location = New-Object System.Drawing.Point -ArgumentList ([int]$script:visualX), $iy
                }
            }
        } else {
            $k = 1.0 - [Math]::Exp(-$dt * 26.0)
            $script:visualY += ($ty - $script:visualY) * $k
            if ([Math]::Abs($ty - $script:visualY) -lt 0.3) { $script:visualY = $ty }
            if ($script:opacity -lt 1.0) { $script:opacity = 1.0; $script:card.VisualOpacity = 1.0 }
        }

        if ($script:cardShown) {
            $moved = $false
            $ix = [int][Math]::Round($script:visualX); $iy = [int][Math]::Round($script:visualY)
            if ($script:card.Location.X -ne $ix -or $script:card.Location.Y -ne $iy) {
                $script:card.Location = New-Object System.Drawing.Point -ArgumentList $ix, $iy
                $moved = $true
            }
            if ($script:panelShown) {
                $pp = Get-PanelPos
                $pcx = [int]$pp[0]; $pcy = [int]$pp[1]
                if ($script:panel.Location.X -ne $pcx -or $script:panel.Location.Y -ne $pcy) {
                    $script:panel.Location = New-Object System.Drawing.Point -ArgumentList $pcx, $pcy
                    $script:panel.Render()
                }
            }
            if ($script:fadeMode -ne 0 -or $moved) { try { $script:card.Render() } catch { } }
            try {
                if (-not [CardNative]::IsTopMost($script:card.Handle)) { [CardNative]::AssertTopMost($script:card.Handle) }
                if ($script:panelShown -and -not [CardNative]::IsTopMost($script:panel.Handle)) { [CardNative]::AssertTopMost($script:panel.Handle) }
            } catch { }
            if (($script:tickAll % 10) -eq 0) {
                try { [CardNative]::AssertTopMost($script:card.Handle) } catch { }
                if ($script:panelShown) { try { [CardNative]::AssertTopMost($script:panel.Handle) } catch { } }
            }
            if ($script:fadeMode -eq 0) {
                if (($now - $script:lastRefresh) -gt 1200) { Update-MediaState }
                if ($script:quick1 -gt 0 -and $now -ge $script:quick1) { $script:quick1 = 0.0; Update-MediaState; $script:lastProgressPaint = $now; $script:card.Render() }
                if ($script:quick2 -gt 0 -and $now -ge $script:quick2) { $script:quick2 = 0.0; Update-MediaState; $script:lastProgressPaint = $now; $script:card.Render() }
                if (($now - $script:lastProgressPaint) -gt 80) { $script:lastProgressPaint = $now; Update-Progress }
            }
        }
    }
}

Update-MediaState
$script:lastFrameMs = $script:sw.Elapsed.TotalMilliseconds
$script:nextFrameMs = $script:lastFrameMs + $script:frameMs
Log ("started; refresh={0} Hz, frame={1:N2} ms" -f $script:refresh, $script:frameMs)
while ($true) {
    try { [System.Windows.Forms.Application]::DoEvents() } catch { if ($LogFile) { Log ("DoEvents error: " + $_.Exception.Message) } }
    $now = $script:sw.Elapsed.TotalMilliseconds
    if ($now -ge ($script:nextFrameMs - 0.6)) {
        try { Invoke-Frame $now } catch { if ($LogFile) { Log ("frame error: " + $_.Exception.Message) } }
        $script:nextFrameMs += $script:frameMs
        if ($script:nextFrameMs -lt ($now - 3.0 * $script:frameMs)) { $script:nextFrameMs = $now + $script:frameMs }
    }
    if ($script:cardShown -or $script:fadeMode -ne 0) { [System.Threading.Thread]::Sleep(1) } else { [System.Threading.Thread]::Sleep(10) }
}
