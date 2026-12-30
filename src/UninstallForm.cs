// Uninstall confirmation window (used by Settings > Uninstall and by "VoluHUD.exe --uninstall").
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace VoluHUD
{
    public class UninstallForm : Form
    {
        public const int UW = 420, UH = 280;
        public static string TitleText = "Uninstall VoluHUD";
        public static string BodyText = "VoluHUD will be stopped and removed from startup, from the Windows installed apps list and from this PC. The program file will be deleted. Your settings can be kept or deleted.";
        public static string CheckText = "Also delete my settings (%APPDATA%\\VoluHUD)";
        public static string BtnCancel = "Cancel", BtnUninstall = "Uninstall";

        public Action OnCancel;
        public Action<bool> OnConfirm;
        public bool DeleteSettings = false;

        Font fTitle, fBody, fCheck, fBtn;
        int hover = -1;
        int focus = 1;       // 0 checkbox, 1 cancel (default), 2 uninstall
        bool showFocus = false;
        bool dragging = false;
        Point dragCursor;
        Bitmap buf = null;

        const int HClose = 0, HCheck = 1, HCancel = 2, HConfirm = 3;

        public static void ApplyLanguage(string lang)
        {
            if (lang == "cs")
            {
                TitleText = "Odinstalovat VoluHUD";
                BodyText = "VoluHUD bude ukon\u010Den a odstran\u011Bn ze spou\u0161t\u011Bn\u00ED, ze seznamu nainstalovan\u00FDch aplikac\u00ED Windows i z tohoto PC. Soubor programu bude smaz\u00E1n. Nastaven\u00ED m\u016F\u017Ee\u0161 ponechat, nebo smazat.";
                CheckText = "Smazat i nastaven\u00ED (%APPDATA%\\VoluHUD)";
                BtnCancel = "Zru\u0161it"; BtnUninstall = "Odinstalovat";
            }
            else
            {
                TitleText = "Uninstall VoluHUD";
                BodyText = "VoluHUD will be stopped and removed from startup, from the Windows installed apps list and from this PC. The program file will be deleted. Your settings can be kept or deleted.";
                CheckText = "Also delete my settings (%APPDATA%\\VoluHUD)";
                BtnCancel = "Cancel"; BtnUninstall = "Uninstall";
            }
        }

        public UninstallForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = false;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(UW, UH);
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            Text = "VoluHUDUninstall";
            fTitle = new Font("Segoe UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel);
            fBody = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            fCheck = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            fBtn = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x80000; return cp; } // tool window + layered (activatable)
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;
            if (mods == Keys.None && k == Keys.Escape) { Cancel(); return true; }
            if (k == Keys.F4 && mods == Keys.Alt) { Cancel(); return true; }
            if (mods == Keys.None && k == Keys.Tab) { MoveFocus(1); return true; }
            if (mods == Keys.Shift && k == Keys.Tab) { MoveFocus(-1); return true; }
            if (mods == Keys.None && (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down))
            {
                MoveFocus((k == Keys.Left || k == Keys.Up) ? -1 : 1); return true;
            }
            if (mods == Keys.None && k == Keys.Space)
            {
                showFocus = true;
                if (focus == 0) { DeleteSettings = !DeleteSettings; Render(); }
                else if (focus == 2) Confirm();
                else Cancel();
                return true;
            }
            if (mods == Keys.None && k == Keys.Enter)
            {
                // Enter never confirms uninstall unless the Uninstall button is explicitly focused (default is Cancel)
                showFocus = true;
                if (focus == 2) Confirm();
                else if (focus == 0) { DeleteSettings = !DeleteSettings; Render(); }
                else Cancel();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        void MoveFocus(int dir)
        {
            if (focus < 0) focus = 1;
            else focus = (focus + dir + 3) % 3;
            showFocus = true;
            Render();
        }
        // called by the app right before showing the dialog
        public void PrepareForShow(bool deleteSettings)
        {
            DeleteSettings = deleteSettings;
            focus = 1; // safe default: Enter cancels
            showFocus = false;
            hover = -1;
            dragging = false;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (buf != null) buf.Dispose(); } catch { }
                try { fTitle.Dispose(); fBody.Dispose(); fCheck.Dispose(); fBtn.Dispose(); } catch { }
            }
            buf = null;
            base.Dispose(disposing);
        }

        void Cancel()
        {
            var a = OnCancel; if (a != null) a();
        }
        void Confirm()
        {
            var a = OnConfirm; if (a != null) a(DeleteSettings);
        }

        public void CenterOnScreen(Point around)
        {
            Rectangle wa = Screen.FromPoint(around).WorkingArea;
            int x = wa.Left + (wa.Width - UW) / 2;
            int y = wa.Top + (wa.Height - UH) / 2;
            if (x < wa.Left) x = wa.Left; if (x + UW > wa.Right) x = wa.Right - UW;
            if (y < wa.Top) y = wa.Top; if (y + UH > wa.Bottom) y = wa.Bottom - UH;
            Location = new Point(x, y);
        }

        static Rectangle RClose { get { return new Rectangle(UW - 40, 14, 28, 28); } }
        static Rectangle RCheckRow { get { return new Rectangle(20, 162, UW - 40, 30); } }
        static Rectangle RCheckBox { get { return new Rectangle(20, 167, 20, 20); } }
        static Rectangle RCancel { get { return new Rectangle(166, 222, 100, 32); } }
        static Rectangle RConfirm { get { return new Rectangle(276, 222, 124, 32); } }
        static Rectangle RHeader { get { return new Rectangle(0, 0, UW, 58); } }
        static bool InRect(int x, int y, Rectangle r) { return x >= r.X && x < r.Right && y >= r.Y && y < r.Bottom; }
        static Color LabelColor { get { return Glass.Enabled ? Color.FromArgb(228, 230, 238) : Color.FromArgb(214, 214, 214); } }
        static Color MutedColor { get { return Color.FromArgb(200, 202, 212); } }
        static Color CloseHoverColor { get { return Glass.Enabled ? Color.FromArgb(150, 196, 70, 76) : Color.FromArgb(132, 58, 62); } }

        int HitTest(int x, int y)
        {
            if (InRect(x, y, RClose)) return HClose;
            if (InRect(x, y, RCheckRow)) return HCheck;
            if (InRect(x, y, RCancel)) return HCancel;
            if (InRect(x, y, RConfirm)) return HConfirm;
            return -1;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging)
            {
                Point p = Cursor.Position;
                Location = new Point(Left + (p.X - dragCursor.X), Top + (p.Y - dragCursor.Y));
                dragCursor = p;
                Render();
                base.OnMouseMove(e);
                return;
            }
            int h = HitTest(e.X, e.Y);
            Cursor = (h >= 0) ? Cursors.Hand : (RHeader.Contains(e.Location) ? Cursors.SizeAll : Cursors.Default);
            if (h != hover) { hover = h; Render(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                showFocus = false;
                int h = HitTest(e.X, e.Y);
                if (h == HClose || h == HCancel) { focus = 1; Cancel(); }
                else if (h == HConfirm) { focus = 2; Confirm(); }
                else if (h == HCheck) { focus = 0; DeleteSettings = !DeleteSettings; Render(); }
                else if (e.Y < 58) { dragging = true; Capture = true; dragCursor = Cursor.Position; }
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging) { dragging = false; Capture = false; }
            base.OnMouseUp(e);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            if (hover != -1) { hover = -1; Render(); }
            base.OnMouseLeave(e);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) dragging = false;
            base.OnMouseCaptureChanged(e);
        }

        void DrawX(Graphics g, int cx, int cy, Color c)
        {
            using (var p = new Pen(c, 1.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - 4, cy - 4, cx + 4, cy + 4);
                g.DrawLine(p, cx - 4, cy + 4, cx + 4, cy - 4);
            }
        }
        static void DrawPill(Graphics g, Rectangle r, bool hov, Color fill, bool border)
        {
            RectangleF br = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            using (var p = Glass.Rounded(br, 7f))
            using (var b = new SolidBrush(fill)) g.FillPath(b, p);
            if (border)
                using (var p = Glass.Rounded(br, 7f))
                using (var pen = new Pen(Color.FromArgb(hov ? 170 : 70, 255, 255, 255), 1f)) g.DrawPath(pen, p);
        }
        void DrawButton(Graphics g, Rectangle r, bool hov, string text, Color fill, Color fillHover, Color textColor)
        {
            DrawPill(g, r, hov, hov ? fillHover : fill, true);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var b = new SolidBrush(textColor))
                g.DrawString(text, fBtn, b, new RectangleF(r.X + 4, r.Y, r.Width - 8, r.Height), sf);
        }
        void DrawFocusRing(Graphics g, Rectangle r)
        {
            if (!showFocus) return;
            RectangleF fr = new RectangleF(r.X - 2.5f, r.Y - 2.5f, r.Width + 5f, r.Height + 5f);
            using (var p = Glass.Rounded(fr, 9f))
            using (var pen = new Pen(Color.FromArgb(225, 240, 232, 250), 1.8f)) g.DrawPath(pen, p);
        }

        public void Render()
        {
            try { RenderCore(); } catch { }
        }
        void RenderCore()
        {
            if (!IsHandleCreated || !Visible) return;
            int w = UW, h = UH;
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
                Glass.FillSurface(g, new RectangleF(0.5f, 0.5f, UW - 1f, UH - 1f), 14f, 0, false);

                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                using (var b = new SolidBrush(Color.White))
                    g.DrawString(TitleText, fTitle, b, new RectangleF(20, 12, UW - 72, 28), sf);
                if (hover == HClose)
                    using (var p = Glass.Rounded(new RectangleF(RClose.X, RClose.Y, RClose.Width, RClose.Height), 6f))
                    using (var b = new SolidBrush(CloseHoverColor)) g.FillPath(b, p);
                DrawX(g, RClose.X + RClose.Width / 2, RClose.Y + RClose.Height / 2, hover == HClose ? Color.White : LabelColor);
                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 20, 52, UW - 20, 52);

                // explanation text, word-wrapped
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Near, Alignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter })
                using (var b = new SolidBrush(MutedColor))
                    g.DrawString(BodyText, fBody, b, new RectangleF(20, 66, UW - 40, 86), sf);

                // checkbox row
                if (hover == HCheck)
                    using (var p = Glass.Rounded(new RectangleF(RCheckRow.X, RCheckRow.Y, RCheckRow.Width, RCheckRow.Height), 6f))
                    using (var b = new SolidBrush(Glass.Tint(18, 0))) { if (Glass.Enabled) g.FillPath(b, p); }
                Rectangle cb = RCheckBox;
                if (DeleteSettings)
                {
                    using (var p = Glass.Rounded(new RectangleF(cb.X, cb.Y, cb.Width, cb.Height), 5f))
                    using (var b = new SolidBrush(Color.FromArgb(172, 136, 166))) g.FillPath(b, p);
                    using (var p = new Pen(Color.White, 2f))
                    {
                        p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                        g.DrawLine(p, cb.X + 5, cb.Y + 10, cb.X + 9, cb.Y + 14);
                        g.DrawLine(p, cb.X + 9, cb.Y + 14, cb.X + 15, cb.Y + 6);
                    }
                }
                else
                {
                    using (var p = Glass.Rounded(new RectangleF(cb.X + 0.5f, cb.Y + 0.5f, cb.Width - 1f, cb.Height - 1f), 5f))
                    using (var b = new SolidBrush(Glass.Tint(22, 48))) g.FillPath(b, p);
                    using (var p = Glass.Rounded(new RectangleF(cb.X + 0.5f, cb.Y + 0.5f, cb.Width - 1f, cb.Height - 1f), 5f))
                    using (var pen = new Pen(Color.FromArgb(hover == HCheck ? 150 : 76, 255, 255, 255), 1f)) g.DrawPath(pen, p);
                }
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                using (var b = new SolidBrush(LabelColor))
                    g.DrawString(CheckText, fCheck, b, new RectangleF(50, RCheckRow.Y, UW - 70, RCheckRow.Height), sf);

                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 20, 204, UW - 20, 204);

                Color pillFill = Glass.Tint(24, 54), pillHover = Glass.Tint(46, 68);
                DrawButton(g, RCancel, hover == HCancel, BtnCancel, pillFill, pillHover, LabelColor);
                Color dangerFill = Glass.Enabled ? Color.FromArgb(176, 196, 70, 76) : Color.FromArgb(150, 58, 62);
                Color dangerHover = Glass.Enabled ? Color.FromArgb(214, 208, 78, 84) : Color.FromArgb(178, 66, 70);
                DrawButton(g, RConfirm, hover == HConfirm, BtnUninstall, dangerFill, dangerHover, Color.White);

                if (showFocus)
                {
                    if (focus == 0) DrawFocusRing(g, new Rectangle(RCheckRow.X, RCheckRow.Y + 1, RCheckRow.Width, RCheckRow.Height - 2));
                    else if (focus == 1) DrawFocusRing(g, RCancel);
                    else if (focus == 2) DrawFocusRing(g, RConfirm);
                }
            }
            Layered.Apply(Handle, buf, Left, Top, 1.0);
        }
    }
}
