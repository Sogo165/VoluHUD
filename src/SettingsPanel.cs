// VoluHUD Settings window: standalone bordered layered glass window (420x528), independent of the HUD card.
// Sections: APPEARANCE (Size, Position, Glass), VOLUME (Step, Curve), SYSTEM (Startup, Updates, Language),
// footer (About, Open folder, Reset, Uninstall) + automatic-save status line.
// Keyboard: Tab/Shift+Tab move focus, arrows change the focused control, Space/Enter activate, Esc/Alt+F4 close.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace VoluHUD
{
    public class SettingsPanelForm : Form
    {
        public const int PW = 420, PH = 528;
        public const double MinS = 0.8, MaxS = 1.6;
        public static readonly string[] PosKeys = { "top-left", "top-right", "bottom-right", "bottom-left", "bottom-center", "top-center" };
        public static readonly int[] StepVals = { 1, 2, 5, 10 };
        public static readonly string[] CurveKeys = { "windows", "db" };
        public static readonly string[] LanguageKeys = { "auto", "cs", "en" };

        // localized texts
        public static string TitleText = "Settings";
        public static string HeadingAppearance = "APPEARANCE", HeadingVolume = "VOLUME", HeadingSystem = "SYSTEM";
        public static string LabelSize = "Size", LabelPosition = "Position", LabelGlass = "Glass";
        public static string DescGlass = "Frosted translucent look";
        public static string LabelStep = "Step", LabelCurve = "Curve";
        public static string LabelStartup = "Startup", DescStartup = "Start with Windows";
        public static string LabelUpdates = "Updates", DescUpdates = "Check on startup";
        public static string LabelLanguage = "Language", LangAuto = "Auto", LangCs = "\u010Ce\u0161tina", LangEn = "English";
        public static string ToggleOn = "On", ToggleOff = "Off";
        public static string[] PosNames = { "top left", "top right", "bottom right", "bottom left", "bottom center", "top center" };
        public static string[] CurveNames = { "Windows", "dB" };
        public static string StatusSaved = "Changes are saved automatically";
        public static string StatusSaveFailed = "Couldn't save settings - check permissions";
        public static string BtnAbout = "About", BtnFolder = "Open folder", BtnReset = "Reset", BtnUninstall = "Uninstall\u2026";

        // live values (mirrored from the app)
        public double UiScale = 1.0;
        public int UiPos = 4;
        public int UiStep = 2;
        public int UiCurve = 0;
        public bool UiGlass = true;
        public bool UiStartup = false;
        public bool UiUpdateCheck = true;
        public string UiLanguage = "auto"; // auto | cs | en
        public string UiEffectiveLang = "en"; // cs | en (used for the hint next to the language pills)
        public bool UpdateAvailable = false;
        public string UpdateTag = "";
        public bool SaveFailed = false;

        // callbacks
        public Action<double> OnScaleChanged;   // live preview while dragging / stepping
        public Action<double> OnScaleCommit;    // persist the final size
        public Action<int> OnPosChanged;
        public Action<int> OnStepChanged;
        public Action<int> OnCurveChanged;
        public Action<bool> OnGlassToggled;
        public Action<bool> OnStartupToggled;
        public Action<bool> OnUpdateCheckToggled;
        public Action<string> OnLanguageChanged;
        public Action OnOpenUpdate;
        public Action OnOpenAbout;
        public Action OnOpenFolder;
        public Action OnReset;
        public Action OnUninstall;
        public Action OnClose;

        Font fTitle, fHeading, fLabel, fPct, fBtn, fSmall;
        bool draggingSlider = false, movingWindow = false;
        double dragStartScale = 1.0;
        Point dragCursor;
        int hover = HNone;
        int focus = -1;
        bool showFocus = false;
        Bitmap buf = null;

        // hit ids
        const int HNone = 0, HClose = 1, HSlider = 2, HPos0 = 3, HGlass = 9, HStep0 = 10, HCurve0 = 14,
            HStart = 16, HUpd = 17, HUpdateBtn = 18, HLang0 = 19, HAbout = 22, HFolder = 23, HReset = 24, HUninstall = 25;
        // focus groups
        const int FScale = 0, FPos = 1, FGlass = 2, FStep = 3, FCurve = 4, FStart = 5, FUpd = 6, FLang = 7,
            FAbout = 8, FFolder = 9, FReset = 10, FUninstall = 11, FCOUNT = 12;

        public static void ApplyLanguage(string lang)
        {
            if (lang == "cs")
            {
                TitleText = "Nastaven\u00ED";
                HeadingAppearance = "VZHLED"; HeadingVolume = "HLASITOST"; HeadingSystem = "SYST\u00C9M";
                LabelSize = "Velikost"; LabelPosition = "Poloha"; LabelGlass = "Sklo";
                DescGlass = "Rozost\u0159en\u00FD sklen\u011Bn\u00FD vzhled";
                LabelStep = "Krok"; LabelCurve = "K\u0159ivka";
                LabelStartup = "Start"; DescStartup = "Spustit s Windows";
                LabelUpdates = "Aktualizace"; DescUpdates = "Kontrolovat p\u0159i startu";
                LabelLanguage = "Jazyk";
                ToggleOn = "Zapnuto"; ToggleOff = "Vypnuto";
                PosNames = new string[] { "vlevo naho\u0159e", "vpravo naho\u0159e", "vpravo dole", "vlevo dole", "uprost\u0159ed dole", "uprost\u0159ed naho\u0159e" };
                CurveNames = new string[] { "Windows", "dB" };
                StatusSaved = "Zm\u011Bny se ukl\u00E1daj\u00ED automaticky";
                StatusSaveFailed = "Nastaven\u00ED se nepoda\u0159ilo ulo\u017Eit - zkontroluj opr\u00E1vn\u011Bn\u00ED";
                BtnAbout = "O aplikaci"; BtnFolder = "Otev\u0159\u00EDt slo\u017Eku"; BtnReset = "Obnovit"; BtnUninstall = "Odinstalovat\u2026";
            }
            else
            {
                TitleText = "Settings";
                HeadingAppearance = "APPEARANCE"; HeadingVolume = "VOLUME"; HeadingSystem = "SYSTEM";
                LabelSize = "Size"; LabelPosition = "Position"; LabelGlass = "Glass";
                DescGlass = "Frosted translucent look";
                LabelStep = "Step"; LabelCurve = "Curve";
                LabelStartup = "Startup"; DescStartup = "Start with Windows";
                LabelUpdates = "Updates"; DescUpdates = "Check on startup";
                LabelLanguage = "Language";
                ToggleOn = "On"; ToggleOff = "Off";
                PosNames = new string[] { "top left", "top right", "bottom right", "bottom left", "bottom center", "top center" };
                CurveNames = new string[] { "Windows", "dB" };
                StatusSaved = "Changes are saved automatically";
                StatusSaveFailed = "Couldn't save settings - check permissions";
                BtnAbout = "About"; BtnFolder = "Open folder"; BtnReset = "Reset"; BtnUninstall = "Uninstall\u2026";
            }
        }

        public SettingsPanelForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;
            TopMost = false;
            AutoScaleMode = AutoScaleMode.None;
            Size = new Size(PW, PH);
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            Text = Program.AppName + " " + TitleText;
            fTitle = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel);
            fHeading = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Pixel);
            fLabel = new Font("Segoe UI", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel);
            fPct = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
            fBtn = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
            fSmall = new Font("Segoe UI", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        // normal taskbar window: layered per-pixel alpha, no tool-window / noactivate flags
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x40000; return cp; }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (buf != null) buf.Dispose(); } catch { }
                try { fTitle.Dispose(); fHeading.Dispose(); fLabel.Dispose(); fPct.Dispose(); fBtn.Dispose(); fSmall.Dispose(); } catch { }
            }
            buf = null;
            base.Dispose(disposing);
        }

        public static int KeyToIndex(string key)
        {
            if (key == null) return -1;
            string k = key.Trim().ToLowerInvariant();
            for (int i = 0; i < PosKeys.Length; i++) if (PosKeys[i] == k) return i;
            return -1;
        }
        public static int CurveToIndex(string key)
        {
            if (key == null) return 0;
            string k = key.Trim().ToLowerInvariant();
            for (int i = 0; i < CurveKeys.Length; i++) if (CurveKeys[i] == k) return i;
            return 0;
        }
        public static int LanguageToIndex(string key)
        {
            if (key == null) return 0;
            string k = key.Trim().ToLowerInvariant();
            for (int i = 0; i < LanguageKeys.Length; i++) if (LanguageKeys[i] == k) return i;
            return 0;
        }
        public static bool IsValidStep(int pct)
        {
            for (int i = 0; i < StepVals.Length; i++) if (StepVals[i] == pct) return true;
            return false;
        }

        public void SetScale(double s) { if (s < MinS) s = MinS; if (s > MaxS) s = MaxS; UiScale = s; Render(); }
        public void SetPos(int i) { if (i < 0) i = 0; if (i >= PosKeys.Length) i = PosKeys.Length - 1; UiPos = i; Render(); }
        public void SetStep(int pct) { if (!IsValidStep(pct)) pct = 2; UiStep = pct; Render(); }
        public void SetCurve(int i) { if (i < 0) i = 0; if (i >= CurveKeys.Length) i = CurveKeys.Length - 1; UiCurve = i; Render(); }
        public void SetGlass(bool on) { UiGlass = on; Render(); }
        public void SetStartup(bool on) { UiStartup = on; Render(); }
        public void SetUpdateCheck(bool on) { UiUpdateCheck = on; Render(); }
        public void SetLanguage(string key, string effectiveLang)
        {
            string k = SettingsStore.NormalizeLanguage(key) ?? "auto";
            UiLanguage = k;
            UiEffectiveLang = (effectiveLang == "cs") ? "cs" : "en";
            Render();
        }
        public void SetUpdate(bool available, string tag)
        {
            UpdateAvailable = available;
            UpdateTag = tag ?? "";
            Render();
        }
        public void SetSaveFailed(bool failed)
        {
            if (SaveFailed == failed) { if (failed) Render(); return; }
            SaveFailed = failed;
            Render();
        }
        public void SetTitle(string title) { try { Text = title; } catch { } }
        public void ResetHover() { if (hover != HNone) { hover = HNone; Render(); } }

        // Places the window on the opposite half of the screen from the HUD so the live preview stays visible.
        public void PlaceForHud(Rectangle wa, bool hudAtTop)
        {
            int x = wa.Left + (wa.Width - PW) / 2;
            int y = hudAtTop ? (wa.Bottom - PH - 28) : (wa.Top + 28);
            if (x < wa.Left + 8) x = wa.Left + 8;
            if (x > wa.Right - PW - 8) x = wa.Right - PW - 8;
            if (y < wa.Top + 8) y = wa.Top + 8;
            if (y > wa.Bottom - PH - 8) y = wa.Bottom - PH - 8;
            Location = new Point(x, y);
        }

        // ---------- geometry ----------
        static Rectangle RClose { get { return new Rectangle(376, 12, 28, 28); } }
        static Rectangle RHeader { get { return new Rectangle(0, 0, PW, 52); } }
        static Rectangle RSliderHit { get { return new Rectangle(122, 80, 204, 36); } }
        static Rectangle RTrack { get { return new Rectangle(130, 96, 180, 4); } }
        static Rectangle RToggleGlass { get { return new Rectangle(130, 160, 84, 26); } }
        static Rectangle RToggleStart { get { return new Rectangle(130, 339, 84, 26); } }
        static Rectangle RToggleUpd { get { return new Rectangle(130, 375, 84, 26); } }
        static Rectangle RUpdateBtn { get { return new Rectangle(224, 375, 96, 26); } }
        static Rectangle RAbout { get { return new Rectangle(20, 480, 72, 32); } }
        static Rectangle RFolder { get { return new Rectangle(96, 480, 110, 32); } }
        static Rectangle RReset { get { return new Rectangle(210, 480, 70, 32); } }
        static Rectangle RUninstall { get { return new Rectangle(284, 480, 116, 32); } }
        static Rectangle PosRect(int i) { return new Rectangle(130 + i * 31, 122, 28, 26); }
        static Rectangle StepRect(int i) { return new Rectangle(130 + i * 48, 237, 44, 26); }
        static Rectangle CurveRect(int i) { return new Rectangle(130 + i * 88, 273, 84, 26); }
        static Rectangle LangRect(int i)
        {
            if (i == 0) return new Rectangle(130, 411, 52, 26);
            if (i == 1) return new Rectangle(186, 411, 72, 26);
            return new Rectangle(262, 411, 68, 26);
        }
        static bool InRect(int x, int y, Rectangle r) { return x >= r.X && x < r.Right && y >= r.Y && y < r.Bottom; }

        int HitTest(int x, int y)
        {
            if (InRect(x, y, RClose)) return HClose;
            if (InRect(x, y, RSliderHit)) return HSlider;
            for (int i = 0; i < PosKeys.Length; i++) if (InRect(x, y, PosRect(i))) return HPos0 + i;
            if (InRect(x, y, RToggleGlass)) return HGlass;
            for (int i = 0; i < StepVals.Length; i++) if (InRect(x, y, StepRect(i))) return HStep0 + i;
            for (int i = 0; i < CurveKeys.Length; i++) if (InRect(x, y, CurveRect(i))) return HCurve0 + i;
            if (InRect(x, y, RToggleStart)) return HStart;
            if (InRect(x, y, RToggleUpd)) return HUpd;
            if (UpdateAvailable && UpdateTag.Length > 0 && InRect(x, y, RUpdateBtn)) return HUpdateBtn;
            for (int i = 0; i < LanguageKeys.Length; i++) if (InRect(x, y, LangRect(i))) return HLang0 + i;
            if (InRect(x, y, RAbout)) return HAbout;
            if (InRect(x, y, RFolder)) return HFolder;
            if (InRect(x, y, RReset)) return HReset;
            if (InRect(x, y, RUninstall)) return HUninstall;
            return HNone;
        }

        // ---------- value changes ----------

        void UpdateFromX(int cx)
        {
            double f = (cx - 130.0) / 180.0; if (f < 0) f = 0; if (f > 1) f = 1;
            double s = MinS + f * (MaxS - MinS);
            s = Math.Round(s * 20.0) / 20.0;
            if (s < MinS) s = MinS; if (s > MaxS) s = MaxS;
            if (Math.Abs(s - UiScale) > 0.0001)
            {
                UiScale = s; Render();
                var a = OnScaleChanged; if (a != null) a(s);
            }
        }
        void EndSliderDrag()
        {
            if (!draggingSlider) return;
            draggingSlider = false;
            if (Math.Abs(UiScale - dragStartScale) > 0.0001)
            {
                var c = OnScaleCommit; if (c != null) c(UiScale);
            }
            if (IsHandleCreated && Visible) Render();
        }
        void SelectPos(int i)
        {
            if (i < 0 || i >= PosKeys.Length || i == UiPos) return;
            UiPos = i; Render();
            var a = OnPosChanged; if (a != null) a(i);
        }
        void SelectStep(int i)
        {
            if (i < 0 || i >= StepVals.Length) return;
            int pct = StepVals[i];
            if (pct == UiStep) return;
            UiStep = pct; Render();
            var a = OnStepChanged; if (a != null) a(pct);
        }
        void SelectCurve(int i)
        {
            if (i < 0 || i >= CurveKeys.Length || i == UiCurve) return;
            UiCurve = i; Render();
            var a = OnCurveChanged; if (a != null) a(i);
        }
        void SelectLanguage(int i)
        {
            if (i < 0 || i >= LanguageKeys.Length) return;
            string key = LanguageKeys[i];
            if (key == UiLanguage) return;
            UiLanguage = key; Render();
            var a = OnLanguageChanged; if (a != null) a(key);
        }
        void ToggleGlass() { UiGlass = !UiGlass; Render(); var a = OnGlassToggled; if (a != null) a(UiGlass); }
        void ToggleStartup() { UiStartup = !UiStartup; Render(); var a = OnStartupToggled; if (a != null) a(UiStartup); }
        void ToggleUpdateCheck() { UiUpdateCheck = !UiUpdateCheck; Render(); var a = OnUpdateCheckToggled; if (a != null) a(UiUpdateCheck); }
        void CloseRequested() { var a = OnClose; if (a != null) a(); }

        // ---------- keyboard ----------

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;
            if (mods == Keys.None && k == Keys.Escape) { CloseRequested(); return true; }
            if (k == Keys.F4 && mods == Keys.Alt) { CloseRequested(); return true; }
            if (mods == Keys.None && k == Keys.Tab) { MoveFocus(1); return true; }
            if (mods == Keys.Shift && k == Keys.Tab) { MoveFocus(-1); return true; }
            if (mods != Keys.None) return base.ProcessCmdKey(ref msg, keyData);
            if (k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down)
            {
                KeyArrow((k == Keys.Left || k == Keys.Up) ? -1 : 1);
                return true;
            }
            if (k == Keys.Home || k == Keys.End) { KeyHomeEnd(k == Keys.Home); return true; }
            if (k == Keys.Enter || k == Keys.Space) { KeyActivate(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        void EnsureFocusForKeys()
        {
            if (focus < 0 || focus >= FCOUNT) focus = FScale;
            showFocus = true;
        }
        void MoveFocus(int dir)
        {
            if (focus < 0 || focus >= FCOUNT) focus = dir > 0 ? 0 : FCOUNT - 1;
            else focus = (focus + dir + FCOUNT) % FCOUNT;
            showFocus = true;
            if (IsHandleCreated && Visible) Render();
        }
        void KeyArrow(int dir)
        {
            EnsureFocusForKeys();
            if (focus == FScale)
            {
                double s = UiScale + dir * 0.05;
                if (s < MinS) s = MinS; if (s > MaxS) s = MaxS;
                s = Math.Round(s * 20.0) / 20.0;
                if (s < MinS) s = MinS; if (s > MaxS) s = MaxS;
                if (Math.Abs(s - UiScale) > 0.0001)
                {
                    UiScale = s; Render();
                    var a = OnScaleChanged; if (a != null) a(s);
                    var c = OnScaleCommit; if (c != null) c(s);
                }
                else EndKey();
            }
            else if (focus == FPos) SelectPos((UiPos + dir + PosKeys.Length) % PosKeys.Length);
            else if (focus == FGlass) SetGlassKey(dir > 0);
            else if (focus == FStep)
            {
                int idx = 0;
                for (int i = 0; i < StepVals.Length; i++) if (StepVals[i] == UiStep) idx = i;
                SelectStep((idx + dir + StepVals.Length) % StepVals.Length);
            }
            else if (focus == FCurve) SelectCurve((UiCurve + dir + CurveKeys.Length) % CurveKeys.Length);
            else if (focus == FStart) SetStartupKey(dir > 0);
            else if (focus == FUpd) SetUpdateCheckKey(dir > 0);
            else if (focus == FLang) SelectLanguage((LanguageToIndex(UiLanguage) + dir + LanguageKeys.Length) % LanguageKeys.Length);
            else EndKey();
        }
        void KeyHomeEnd(bool home)
        {
            EnsureFocusForKeys();
            if (focus == FScale)
            {
                double s = home ? MinS : MaxS;
                if (Math.Abs(s - UiScale) > 0.0001)
                {
                    UiScale = s; Render();
                    var a = OnScaleChanged; if (a != null) a(s);
                    var c = OnScaleCommit; if (c != null) c(s);
                }
            }
            else if (focus == FPos) SelectPos(home ? 0 : PosKeys.Length - 1);
            else if (focus == FStep) SelectStep(home ? 0 : StepVals.Length - 1);
            else if (focus == FCurve) SelectCurve(home ? 0 : CurveKeys.Length - 1);
            else if (focus == FLang) SelectLanguage(home ? 0 : LanguageKeys.Length - 1);
        }
        void KeyActivate()
        {
            EnsureFocusForKeys();
            if (focus == FGlass) ToggleGlass();
            else if (focus == FStart) ToggleStartup();
            else if (focus == FUpd) ToggleUpdateCheck();
            else if (focus == FAbout) { var a = OnOpenAbout; if (a != null) a(); }
            else if (focus == FFolder) { var a = OnOpenFolder; if (a != null) a(); }
            else if (focus == FReset) { var a = OnReset; if (a != null) a(); }
            else if (focus == FUninstall) { var a = OnUninstall; if (a != null) a(); }
            else if (focus == FPos) SelectPos((UiPos + 1) % PosKeys.Length);
            else if (focus == FStep)
            {
                int idx = 0;
                for (int i = 0; i < StepVals.Length; i++) if (StepVals[i] == UiStep) idx = i;
                SelectStep((idx + 1) % StepVals.Length);
            }
            else if (focus == FCurve) SelectCurve((UiCurve + 1) % CurveKeys.Length);
            else if (focus == FLang) SelectLanguage((LanguageToIndex(UiLanguage) + 1) % LanguageKeys.Length);
            else EndKey();
        }
        void SetGlassKey(bool on) { if (UiGlass != on) ToggleGlass(); else EndKey(); }
        void SetStartupKey(bool on) { if (UiStartup != on) ToggleStartup(); else EndKey(); }
        void SetUpdateCheckKey(bool on) { if (UiUpdateCheck != on) ToggleUpdateCheck(); else EndKey(); }
        void EndKey() { if (IsHandleCreated && Visible) Render(); }

        // ---------- mouse ----------

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (draggingSlider)
            {
                UpdateFromX(e.X);
                base.OnMouseMove(e);
                return;
            }
            if (movingWindow)
            {
                Point p = Cursor.Position;
                Location = new Point(Left + (p.X - dragCursor.X), Top + (p.Y - dragCursor.Y));
                dragCursor = p;
                Render();
                base.OnMouseMove(e);
                return;
            }
            int h = HitTest(e.X, e.Y);
            Cursor = (h != HNone) ? Cursors.Hand : (RHeader.Contains(e.Location) ? Cursors.SizeAll : Cursors.Default);
            if (h != hover) { hover = h; Render(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                showFocus = false;
                int h = HitTest(e.X, e.Y);
                if (h == HClose) { CloseRequested(); base.OnMouseDown(e); return; }
                if (h == HSlider)
                {
                    focus = FScale;
                    draggingSlider = true; Capture = true; dragStartScale = UiScale;
                    UpdateFromX(e.X);
                }
                else if (h >= HPos0 && h < HPos0 + PosKeys.Length) { focus = FPos; SelectPos(h - HPos0); }
                else if (h == HGlass) { focus = FGlass; ToggleGlass(); }
                else if (h >= HStep0 && h < HStep0 + StepVals.Length) { focus = FStep; SelectStep(h - HStep0); }
                else if (h >= HCurve0 && h < HCurve0 + CurveKeys.Length) { focus = FCurve; SelectCurve(h - HCurve0); }
                else if (h == HStart) { focus = FStart; ToggleStartup(); }
                else if (h == HUpd) { focus = FUpd; ToggleUpdateCheck(); }
                else if (h == HUpdateBtn) { focus = FUpd; var a = OnOpenUpdate; if (a != null) a(); }
                else if (h >= HLang0 && h < HLang0 + LanguageKeys.Length) { focus = FLang; SelectLanguage(h - HLang0); }
                else if (h == HAbout) { focus = FAbout; var a = OnOpenAbout; if (a != null) a(); }
                else if (h == HFolder) { focus = FFolder; var a = OnOpenFolder; if (a != null) a(); }
                else if (h == HReset) { focus = FReset; var a = OnReset; if (a != null) a(); }
                else if (h == HUninstall) { focus = FUninstall; var a = OnUninstall; if (a != null) a(); }
                else if (RHeader.Contains(e.Location))
                {
                    focus = -1;
                    movingWindow = true; Capture = true; dragCursor = Cursor.Position;
                }
                if (IsHandleCreated && Visible) Render();
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (draggingSlider) { EndSliderDrag(); Capture = false; }
            if (movingWindow) { movingWindow = false; Capture = false; }
            base.OnMouseUp(e);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture)
            {
                if (draggingSlider) EndSliderDrag();
                movingWindow = false;
            }
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            if (hover != HNone) { hover = HNone; Render(); }
            base.OnMouseLeave(e);
        }

        // ---------- painting ----------

        static Color LabelColor { get { return Glass.Enabled ? Color.FromArgb(224, 227, 235) : Color.FromArgb(210, 210, 210); } }
        static Color MutedColor { get { return Glass.Enabled ? Color.FromArgb(178, 181, 194) : Color.FromArgb(160, 160, 160); } }
        static Color AccentColor { get { return Color.FromArgb(172, 136, 166); } }
        static Color WarningColor { get { return Color.FromArgb(244, 150, 150); } }
        static Color CloseHoverColor { get { return Glass.Enabled ? Color.FromArgb(150, 196, 70, 76) : Color.FromArgb(132, 58, 62); } }

        void DrawOption(Graphics g, Rectangle r, bool sel, bool hov, string text)
        {
            Color accent = AccentColor;
            RectangleF br = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            using (var p = Glass.Rounded(br, 6f))
            using (var b = new SolidBrush(sel ? accent : (hov ? Glass.Tint(40, 68) : Glass.Tint(24, 54))))
                g.FillPath(b, p);
            if (sel) using (var p = Glass.Rounded(br, 6f)) using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            else if (Glass.Enabled) using (var p = Glass.Rounded(br, 6f)) using (var pen = new Pen(Color.FromArgb(34, 255, 255, 255), 1f)) g.DrawPath(pen, p);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var b = new SolidBrush(sel ? Color.White : (Glass.Enabled ? Color.FromArgb(226, 228, 236) : Color.FromArgb(210, 210, 210))))
                g.DrawString(text, fBtn, b, new RectangleF(r.X + 2, r.Y, r.Width - 4, r.Height), sf);
        }
        void DrawButton(Graphics g, Rectangle r, bool hov, string text, Color fill, Color fillHover, Color textColor)
        {
            RectangleF br = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f);
            using (var p = Glass.Rounded(br, 7f))
            using (var b = new SolidBrush(hov ? fillHover : fill)) g.FillPath(b, p);
            using (var p = Glass.Rounded(br, 7f))
            using (var pen = new Pen(Color.FromArgb(hov ? 150 : 52, 255, 255, 255), 1f)) g.DrawPath(pen, p);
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
        void DrawHeading(Graphics g, string text, int y)
        {
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(AccentColor))
                g.DrawString(text, fHeading, b, new RectangleF(20, y, 300, 14), sf);
        }
        void DrawLabel(Graphics g, string text, int y, int h)
        {
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var b = new SolidBrush(LabelColor))
                g.DrawString(text, fLabel, b, new RectangleF(20, y, 104, h), sf);
        }
        void DrawDesc(Graphics g, string text, RectangleF r)
        {
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisCharacter })
            using (var b = new SolidBrush(MutedColor))
                g.DrawString(text, fSmall, b, r, sf);
        }
        void DrawDivider(Graphics g, int y)
        {
            using (var pen = new Pen(Glass.Tint(44, 62), 1f)) g.DrawLine(pen, 20, y, PW - 20, y);
        }
        void DrawFocusRing(Graphics g, Rectangle r)
        {
            if (!showFocus) return;
            RectangleF fr = new RectangleF(r.X - 2.5f, r.Y - 2.5f, r.Width + 5f, r.Height + 5f);
            using (var p = Glass.Rounded(fr, 8.5f))
            using (var pen = new Pen(Color.FromArgb(225, 240, 232, 250), 1.8f)) g.DrawPath(pen, p);
        }

        public void Render()
        {
            try { RenderCore(); } catch { }
        }
        void RenderCore()
        {
            if (!IsHandleCreated || !Visible) return;
            if (buf == null || buf.Width != PW || buf.Height != PH)
            {
                if (buf != null) { try { buf.Dispose(); } catch { } }
                buf = new Bitmap(PW, PH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            }
            using (Graphics g = Graphics.FromImage(buf))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Glass.FillSurface(g, new RectangleF(0.5f, 0.5f, PW - 1f, PH - 1f), 14f, 0, false);

                // header (draggable area, except the close button)
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(Color.White))
                    g.DrawString(TitleText, fTitle, b, new RectangleF(20, 11, PW - 72, 30), sf);
                if (hover == HClose)
                    using (var p = Glass.Rounded(new RectangleF(RClose.X, RClose.Y, RClose.Width, RClose.Height), 6f))
                    using (var b = new SolidBrush(CloseHoverColor)) g.FillPath(b, p);
                DrawX(g, RClose.X + RClose.Width / 2, RClose.Y + RClose.Height / 2, hover == HClose ? Color.White : LabelColor);
                DrawDivider(g, 52);

                // APPEARANCE
                DrawHeading(g, HeadingAppearance, 62);
                DrawLabel(g, LabelSize, 80, 36);
                // slider
                Rectangle tr = RTrack;
                using (var p = Glass.Rounded(new RectangleF(tr.X, tr.Y, tr.Width, tr.Height), 2f))
                using (var b = new SolidBrush(Glass.Tint(58, 85))) g.FillPath(b, p);
                double f = (UiScale - MinS) / (MaxS - MinS); if (f < 0) f = 0; if (f > 1) f = 1;
                float fw = (float)(tr.Width * f);
                if (fw > 0)
                    using (var p = Glass.Rounded(new RectangleF(tr.X, tr.Y, Math.Max(fw, 4f), tr.Height), 2f))
                    using (var b = new SolidBrush(AccentColor)) g.FillPath(b, p);
                float cx = tr.X + fw; if (cx < tr.X) cx = tr.X; if (cx > tr.Right) cx = tr.Right;
                bool sliderHot = (hover == HSlider) || draggingSlider;
                using (var b = new SolidBrush(sliderHot ? Color.White : Color.FromArgb(240, 240, 244))) g.FillEllipse(b, cx - 6, 92, 12, 12);
                using (var b = new SolidBrush(AccentColor)) g.FillEllipse(b, cx - 3.5f, 94.5f, 7, 7);
                using (var sfR = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap })
                using (var b = new SolidBrush(Color.White))
                    g.DrawString(((int)Math.Round(UiScale * 100)).ToString() + " %", fPct, b, new RectangleF(322, 80, 78, 36), sfR);

                // position row: 6 mini screen buttons
                DrawLabel(g, LabelPosition, 120, 30);
                Color accent = AccentColor;
                for (int i = 0; i < PosKeys.Length; i++)
                {
                    Rectangle br = PosRect(i);
                    float bx = br.X, by = br.Y;
                    bool sel = (i == UiPos), hov = (hover == HPos0 + i);
                    RectangleF rr = new RectangleF(bx + 0.5f, by + 0.5f, br.Width - 1f, br.Height - 1f);
                    using (var p = Glass.Rounded(rr, 6f))
                    using (var b = new SolidBrush(sel ? accent : (hov ? Glass.Tint(40, 68) : Glass.Tint(24, 54))))
                        g.FillPath(b, p);
                    if (sel) using (var p = Glass.Rounded(rr, 6f)) using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f)) g.DrawPath(pen, p);
                    else if (Glass.Enabled) using (var p = Glass.Rounded(rr, 6f)) using (var pen = new Pen(Color.FromArgb(34, 255, 255, 255), 1f)) g.DrawPath(pen, p);
                    float sx = bx + 6f, sy = by + 6f, sw = 16f, sh = 11f;
                    Color gc = sel ? Color.White : Color.FromArgb(205, 205, 205);
                    using (var p = Glass.Rounded(new RectangleF(sx, sy, sw, sh), 2f))
                    using (var pen = new Pen(gc, 1.3f)) g.DrawPath(pen, p);
                    using (var pen = new Pen(sel ? Color.FromArgb(230, 230, 230) : Color.FromArgb(150, 150, 150), 1.2f))
                    {
                        g.DrawLine(pen, bx + 14f, sy + sh, bx + 14f, sy + sh + 2.5f);
                        g.DrawLine(pen, bx + 10.5f, sy + sh + 2.5f, bx + 17.5f, sy + sh + 2.5f);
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

                // glass row
                DrawLabel(g, LabelGlass, 158, 30);
                DrawOption(g, RToggleGlass, UiGlass, hover == HGlass, UiGlass ? ToggleOn : ToggleOff);
                DrawDesc(g, DescGlass, new RectangleF(224, 154, 176, 44));

                DrawDivider(g, 208);

                // VOLUME
                DrawHeading(g, HeadingVolume, 217);
                DrawLabel(g, LabelStep, 236, 28);
                for (int i = 0; i < StepVals.Length; i++)
                    DrawOption(g, StepRect(i), StepVals[i] == UiStep, hover == HStep0 + i, StepVals[i].ToString() + " %");
                DrawLabel(g, LabelCurve, 272, 28);
                for (int i = 0; i < CurveKeys.Length; i++)
                    DrawOption(g, CurveRect(i), i == UiCurve, hover == HCurve0 + i, CurveNames[i]);

                DrawDivider(g, 310);

                // SYSTEM
                DrawHeading(g, HeadingSystem, 319);
                DrawLabel(g, LabelStartup, 338, 28);
                DrawOption(g, RToggleStart, UiStartup, hover == HStart, UiStartup ? ToggleOn : ToggleOff);
                DrawDesc(g, DescStartup, new RectangleF(224, 338, 176, 28));
                DrawLabel(g, LabelUpdates, 374, 28);
                DrawOption(g, RToggleUpd, UiUpdateCheck, hover == HUpd, UiUpdateCheck ? ToggleOn : ToggleOff);
                if (UpdateAvailable && UpdateTag.Length > 0)
                    DrawButton(g, RUpdateBtn, hover == HUpdateBtn, UpdateTag, AccentColor, Color.FromArgb(192, 158, 186), Color.White);
                else
                    DrawDesc(g, DescUpdates, new RectangleF(224, 374, 176, 28));
                DrawLabel(g, LabelLanguage, 410, 28);
                int li = LanguageToIndex(UiLanguage);
                string[] langNames = { LangAuto, LangCs, LangEn };
                for (int i = 0; i < LanguageKeys.Length; i++)
                    DrawOption(g, LangRect(i), i == li, hover == HLang0 + i, langNames[i]);
                if (li == 0)
                {
                    using (var sfH = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    using (var b = new SolidBrush(MutedColor))
                        g.DrawString(UiEffectiveLang == "cs" ? LangCs : LangEn, fSmall, b, new RectangleF(335, 410, 66, 28), sfH);
                }

                DrawDivider(g, 448);

                // auto-save status line
                using (var sfS = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                using (var b = new SolidBrush(SaveFailed ? WarningColor : MutedColor))
                    g.DrawString(SaveFailed ? StatusSaveFailed : StatusSaved, fSmall, b, new RectangleF(20, 456, 380, 16), sfS);

                // footer buttons
                Color pillFill = Glass.Tint(24, 54), pillHover = Glass.Tint(46, 68);
                DrawButton(g, RAbout, hover == HAbout, BtnAbout, pillFill, pillHover, LabelColor);
                DrawButton(g, RFolder, hover == HFolder, BtnFolder, pillFill, pillHover, LabelColor);
                DrawButton(g, RReset, hover == HReset, BtnReset, pillFill, pillHover, LabelColor);
                Color dangerFill = Glass.Enabled ? Color.FromArgb(120, 190, 74, 80) : Color.FromArgb(104, 58, 62);
                Color dangerHover = Glass.Enabled ? Color.FromArgb(176, 204, 82, 88) : Color.FromArgb(150, 70, 74);
                DrawButton(g, RUninstall, hover == HUninstall, BtnUninstall, dangerFill, dangerHover, Color.FromArgb(255, 236, 236));

                // keyboard focus ring around the focused control
                if (showFocus)
                {
                    switch (focus)
                    {
                        case FScale: DrawFocusRing(g, new Rectangle(130, 86, 180, 24)); break;
                        case FPos: DrawFocusRing(g, PosRect(UiPos)); break;
                        case FGlass: DrawFocusRing(g, RToggleGlass); break;
                        case FStep:
                            for (int i = 0; i < StepVals.Length; i++) if (StepVals[i] == UiStep) DrawFocusRing(g, StepRect(i));
                            break;
                        case FCurve: DrawFocusRing(g, CurveRect(UiCurve)); break;
                        case FStart: DrawFocusRing(g, RToggleStart); break;
                        case FUpd:
                            if (UpdateAvailable && UpdateTag.Length > 0) DrawFocusRing(g, RUpdateBtn);
                            else DrawFocusRing(g, RToggleUpd);
                            break;
                        case FLang: DrawFocusRing(g, LangRect(LanguageToIndex(UiLanguage))); break;
                        case FAbout: DrawFocusRing(g, RAbout); break;
                        case FFolder: DrawFocusRing(g, RFolder); break;
                        case FReset: DrawFocusRing(g, RReset); break;
                        case FUninstall: DrawFocusRing(g, RUninstall); break;
                    }
                }
            }
            Layered.Apply(Handle, buf, Left, Top, 1.0);
        }
    }
}
