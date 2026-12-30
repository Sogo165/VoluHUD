// Media card and volume bar windows (layered per-pixel-alpha WinForms, same look as v1.x).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace VoluHUD
{
    public class MediaCardForm : Form
    {
        public const int CardW = 300, CardH = 90, StripW = 96, StripH = 24, Pad = 14;
        public bool Collapsed = false;
        public bool SettingsMode = false;
        public bool UpdateAvailable = false; // draws a small accent dot on the gear button when a newer release exists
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
        Timer hoverTimer;
        Bitmap buf = null;
        public static string LastPaintError = "";
        public static string NoMediaText = "Nothing playing";

        public MediaCardForm()
        {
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
            hoverTimer = new Timer();
            hoverTimer.Interval = 8;
            hoverTimer.Tick += delegate(object s, EventArgs ev)
            {
                double d = hoverTarget - hoverFx;
                if (Math.Abs(d) < 0.02) { hoverFx = hoverTarget; hoverTimer.Stop(); }
                else hoverFx += d * 0.22;
                Render();
            };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x80000; return cp; }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
        public void SetScale(double s)
        {
            if (s < 0.8) s = 0.8; if (s > 1.6) s = 1.6;
            UiScale = s;
            int vw = Collapsed ? StripW : CardW, vh = Collapsed ? StripH : CardH;
            ClientSize = new Size((int)Math.Round((vw + 2 * Pad) * s), (int)Math.Round((vh + 2 * Pad) * s));
            Render();
        }
        public void SetCollapsed(bool c) { Collapsed = c; SetScale(UiScale); }
        public void ClearHover()
        {
            hoverTarget = 0.0; hoverFx = 0.0; hot = -1;
            try { hoverTimer.Stop(); } catch { }
            Cursor = Cursors.Default;
            Render();
        }
        protected override void OnMouseEnter(EventArgs e) { hoverTarget = 1.0; if (!hoverTimer.Enabled) hoverTimer.Start(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e)
        {
            Cursor = Cursors.Default;
            if (hot != -1) { hot = -1; }
            hoverTarget = 0.0; if (!hoverTimer.Enabled) hoverTimer.Start();
            base.OnMouseLeave(e);
        }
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
        static Rectangle RPrev { get { return new Rectangle(112, 62, 24, 22); } }
        static Rectangle RPlay { get { return new Rectangle(138, 62, 24, 22); } }
        static Rectangle RNext { get { return new Rectangle(164, 62, 24, 22); } }
        static Rectangle RCollapse { get { return new Rectangle(234, 7, 20, 20); } }
        static Rectangle ROpen { get { return new Rectangle(256, 7, 20, 20); } }
        static Rectangle RGear { get { return new Rectangle(212, 7, 20, 20); } }
        static Rectangle RClose { get { return new Rectangle(278, 7, 20, 20); } }
        static Rectangle RProg { get { return new Rectangle(62, 38, 228, 16); } }
        static readonly Color CloseHoverColor = Color.FromArgb(132, 58, 62);
        int HitTest(int x, int y)
        {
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
        bool MapPoint(int px, int py, out int bx, out int by)
        {
            double x = px / UiScale - Pad, y = py / UiScale - Pad;
            float vw = Collapsed ? StripW : CardW, vh = Collapsed ? StripH : CardH;
            float hs = 1f + 0.035f * (float)hoverFx;
            bx = (int)Math.Floor((x - vw / 2f) / hs + vw / 2f);
            by = (int)Math.Floor((y - vh / 2f) / hs + vh / 2f);
            return bx >= 0 && by >= 0 && bx < vw && by < vh;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int bx, by; MapPoint(e.X, e.Y, out bx, out by);
            int h = HitTest(bx, by);
            Cursor = (h >= 0) ? Cursors.Hand : Cursors.Default;
            if (h != hot) { hot = h; Render(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int bx, by; MapPoint(e.X, e.Y, out bx, out by);
                int h = HitTest(bx, by);
                if (h == 6) { var a = OnCollapseToggle; if (a != null) a(); }
                else if (h == 0 && ButtonsEnabled) { var a = OnPrev; if (a != null) a(); }
                else if (h == 1 && ButtonsEnabled) { var a = OnPlayPause; if (a != null) a(); }
                else if (h == 2 && ButtonsEnabled) { var a = OnNext; if (a != null) a(); }
                else if (h == 3) { var a = OnCollapseToggle; if (a != null) a(); }
                else if (h == 4 && HasMedia) { var a = OnOpenPlayer; if (a != null) a(); }
                else if (h == 5 && ButtonsEnabled)
                {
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
        void IconGear(Graphics g, int cx, int cy, Color c)
        {
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("\uE713", fIcon, b, new RectangleF(cx - 8, cy - 8, 16, 16), sf);
        }
        void IconClose(Graphics g, int cx, int cy, Color c)
        {
            using (var p = new Pen(c, 1.5f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - 4, cy - 4, cx + 4, cy + 4);
                g.DrawLine(p, cx - 4, cy + 4, cx + 4, cy - 4);
            }
        }

        public void Render()
        {
            try { RenderCore(); } catch (Exception ex) { LastPaintError = ex.Message; }
        }
        void RenderCore()
        {
            if (!IsHandleCreated || !Visible) return;
            int w = Width, h = Height;
            if (w <= 1 || h <= 1) return;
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
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform((float)UiScale, (float)UiScale);

                int vw = Collapsed ? StripW : CardW, vh = Collapsed ? StripH : CardH;
                float gcx = Pad + vw / 2f, gcy = Pad + vh / 2f;
                float hs = 1f + 0.035f * (float)hoverFx;
                g.TranslateTransform(gcx, gcy); g.ScaleTransform(hs, hs); g.TranslateTransform(-gcx, -gcy);

                double fx = hoverFx;
                if (fx > 0.02)
                {
                    for (int i = 9; i >= 1; i--)
                    {
                        float grow = i * 1.0f;
                        double fall = 1.0 - i / 10.0;
                        int a = (int)(27.0 * fx * fall * fall);
                        if (a > 0) using (var gp = Rounded(new RectangleF(Pad - grow, Pad - grow, vw + 2 * grow, vh + 2 * grow), 8f + grow))
                        using (var gb = new SolidBrush(Color.FromArgb(Math.Min(255, a), 195, 155, 190))) g.FillPath(gb, gp);
                    }
                }
                g.TranslateTransform(Pad, Pad);

                if (Collapsed)
                {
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
                }
                else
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
                    using (var cp = Rounded(new RectangleF(cr.X, cr.Y, cr.Width, cr.Height), 5f))
                    {
                        if (Cover != null)
                        {
                            var st = g.Save(); g.SetClip(cp); g.DrawImage(Cover, cr); g.Restore(st);
                        }
                        else
                        {
                            using (var b = new SolidBrush(Color.FromArgb(60, 60, 60))) g.FillPath(b, cp);
                            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            using (var b = new SolidBrush(Color.FromArgb(190, 190, 190)))
                                g.DrawString("\u266A", fNote, b, new RectangleF(cr.X, cr.Y, cr.Width, cr.Height), sf);
                        }
                    }

                    using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
                    {
                        using (var b = new SolidBrush(Color.White))
                            g.DrawString(HasMedia ? Title : NoMediaText, fTitle, b, new RectangleF(62, 5, 146, 19), sf);
                        using (var b = new SolidBrush(Color.FromArgb(198, 198, 198)))
                            g.DrawString(HasMedia ? Artist : "", fArtist, b, new RectangleF(62, 23, 146, 15), sf);
                    }

                    using (var sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    using (var sfR = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                    using (var b = new SolidBrush(Color.FromArgb(190, 190, 190)))
                    {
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
                    if (UpdateAvailable)
                    {
                        using (var b = new SolidBrush(Color.FromArgb(48, 48, 48))) g.FillEllipse(b, RGear.X + 13, RGear.Y + 1, 7f, 7f);
                        using (var b = new SolidBrush(AccentColor)) g.FillEllipse(b, RGear.X + 14, RGear.Y + 2, 5f, 5f);
                    }
                    HoverBg(g, RCollapse, hot == 3); IconChevronDown(g, RCollapse.X + 10, RCollapse.Y + 10, tc);
                    HoverBg(g, ROpen, HasMedia && hot == 4); IconOpen(g, ROpen.X + 10, ROpen.Y + 10, HasMedia ? tc : Color.FromArgb(110, 110, 110));
                    if (hot == 8) FillRounded(g, new RectangleF(RClose.X, RClose.Y, RClose.Width, RClose.Height), 5f, CloseHoverColor);
                    IconClose(g, RClose.X + 10, RClose.Y + 10, hot == 8 ? Color.White : tc);
                }
            }
            Layered.Apply(Handle, buf, Left, Top, VisualOpacity);
        }
    }

    // VoluHUD's own volume bar (same dark/lavender look as the media card). It follows the chosen screen position
    // together with the card and replaces the Windows volume OSD.
    public class VolumeBarForm : Form
    {
        public const int BarW = 300, BarH = 50, Pad = 14;
        public double UiScale = 1.0;
        public double VisualOpacity = 1.0;
        public float Level = 0.5f;      // slider position 0..1 (curve-mapped to the CoreAudio scalar by the app)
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
        Timer hoverTimer;
        Bitmap buf = null;

        public VolumeBarForm()
        {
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
            hoverTimer = new Timer();
            hoverTimer.Interval = 8;
            hoverTimer.Tick += delegate(object s, EventArgs ev)
            {
                double d = hoverTarget - hoverFx;
                if (Math.Abs(d) < 0.02) { hoverFx = hoverTarget; hoverTimer.Stop(); }
                else hoverFx += d * 0.22;
                Render();
            };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x80000; return cp; }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
        public bool IsDragging { get { return dragging; } }
        public void SetScale(double s)
        {
            if (s < 0.8) s = 0.8; if (s > 1.6) s = 1.6;
            UiScale = s;
            ClientSize = new Size((int)Math.Round((BarW + 2 * Pad) * s), (int)Math.Round((BarH + 2 * Pad) * s));
            Render();
        }
        public void SetState(float level, bool muted)
        {
            if (level < 0f) level = 0f; if (level > 1f) level = 1f;
            Level = level; Muted = muted;
            if (Visible) Render();
        }
        public void ClearHover()
        {
            hoverTarget = 0.0; hoverFx = 0.0; hot = -1; dragging = false;
            try { hoverTimer.Stop(); } catch { }
            Cursor = Cursors.Default;
            Render();
        }
        protected override void OnMouseEnter(EventArgs e) { hoverTarget = 1.0; if (!hoverTimer.Enabled) hoverTimer.Start(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e)
        {
            if (!dragging)
            {
                Cursor = Cursors.Default;
                if (hot != -1) { hot = -1; Render(); }
                hoverTarget = 0.0; if (!hoverTimer.Enabled) hoverTimer.Start();
            }
            base.OnMouseLeave(e);
        }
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
        static void FillRounded(Graphics g, RectangleF r, float radius, Color c) { using (var p = Rounded(r, radius)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        // inner layout is centered inside the 300x50 bar: content spans x=8..292 (margins 8/8), track centered on x=150, everything on y=25
        static Rectangle RSpeaker { get { return new Rectangle(8, 8, 34, 34); } }
        static Rectangle RTrack { get { return new Rectangle(50, 16, 200, 18); } }
        int HitTest(int bx, int by)
        {
            if (RSpeaker.Contains(bx, by)) return 0;
            if (RTrack.Contains(bx, by)) return 1;
            return -1;
        }
        double LevelFromX(int bx)
        {
            double f = (bx - 56.0) / 188.0; if (f < 0) f = 0; if (f > 1) f = 1;
            return Math.Round(f * 100.0) / 100.0;
        }
        bool MapPoint(int px, int py, out int bx, out int by)
        {
            double x = px / UiScale - Pad, y = py / UiScale - Pad;
            float hs = 1f + 0.035f * (float)hoverFx;
            bx = (int)Math.Floor((x - BarW / 2f) / hs + BarW / 2f);
            by = (int)Math.Floor((y - BarH / 2f) / hs + BarH / 2f);
            return bx >= 0 && by >= 0 && bx < BarW && by < BarH;
        }
        void SeekTo(int bx)
        {
            double f = LevelFromX(bx);
            if (Math.Abs(f - Level) < 0.0001) return;
            var a = OnSeek; if (a != null) a(f);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int bx, by; MapPoint(e.X, e.Y, out bx, out by);
            if (dragging) { SeekTo(bx); base.OnMouseMove(e); return; }
            int h = HitTest(bx, by);
            Cursor = (h >= 0) ? Cursors.Hand : Cursors.Default;
            if (h != hot) { hot = h; Render(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int bx, by; MapPoint(e.X, e.Y, out bx, out by);
                int h = HitTest(bx, by);
                if (h == 0) { var a = OnToggleMute; if (a != null) a(); }
                else if (h == 1) { dragging = true; Capture = true; SeekTo(bx); }
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging)
            {
                dragging = false; Capture = false;
                int bx, by; MapPoint(e.X, e.Y, out bx, out by);
                hot = HitTest(bx, by);
                Cursor = (hot >= 0) ? Cursors.Hand : Cursors.Default;
                Render();
            }
            base.OnMouseUp(e);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture && dragging) { dragging = false; Render(); }
            base.OnMouseCaptureChanged(e);
        }
        public void Render()
        {
            try { RenderCore(); } catch { }
        }
        void RenderCore()
        {
            if (!IsHandleCreated || !Visible) return;
            int w = Width, h = Height;
            if (w <= 1 || h <= 1) return;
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
                g.ScaleTransform((float)UiScale, (float)UiScale);

                float gcx = Pad + BarW / 2f, gcy = Pad + BarH / 2f;
                float hs = 1f + 0.035f * (float)hoverFx;
                g.TranslateTransform(gcx, gcy); g.ScaleTransform(hs, hs); g.TranslateTransform(-gcx, -gcy);

                double fx = hoverFx;
                if (fx > 0.02)
                {
                    for (int i = 9; i >= 1; i--)
                    {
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
                if (DbMode)
                {
                    double db = -60.0 * (1.0 - lv);
                    if (db > -0.05) db = 0.0;
                    valText = db.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " dB";
                }
                else
                {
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
}
