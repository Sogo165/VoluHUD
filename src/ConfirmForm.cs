// Small confirmation dialog (used for the "Reset all settings?" confirmation).
// Default focus is Cancel; Tab/Left/Right switch buttons, Enter/Space activate, Esc cancels.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace VoluHUD
{
    public class ConfirmForm : Form
    {
        public const int CW = 400, CH = 200;
        public static string TitleText = "Reset settings";
        public static string BodyText = "Reset all VoluHUD settings to their defaults? Size, position, volume, glass, update check and language go back to defaults. Autostart stays as it is.";
        public static string BtnCancel = "Cancel", BtnConfirm = "Reset";

        public Action OnCancel;
        public Action OnConfirm;

        Font fTitle, fBody, fBtn;
        int hover = -1;
        int focus = -1; // 0 Cancel, 1 Confirm
        bool showFocus = false;
        bool dragging = false;
        Point dragCursor;
        Bitmap buf = null;

        const int HClose = 0, HCancel = 1, HConfirm = 2;

        public static void ApplyLanguage(string lang)
        {
            if (lang == "cs")
            {
                TitleText = "Obnovit v\u00FDchoz\u00ED nastaven\u00ED";
                BodyText = "Obnovit v\u0161echna nastaven\u00ED VoluHUD na v\u00FDchoz\u00ED hodnoty? Velikost, poloha, hlasitost, sklo, kontrola aktualizac\u00ED i jazyk se vr\u00E1t\u00ED na v\u00FDchoz\u00ED hodnoty. Automatick\u00E9 spou\u0161t\u011Bn\u00ED z\u016Fstane tak, jak je.";
                BtnCancel = "Zru\u0161it"; BtnConfirm = "Obnovit";
            }
            else
            {
                TitleText = "Reset settings";
                BodyText = "Reset all VoluHUD settings to their defaults? Size, position, volume, glass, update check and language go back to defaults. Autostart stays as it is.";
                BtnCancel = "Cancel"; BtnConfirm = "Reset";
            }
        }

        public ConfirmForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = false;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(CW, CH);
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            Text = "VoluHUDConfirm";
            fTitle = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
            fBody = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
            fBtn = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80 | 0x80000; return cp; } // tool window + layered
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
                int d = (k == Keys.Left || k == Keys.Up) ? -1 : 1;
                MoveFocus(d); return true;
            }
            if (mods == Keys.None && (k == Keys.Enter || k == Keys.Space))
            {
                showFocus = true;
                if (focus == 1) Confirm(); else Cancel();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void MoveFocus(int dir)
        {
            if (focus < 0) focus = dir > 0 ? 0 : 1;
            else focus = (focus + dir + 2) % 2;
            showFocus = true;
            Render();
        }
        void Cancel()
        {
            var a = OnCancel; if (a != null) a();
        }
        void Confirm()
        {
            var a = OnConfirm; if (a != null) a();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (buf != null) buf.Dispose(); } catch { }
                try { fTitle.Dispose(); fBody.Dispose(); fBtn.Dispose(); } catch { }
            }
            buf = null;
            base.Dispose(disposing);
        }

        public void CenterOnScreen(Point around)
        {
            Rectangle wa = Screen.FromPoint(around).WorkingArea;
            int x = wa.Left + (wa.Width - CW) / 2;
            int y = wa.Top + (wa.Height - CH) / 2;
            if (x < wa.Left) x = wa.Left; if (x + CW > wa.Right) x = wa.Right - CW;
            if (y < wa.Top) y = wa.Top; if (y + CH > wa.Bottom) y = wa.Bottom - CH;
            Location = new Point(x, y);
        }

        static Rectangle RClose { get { return new Rectangle(CW - 40, 12, 28, 28); } }
        static Rectangle RCancel { get { return new Rectangle(148, 152, 96, 32); } }
        static Rectangle RConfirm { get { return new Rectangle(252, 152, 128, 32); } }
        static Rectangle RHeader { get { return new Rectangle(0, 0, CW, 52); } }
        static bool InRect(int x, int y, Rectangle r) { return x >= r.X && x < r.Right && y >= r.Y && y < r.Bottom; }
        static Color LabelColor { get { return Glass.Enabled ? Color.FromArgb(228, 230, 238) : Color.FromArgb(214, 214, 214); } }
        static Color MutedColor { get { return Color.FromArgb(200, 202, 212); } }
        static Color CloseHoverColor { get { return Glass.Enabled ? Color.FromArgb(150, 196, 70, 76) : Color.FromArgb(132, 58, 62); } }

        int HitTest(int x, int y)
        {
            if (InRect(x, y, RClose)) return HClose;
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
                if (h == HClose || h == HCancel) Cancel();
                else if (h == HConfirm) Confirm();
                else if (e.Y < 52) { dragging = true; Capture = true; dragCursor = Cursor.Position; }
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
        static void DrawPill(Graphics g, Rectangle r, Color fill, bool border)
        {
            RectangleF br = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            using (var p = Glass.Rounded(br, 7f))
            using (var b = new SolidBrush(fill)) g.FillPath(b, p);
            if (border)
                using (var p = Glass.Rounded(br, 7f))
                using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f)) g.DrawPath(pen, p);
        }
        void DrawButton(Graphics g, Rectangle r, bool hov, string text, Color fill, Color fillHover, Color textColor)
        {
            DrawPill(g, r, hov ? fillHover : fill, true);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var b = new SolidBrush(textColor))
                g.DrawString(text, fBtn, b, new RectangleF(r.X + 4, r.Y, r.Width - 8, r.Height), sf);
        }
        void DrawFocus(Graphics g, Rectangle r)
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
            if (buf == null || buf.Width != CW || buf.Height != CH)
            {
                if (buf != null) { try { buf.Dispose(); } catch { } }
                buf = new Bitmap(CW, CH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            }
            using (Graphics g = Graphics.FromImage(buf))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Glass.FillSurface(g, new RectangleF(0.5f, 0.5f, CW - 1f, CH - 1f), 14f, 0, false);

                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                using (var b = new SolidBrush(Color.White))
                    g.DrawString(TitleText, fTitle, b, new RectangleF(20, 12, CW - 72, 28), sf);
                if (hover == HClose)
                    using (var p = Glass.Rounded(new RectangleF(RClose.X, RClose.Y, RClose.Width, RClose.Height), 6f))
                    using (var b = new SolidBrush(CloseHoverColor)) g.FillPath(b, p);
                DrawX(g, RClose.X + RClose.Width / 2, RClose.Y + RClose.Height / 2, hover == HClose ? Color.White : LabelColor);
                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 20, 52, CW - 20, 52);

                using (var sf = new StringFormat { LineAlignment = StringAlignment.Near, Alignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter })
                using (var b = new SolidBrush(MutedColor))
                    g.DrawString(BodyText, fBody, b, new RectangleF(20, 66, CW - 40, 74), sf);

                using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 20, 138, CW - 20, 138);

                Color pillFill = Glass.Tint(24, 54), pillHover = Glass.Tint(46, 68);
                DrawButton(g, RCancel, hover == HCancel, BtnCancel, pillFill, pillHover, LabelColor);
                Color accent = Color.FromArgb(172, 136, 166);
                DrawButton(g, RConfirm, hover == HConfirm, BtnConfirm, accent, Color.FromArgb(192, 158, 186), Color.White);
                DrawFocus(g, RCancel);
                DrawFocus(g, RConfirm);
            }
            Layered.Apply(Handle, buf, Left, Top, 1.0);
        }
    }
}
