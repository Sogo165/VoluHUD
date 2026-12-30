// Settings panel window (gear button on the card). Rows: Size, Position, Step, Curve, Glass, Startup, Updates.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace VoluHUD
{
    public class SettingsPanelForm : Form
    {
        // rows: Size (0..48), Position (48..96), Step (96..144), Curve (144..192), Glass (192..240),
        //       Startup (240..288), Updates (288..336)
        public const int PW = 270, PH = 336;
        public const int PosX0 = 84, PosY0 = 59, PosW = 26, PosH = 26, PosStep = 29;
        public const int StepX0 = 84, StepY0 = 107, StepW = 40, OptH = 26, StepGap = 3;
        public const int CurveX0 = 84, CurveY0 = 155, CurveW = 84, CurveGap = 4;
        public const int GlassX0 = 84, GlassY0 = 203, ToggleW = 84;
        public const int StartX0 = 84, StartY0 = 251;
        public const int UpdX0 = 84, UpdY0 = 299, UpdateBtnX = 172, UpdateBtnW = 84;
        public static readonly string[] PosKeys = { "top-left", "top-right", "bottom-right", "bottom-left", "bottom-center", "top-center" };
        public static string[] PosNames = { "top left", "top right", "bottom right", "bottom left", "bottom center", "top center" };
        public static readonly int[] StepVals = { 1, 2, 5, 10 };
        public static readonly string[] CurveKeys = { "windows", "db" };
        public static string[] CurveNames = { "Windows", "dB" };
        public static string LabelSize = "Size", LabelPosition = "Position", LabelStep = "Step", LabelCurve = "Curve";
        public static string LabelGlass = "Glass";
        public static string LabelStart = "Startup", LabelUpdates = "Updates", ToggleOn = "On", ToggleOff = "Off";
        public double UiScale = 1.0, MinS = 0.8, MaxS = 1.6;
        public int UiPos = 4;
        public int UiStep = 2;   // volume step in % per key press (one of StepVals)
        public int UiCurve = 0;  // 0 = windows (linear, same as Windows), 1 = db (logarithmic -60..0 dB)
        public bool UiGlass = true;         // glass effect on (false = plain translucent surface)
        public bool UiStartup = false;      // HKCU Run entry present (mirror of the real state)
        public bool UiUpdateCheck = true;   // one-time update check on startup
        public bool UpdateAvailable = false;
        public string UpdateTag = "";       // e.g. "v2.1.0" shown on the accent button when an update is available
        public Action<double> OnScaleChanged;
        public Action<int> OnPosChanged;
        public Action<int> OnStepChanged;
        public Action<int> OnCurveChanged;
        public Action<bool> OnGlassToggled;
        public Action<bool> OnStartupToggled;
        public Action<bool> OnUpdateCheckToggled;
        public Action OnOpenUpdate;
        Font fLabel, fPct, fBtn;
        bool dragging = false;
        int hoverPos = -1, hoverStep = -1, hoverCurve = -1;
        bool hoverGlass = false, hoverStart = false, hoverUpdCheck = false, hoverUpdateBtn = false;
        Bitmap buf = null;
        public bool IsDragging { get { return dragging; } }
        public SettingsPanelForm()
        {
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
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x80000; return cp; }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
        public static int KeyToIndex(string key)
        {
            if (key == null) return -1;
            string k = key.Trim().ToLowerInvariant();
            for (int i = 0; i < PosKeys.Length; i++) { if (PosKeys[i] == k) return i; }
            return -1;
        }
        public void SetPos(int i) { if (i < 0) i = 0; if (i >= PosKeys.Length) i = PosKeys.Length - 1; UiPos = i; Render(); }
        public static int CurveToIndex(string key)
        {
            if (key == null) return 0;
            string k = key.Trim().ToLowerInvariant();
            for (int i = 0; i < CurveKeys.Length; i++) { if (CurveKeys[i] == k) return i; }
            return 0;
        }
        public static bool IsValidStep(int pct)
        {
            for (int i = 0; i < StepVals.Length; i++) { if (StepVals[i] == pct) return true; }
            return false;
        }
        public void SetStep(int pct) { if (!IsValidStep(pct)) pct = 2; UiStep = pct; Render(); }
        public void SetCurve(int i) { if (i < 0) i = 0; if (i >= CurveKeys.Length) i = CurveKeys.Length - 1; UiCurve = i; Render(); }
        public void SetGlass(bool on) { UiGlass = on; if (Visible) Render(); }
        public void SetStartup(bool on) { UiStartup = on; if (Visible) Render(); }
        public void SetUpdateCheck(bool on) { UiUpdateCheck = on; if (Visible) Render(); }
        public void SetUpdate(bool available, string tag)
        {
            bool ch = (available != UpdateAvailable) || ((tag ?? "") != UpdateTag);
            UpdateAvailable = available;
            UpdateTag = tag ?? "";
            if (ch && Visible) Render();
        }
        public void ResetHover() { hoverPos = -1; hoverStep = -1; hoverCurve = -1; hoverGlass = false; hoverStart = false; hoverUpdCheck = false; hoverUpdateBtn = false; if (Visible) Render(); }
        public void SetScale(double s) { if (s < MinS) s = MinS; if (s > MaxS) s = MaxS; UiScale = s; Render(); }
        static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2f; var p = new GraphicsPath();
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        void UpdateFromX(int cx)
        {
            double f = (cx - 84.0) / 118.0; if (f < 0) f = 0; if (f > 1) f = 1;
            double s = MinS + f * (MaxS - MinS);
            s = Math.Round(s * 20.0) / 20.0;
            if (s < MinS) s = MinS; if (s > MaxS) s = MaxS;
            if (Math.Abs(s - UiScale) > 0.0001) { UiScale = s; Render(); var a = OnScaleChanged; if (a != null) a(s); }
        }
        static bool InRect(int x, int y, int rx, int ry, int rw, int rh) { return x >= rx && x < rx + rw && y >= ry && y < ry + rh; }
        int HitPos(int x, int y)
        {
            if (y < PosY0 || y >= PosY0 + PosH) return -1;
            for (int i = 0; i < PosKeys.Length; i++)
            {
                int bx = PosX0 + i * PosStep;
                if (x >= bx && x < bx + PosW) return i;
            }
            return -1;
        }
        int HitStep(int x, int y)
        {
            if (y < StepY0 || y >= StepY0 + OptH) return -1;
            for (int i = 0; i < StepVals.Length; i++)
            {
                int bx = StepX0 + i * (StepW + StepGap);
                if (x >= bx && x < bx + StepW) return i;
            }
            return -1;
        }
        int HitCurve(int x, int y)
        {
            if (y < CurveY0 || y >= CurveY0 + OptH) return -1;
            for (int i = 0; i < CurveKeys.Length; i++)
            {
                int bx = CurveX0 + i * (CurveW + CurveGap);
                if (x >= bx && x < bx + CurveW) return i;
            }
            return -1;
        }
        bool HitGlass(int x, int y) { return InRect(x, y, GlassX0, GlassY0, ToggleW, OptH); }
        bool HitStart(int x, int y) { return InRect(x, y, StartX0, StartY0, ToggleW, OptH); }
        bool HitUpdCheck(int x, int y) { return InRect(x, y, UpdX0, UpdY0, ToggleW, OptH); }
        bool HitUpdateBtn(int x, int y) { return UpdateAvailable && UpdateTag.Length > 0 && InRect(x, y, UpdateBtnX, UpdY0, UpdateBtnW, OptH); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int hp = HitPos(e.X, e.Y);
                int hs = HitStep(e.X, e.Y);
                int hc = HitCurve(e.X, e.Y);
                if (hp >= 0)
                {
                    if (hp != UiPos) { UiPos = hp; Render(); var a = OnPosChanged; if (a != null) a(hp); }
                }
                else if (hs >= 0)
                {
                    int pct = StepVals[hs];
                    if (pct != UiStep) { UiStep = pct; Render(); var a = OnStepChanged; if (a != null) a(pct); }
                }
                else if (hc >= 0)
                {
                    if (hc != UiCurve) { UiCurve = hc; Render(); var a = OnCurveChanged; if (a != null) a(hc); }
                }
                else if (HitGlass(e.X, e.Y))
                {
                    UiGlass = !UiGlass; Render();
                    var a = OnGlassToggled; if (a != null) a(UiGlass);
                }
                else if (HitStart(e.X, e.Y))
                {
                    UiStartup = !UiStartup; Render();
                    var a = OnStartupToggled; if (a != null) a(UiStartup);
                }
                else if (HitUpdCheck(e.X, e.Y))
                {
                    UiUpdateCheck = !UiUpdateCheck; Render();
                    var a = OnUpdateCheckToggled; if (a != null) a(UiUpdateCheck);
                }
                else if (HitUpdateBtn(e.X, e.Y))
                {
                    var a = OnOpenUpdate; if (a != null) a();
                }
                else if (e.X >= 76 && e.X <= 210 && e.Y >= 6 && e.Y < 50)
                {
                    // only the slider track area (not the "Size" label or the "120 %" readout) changes the scale
                    dragging = true; Capture = true; UpdateFromX(e.X);
                }
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging) UpdateFromX(e.X);
            int hp = HitPos(e.X, e.Y);
            int hs = HitStep(e.X, e.Y);
            int hc = HitCurve(e.X, e.Y);
            bool hgl = HitGlass(e.X, e.Y);
            bool hst = HitStart(e.X, e.Y);
            bool huc = HitUpdCheck(e.X, e.Y);
            bool hub = HitUpdateBtn(e.X, e.Y);
            if (hp != hoverPos || hs != hoverStep || hc != hoverCurve || hgl != hoverGlass || hst != hoverStart || huc != hoverUpdCheck || hub != hoverUpdateBtn)
            {
                hoverPos = hp; hoverStep = hs; hoverCurve = hc; hoverGlass = hgl; hoverStart = hst; hoverUpdCheck = huc; hoverUpdateBtn = hub;
                Render();
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Capture = false; base.OnMouseUp(e); }
        protected override void OnMouseCaptureChanged(EventArgs e) { if (!Capture) dragging = false; base.OnMouseCaptureChanged(e); }
        protected override void OnMouseEnter(EventArgs e) { Render(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverPos = -1; hoverStep = -1; hoverCurve = -1; hoverGlass = false; hoverStart = false; hoverUpdCheck = false; hoverUpdateBtn = false; Render(); base.OnMouseLeave(e); }
        static Color LabelColor { get { return Glass.Enabled ? Color.FromArgb(224, 227, 235) : Color.FromArgb(210, 210, 210); } }
        static Color AccentColor { get { return Color.FromArgb(172, 136, 166); } }
        void DrawOption(Graphics g, float bx, float by, float bw, float bh, bool sel, bool hov, string text)
        {
            Color accent = AccentColor;
            RectangleF br = new RectangleF(bx + 0.5f, by + 0.5f, bw - 1f, bh - 1f);
            using (var p = Rounded(br, 6f))
            using (var b = new SolidBrush(sel ? accent : (hov ? Glass.Tint(40, 68) : Glass.Tint(24, 54))))
                g.FillPath(b, p);
            if (sel) using (var p = Rounded(br, 6f)) using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            else if (Glass.Enabled) using (var p = Rounded(br, 6f)) using (var pen = new Pen(Color.FromArgb(34, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(sel ? Color.White : (Glass.Enabled ? Color.FromArgb(226, 228, 236) : Color.FromArgb(210, 210, 210))))
                g.DrawString(text, fBtn, b, new RectangleF(bx, by, bw, bh), sf);
        }
        void DrawAccentButton(Graphics g, float bx, float by, float bw, float bh, bool hov, string text)
        {
            RectangleF br = new RectangleF(bx + 0.5f, by + 0.5f, bw - 1f, bh - 1f);
            using (var p = Rounded(br, 6f))
            using (var b = new SolidBrush(hov ? Color.FromArgb(192, 158, 186) : AccentColor))
                g.FillPath(b, p);
            using (var p = Rounded(br, 6f)) using (var pen = new Pen(Color.FromArgb(170, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(Color.White))
                g.DrawString(text, fBtn, b, new RectangleF(bx, by, bw, bh), sf);
        }
        public void Render()
        {
            try { RenderCore(); } catch { }
        }
        void RenderCore()
        {
            if (!IsHandleCreated || !Visible) return;
            int w = PW, h = PH;
            if (buf == null || buf.Width != w || buf.Height != h)
            {
                if (buf != null) { try { buf.Dispose(); } catch { } }
                buf = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            }
            using (Graphics g = Graphics.FromImage(buf))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                // glass / plain surface (pill-shaped controls, white translucent edges, no glow)
                Glass.FillSurface(g, new RectangleF(0.5f, 0.5f, PW - 1f, PH - 1f), 12f, 0, false);
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(LabelColor))
                    g.DrawString(LabelSize, fLabel, b, new RectangleF(14, 10, 62, 34), sf);

                using (var p = Rounded(new RectangleF(84, 25, 118, 4), 2f))
                using (var b = new SolidBrush(Glass.Tint(58, 85)))
                    g.FillPath(b, p);
                double f = (UiScale - MinS) / (MaxS - MinS); if (f < 0) f = 0; if (f > 1) f = 1;
                float fw = (float)(118 * f);
                if (fw > 0) using (var p = Rounded(new RectangleF(84, 25, Math.Max(fw, 4f), 4), 2f)) using (var b = new SolidBrush(AccentColor)) g.FillPath(b, p);
                float cx = 84 + fw; if (cx < 84) cx = 84; if (cx > 202) cx = 202;
                using (var b = new SolidBrush(Color.FromArgb(240, 240, 244))) g.FillEllipse(b, cx - 5, 22, 10, 10);
                using (var b = new SolidBrush(AccentColor)) g.FillEllipse(b, cx - 3, 24, 6, 6);

                using (var sfR = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(Color.White))
                    g.DrawString(((int)Math.Round(UiScale * 100)).ToString() + " %", fPct, b, new RectangleF(208, 10, 50, 34), sfR);

                // divider
                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 14, 48, PW - 14, 48);

                // position row: label + 6 mini screen buttons (order: top-left, top-right, bottom-right, bottom-left, bottom-center, top-center)
                using (var sf2 = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(LabelColor))
                    g.DrawString(LabelPosition, fLabel, b, new RectangleF(14, PosY0, 70, PosH), sf2);

                Color accent = AccentColor;
                for (int i = 0; i < PosKeys.Length; i++)
                {
                    float bx = PosX0 + i * PosStep, by = PosY0;
                    bool sel = (i == UiPos), hov = (i == hoverPos);
                    RectangleF br = new RectangleF(bx + 0.5f, by + 0.5f, PosW - 1f, PosH - 1f);
                    using (var p = Rounded(br, 6f))
                    using (var b = new SolidBrush(sel ? accent : (hov ? Glass.Tint(40, 68) : Glass.Tint(24, 54))))
                        g.FillPath(b, p);
                    if (sel) using (var p = Rounded(br, 6f)) using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f)) g.DrawPath(pen, p);
                    else if (Glass.Enabled) using (var p = Rounded(br, 6f)) using (var pen = new Pen(Color.FromArgb(34, 255, 255, 255), 1f)) g.DrawPath(pen, p);

                    float sx = bx + 5f, sy = by + 7f, sw = 16f, sh = 11f;
                    Color gc = sel ? Color.White : Color.FromArgb(205, 205, 205);
                    using (var p = Rounded(new RectangleF(sx, sy, sw, sh), 2f))
                    using (var pen = new Pen(gc, 1.4f)) g.DrawPath(pen, p);
                    using (var pen = new Pen(sel ? Color.FromArgb(230, 230, 230) : Color.FromArgb(150, 150, 150), 1.2f))
                    {
                        g.DrawLine(pen, bx + 13f, sy + sh, bx + 13f, sy + sh + 2.5f);
                        g.DrawLine(pen, bx + 10f, sy + sh + 2.5f, bx + 16f, sy + sh + 2.5f);
                    }
                    float dx, dy;
                    switch (i)
                    {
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
                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 14, 96, PW - 14, 96);
                using (var sf3 = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(LabelColor))
                    g.DrawString(LabelStep, fLabel, b, new RectangleF(14, StepY0, 70, OptH), sf3);
                for (int i = 0; i < StepVals.Length; i++)
                {
                    float bx = StepX0 + i * (StepW + StepGap);
                    DrawOption(g, bx, StepY0, StepW, OptH, StepVals[i] == UiStep, i == hoverStep, StepVals[i].ToString() + " %");
                }

                // divider + volume curve row: Windows (linear, same as Windows) vs dB (logarithmic -60..0 dB)
                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 14, 144, PW - 14, 144);
                using (var sf4 = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(LabelColor))
                    g.DrawString(LabelCurve, fLabel, b, new RectangleF(14, CurveY0, 70, OptH), sf4);
                for (int i = 0; i < CurveKeys.Length; i++)
                {
                    float bx = CurveX0 + i * (CurveW + CurveGap);
                    DrawOption(g, bx, CurveY0, CurveW, OptH, i == UiCurve, i == hoverCurve, CurveNames[i]);
                }

                // divider + glass row: toggle for the frosted glass effect (off = plain translucent surface)
                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 14, 192, PW - 14, 192);
                using (var sfG = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(LabelColor))
                    g.DrawString(LabelGlass, fLabel, b, new RectangleF(14, GlassY0, 70, OptH), sfG);
                DrawOption(g, GlassX0, GlassY0, ToggleW, OptH, UiGlass, hoverGlass, UiGlass ? ToggleOn : ToggleOff);

                // divider + startup row: single toggle button ("Off"/"On", Czech "Vypnuto"/"Zapnuto") for the HKCU Run entry
                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 14, 240, PW - 14, 240);
                using (var sf5 = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(LabelColor))
                    g.DrawString(LabelStart, fLabel, b, new RectangleF(14, StartY0, 70, OptH), sf5);
                DrawOption(g, StartX0, StartY0, ToggleW, OptH, UiStartup, hoverStart, UiStartup ? ToggleOn : ToggleOff);

                // divider + updates row: toggle for the one-time update check on startup + accent button [vX.Y.Z] when an update exists
                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 14, 288, PW - 14, 288);
                using (var sf6 = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(LabelColor))
                    g.DrawString(LabelUpdates, fLabel, b, new RectangleF(14, UpdY0, 70, OptH), sf6);
                DrawOption(g, UpdX0, UpdY0, ToggleW, OptH, UiUpdateCheck, hoverUpdCheck, UiUpdateCheck ? ToggleOn : ToggleOff);
                if (UpdateAvailable && UpdateTag.Length > 0)
                    DrawAccentButton(g, UpdateBtnX, UpdY0, UpdateBtnW, OptH, hoverUpdateBtn, UpdateTag);
            }
            Layered.Apply(Handle, buf, Left, Top, 1.0);
        }
    }
}
