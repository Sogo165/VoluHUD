// About VoluHUD window: version, description, license, GitHub/release links and live update-check status.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace VoluHUD
{
    public class AboutForm : Form
    {
        public const int AW = 380, AH = 292;
        public static string VersionText = "Version " + Program.Version;
        public static string DescText = "Tiny media card and volume bar for Windows.";
        public static string LicenseText = "MIT License \u00B7 \u00A9 2026 VoluHUD contributors";
        public static string BtnGitHub = "GitHub repository \u2197", BtnReleases = "Releases \u2197";
        public static string HeadingUpdates = "UPDATES";
        public static string BtnCheck = "Check for updates", BtnChecking = "Checking\u2026", BtnClose = "Close";
        public static string StatusUnknown = "Not checked yet.";
        public static string StatusChecking = "Checking for updates\u2026";
        public static string StatusUpToDate = "You are up to date ({0}).";
        public static string StatusAvailable = "Update available: {0}.";
        public static string StatusFailed = "Update check failed: {0}";

        public Action OnClose, OnOpenRepo, OnOpenReleases, OnCheckUpdates, OnOpenUpdate;

        // update state: 0 unknown, 1 checking, 2 up to date, 3 update available, 4 failed
        public int UpdateState = 0;
        public string UpdateTag = "", UpdateDetail = "";
        Font fTitle, fSub, fDesc, fSmall, fHeading, fBtn;
        Bitmap iconBmp = null;
        int hover = -1;
        int focus = -1;       // 0 repo, 1 releases, 2 check/update, 3 close
        bool showFocus = false;
        bool dragging = false;
        Point dragCursor;
        Bitmap buf = null;

        const int HClose = 0, HRepo = 1, HReleases = 2, HCheck = 3, HCloseBtn = 4;

        public static void ApplyLanguage(string lang)
        {
            if (lang == "cs")
            {
                VersionText = "Verze " + Program.Version;
                DescText = "Mal\u00E1 multimedi\u00E1ln\u00ED karta a li\u0161ta hlasitosti pro Windows.";
                LicenseText = "Licence MIT \u00B7 \u00A9 2026 p\u0159isp\u011Bvatel\u00E9 VoluHUD";
                BtnGitHub = "GitHub repozit\u00E1\u0159 \u2197"; BtnReleases = "Vyd\u00E1n\u00ED \u2197";
                HeadingUpdates = "AKTUALIZACE";
                BtnCheck = "Zkontrolovat aktualizace"; BtnChecking = "Kontroluji\u2026"; BtnClose = "Zav\u0159\u00EDt";
                StatusUnknown = "Zat\u00EDm nezkontrolov\u00E1no.";
                StatusChecking = "Kontroluji aktualizace\u2026";
                StatusUpToDate = "M\u00E1te nejnov\u011Bj\u0161\u00ED verzi ({0}).";
                StatusAvailable = "K dispozici je aktualizace {0}.";
                StatusFailed = "Kontrola aktualizac\u00ED selhala: {0}";
            }
            else
            {
                VersionText = "Version " + Program.Version;
                DescText = "Tiny media card and volume bar for Windows.";
                LicenseText = "MIT License \u00B7 \u00A9 2026 VoluHUD contributors";
                BtnGitHub = "GitHub repository \u2197"; BtnReleases = "Releases \u2197";
                HeadingUpdates = "UPDATES";
                BtnCheck = "Check for updates"; BtnChecking = "Checking\u2026"; BtnClose = "Close";
                StatusUnknown = "Not checked yet.";
                StatusChecking = "Checking for updates\u2026";
                StatusUpToDate = "You are up to date ({0}).";
                StatusAvailable = "Update available: {0}.";
                StatusFailed = "Update check failed: {0}";
            }
        }

        public AboutForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = false;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(AW, AH);
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            Text = "VoluHUDAbout";
            fTitle = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel);
            fSub = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
            fDesc = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            fSmall = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
            fHeading = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Pixel);
            fBtn = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
            try { using (Icon ic = Icon.ExtractAssociatedIcon(Program.ExePath)) { if (ic != null) iconBmp = ic.ToBitmap(); } }
            catch { iconBmp = null; }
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
            if (mods == Keys.None && k == Keys.Escape) { RequestClose(); return true; }
            if (k == Keys.F4 && mods == Keys.Alt) { RequestClose(); return true; }
            if (mods == Keys.None && k == Keys.Tab) { MoveFocus(1); return true; }
            if (mods == Keys.Shift && k == Keys.Tab) { MoveFocus(-1); return true; }
            if (mods == Keys.None && (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down))
            {
                MoveFocus((k == Keys.Left || k == Keys.Up) ? -1 : 1); return true;
            }
            if (mods == Keys.None && (k == Keys.Enter || k == Keys.Space))
            {
                if (focus < 0) focus = 2;
                showFocus = true;
                ActivateFocus();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        void MoveFocus(int dir)
        {
            if (focus < 0) focus = dir > 0 ? 0 : 3;
            else focus = (focus + dir + 4) % 4;
            showFocus = true;
            Render();
        }
        void RequestClose() { var a = OnClose; if (a != null) a(); }
        void ActivateFocus()
        {
            if (focus == 0) { var a = OnOpenRepo; if (a != null) a(); }
            else if (focus == 1) { var a = OnOpenReleases; if (a != null) a(); }
            else if (focus == 2)
            {
                if (UpdateState == 3 && UpdateTag.Length > 0) { var a = OnOpenUpdate; if (a != null) a(); }
                else if (UpdateState != 1) { var a = OnCheckUpdates; if (a != null) a(); }
            }
            else if (focus == 3) RequestClose();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (iconBmp != null) iconBmp.Dispose(); } catch { }
                try { if (buf != null) buf.Dispose(); } catch { }
                try { fTitle.Dispose(); fSub.Dispose(); fDesc.Dispose(); fSmall.Dispose(); fHeading.Dispose(); fBtn.Dispose(); } catch { }
            }
            iconBmp = null; buf = null;
            base.Dispose(disposing);
        }

        public void CenterOnScreen(Point around)
        {
            Rectangle wa = Screen.FromPoint(around).WorkingArea;
            int x = wa.Left + (wa.Width - AW) / 2;
            int y = wa.Top + (wa.Height - AH) / 2;
            if (x < wa.Left) x = wa.Left; if (x + AW > wa.Right) x = wa.Right - AW;
            if (y < wa.Top) y = wa.Top; if (y + AH > wa.Bottom) y = wa.Bottom - AH;
            Location = new Point(x, y);
        }

        public void SetUpdateState(int state, string tag, string detail)
        {
            tag = tag ?? ""; detail = detail ?? "";
            if (state == UpdateState && tag == UpdateTag && detail == UpdateDetail) return;
            UpdateState = state; UpdateTag = tag; UpdateDetail = detail;
            if (Visible) Render();
        }

        static Rectangle RClose { get { return new Rectangle(AW - 40, 12, 28, 28); } }
        static Rectangle RRepo { get { return new Rectangle(20, 146, 158, 30); } }
        static Rectangle RReleases { get { return new Rectangle(186, 146, 124, 30); } }
        static Rectangle RCheck { get { return new Rectangle(20, 242, 176, 32); } }
        static Rectangle RCloseBtn { get { return new Rectangle(AW - 20 - 92, 242, 92, 32); } }
        static Rectangle RHeader { get { return new Rectangle(0, 0, AW, 56); } }
        static bool InRect(int x, int y, Rectangle r) { return x >= r.X && x < r.Right && y >= r.Y && y < r.Bottom; }
        static Color LabelColor { get { return Glass.Enabled ? Color.FromArgb(228, 230, 238) : Color.FromArgb(214, 214, 214); } }
        static Color MutedColor { get { return Color.FromArgb(198, 200, 210); } }
        static Color AccentColor { get { return Color.FromArgb(190, 156, 184); } }
        static Color CloseHoverColor { get { return Glass.Enabled ? Color.FromArgb(150, 196, 70, 76) : Color.FromArgb(132, 58, 62); } }

        int HitTest(int x, int y)
        {
            if (InRect(x, y, RClose)) return HClose;
            if (InRect(x, y, RRepo)) return HRepo;
            if (InRect(x, y, RReleases)) return HReleases;
            if (InRect(x, y, RCheck)) return HCheck;
            if (InRect(x, y, RCloseBtn)) return HCloseBtn;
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
                if (h == HClose || h == HCloseBtn) { if (h == HCloseBtn) focus = 3; RequestClose(); }
                else if (h == HRepo) { focus = 0; var a = OnOpenRepo; if (a != null) a(); }
                else if (h == HReleases) { focus = 1; var a = OnOpenReleases; if (a != null) a(); }
                else if (h == HCheck)
                {
                    focus = 2;
                    if (UpdateState == 3 && UpdateTag.Length > 0) { var a = OnOpenUpdate; if (a != null) a(); }
                    else if (UpdateState != 1) { var a = OnCheckUpdates; if (a != null) a(); }
                }
                else if (e.Y < 56)
                {
                    dragging = true; Capture = true; dragCursor = Cursor.Position;
                }
                Render();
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
        void DrawX(Graphics g, int cx, int cy, Color c)
        {
            using (var p = new Pen(c, 1.6f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - 4, cy - 4, cx + 4, cy + 4);
                g.DrawLine(p, cx - 4, cy + 4, cx + 4, cy - 4);
            }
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
            int w = AW, h = AH;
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
                Glass.FillSurface(g, new RectangleF(0.5f, 0.5f, AW - 1f, AH - 1f), 14f, 0, false);

                // header: app icon + title + version
                if (iconBmp != null) g.DrawImage(iconBmp, new Rectangle(18, 12, 32, 32));
                else
                {
                    using (var p = Glass.Rounded(new RectangleF(18, 12, 32, 32), 8f))
                    using (var b = new SolidBrush(AccentColor)) g.FillPath(b, p);
                }
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                {
                    using (var b = new SolidBrush(Color.White))
                        g.DrawString(Program.AppName, fTitle, b, new RectangleF(60, 8, 240, 24), sf);
                    using (var b = new SolidBrush(MutedColor))
                        g.DrawString(VersionText, fSub, b, new RectangleF(60, 30, 240, 16), sf);
                }
                if (hover == HClose)
                    using (var p = Glass.Rounded(new RectangleF(RClose.X, RClose.Y, RClose.Width, RClose.Height), 6f))
                    using (var b = new SolidBrush(CloseHoverColor)) g.FillPath(b, p);
                DrawX(g, RClose.X + RClose.Width / 2, RClose.Y + RClose.Height / 2, hover == HClose ? Color.White : LabelColor);
                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 20, 58, AW - 20, 58);

                // description (word-wrapped) + license line
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Near, Alignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter })
                using (var b = new SolidBrush(LabelColor))
                    g.DrawString(DescText, fDesc, b, new RectangleF(20, 72, AW - 40, 36), sf);
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(MutedColor))
                    g.DrawString(LicenseText, fSmall, b, new RectangleF(20, 112, AW - 40, 18), sf);

                // link buttons
                Color pillFill = Glass.Tint(24, 54), pillHover = Glass.Tint(46, 68);
                DrawButton(g, RRepo, hover == HRepo, BtnGitHub, pillFill, pillHover, LabelColor);
                DrawButton(g, RReleases, hover == HReleases, BtnReleases, pillFill, pillHover, LabelColor);

                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 20, 190, AW - 20, 190);
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(AccentColor))
                    g.DrawString(HeadingUpdates, fHeading, b, new RectangleF(20, 200, 200, 14), sf);

                // update status line
                string status; Color statusColor = MutedColor;
                if (UpdateState == 1) { status = StatusChecking; }
                else if (UpdateState == 2) { status = string.Format(StatusUpToDate, Program.Version); }
                else if (UpdateState == 3)
                {
                    status = string.Format(StatusAvailable, UpdateTag);
                    statusColor = Glass.Enabled ? Color.FromArgb(226, 204, 224) : Color.FromArgb(220, 200, 220);
                }
                else if (UpdateState == 4) { status = string.Format(StatusFailed, UpdateDetail); statusColor = Color.FromArgb(240, 170, 170); }
                else { status = StatusUnknown; }
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                using (var b = new SolidBrush(statusColor))
                    g.DrawString(status, fSmall, b, new RectangleF(20, 218, AW - 40, 20), sf);

                // update action button + close button
                bool avail = UpdateState == 3 && UpdateTag.Length > 0;
                string btnText = UpdateState == 1 ? BtnChecking : (avail ? UpdateTag : BtnCheck);
                if (avail)
                    DrawButton(g, RCheck, hover == HCheck, btnText, AccentColor, Color.FromArgb(192, 158, 186), Color.White);
                else
                    DrawButton(g, RCheck, hover == HCheck && UpdateState != 1, btnText,
                        UpdateState == 1 ? Glass.Tint(16, 46) : pillFill,
                        pillHover,
                        UpdateState == 1 ? MutedColor : LabelColor);
                DrawButton(g, RCloseBtn, hover == HCloseBtn, BtnClose, pillFill, pillHover, LabelColor);

                if (showFocus)
                {
                    if (focus == 0) DrawFocusRing(g, RRepo);
                    else if (focus == 1) DrawFocusRing(g, RReleases);
                    else if (focus == 2) DrawFocusRing(g, RCheck);
                    else if (focus == 3) DrawFocusRing(g, RCloseBtn);
                }
            }
            Layered.Apply(Handle, buf, Left, Top, 1.0);
        }
    }
}
