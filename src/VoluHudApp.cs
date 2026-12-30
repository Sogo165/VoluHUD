// VoluHUD application logic (ported from the v1.x PowerShell script): message loop + frame animation,
// media state polling (SMTC), volume keys/curve/step, settings panel callbacks, one-time update check.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Windows.Media.Control;

namespace VoluHUD
{
    public class VoluHudApp
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        string logFile = "", langArg = "", uiLang = "en", initialMode = "";
        readonly Stopwatch sw = Stopwatch.StartNew();
        int refresh = 60;
        double frameMs = 1000.0 / 60, lastFrameMs = -1000.0;
        MediaCardForm card;
        SettingsPanelForm panel;
        VolumeBarForm vol;
        AboutForm about = null;
        ConfirmForm confirmDlg = null;
        UninstallForm uninstallDlg = null;
        TrayIcon tray = null;
        bool quitting = false;
        bool settingsShown = false;
        volatile string pendingBalloonTitle = "", pendingBalloonText = "";
        bool autoUpdateNotified = false;
        string txtTrayShow = "Show HUD", txtTraySettings = "Settings…", txtTrayAbout = "About…", txtTrayStartup = "Start with Windows",
            txtTrayUpdates = "Check for updates", txtExit = "Exit";
        string txtUpToDate = "You are up to date ({0}).", txtUpdAvailable = "Update available: {0}.", txtUpdFailed = "Update check failed: {0}.";
        EventWaitHandle ipcExit = null, ipcSettings = null, ipcAbout = null;
        bool pendingUninstall = false, pendingUninstallDeleteSettings = false;
        string savedLanguage = "auto";
        GlobalSystemMediaTransportControlsSessionManager mgr = null;
        GlobalSystemMediaTransportControlsSession activeSession = null;
        int mediaErrors = 0;
        string lastPlayAppId = "";

        // last known media (kept when the session disappears so the card can show stale info disabled)
        bool mHasData = false;
        string mTitle = "", mArtist = "", mAppId = "", mCoverKey = "";
        Image mCover = null;
        double mProgress = 0;
        string mTimeElapsed = "0:00", mTimeTotal = "0:00";
        bool mIsPlaying = false;
        long tlStart = 0, tlEnd = 0, basePos = 0, baseStamp = 0;
        bool playing = false;
        long lastTotalTicks = -1;
        bool? lastPlayState = null;

        // animation state
        bool wasVis = false, cardShown = false, collapsed = false;
        double opacity = 0, fadeStart = 0, fadeFrom = 0;
        int fadeMode = 0; // 0 steady, 1 fade-in, 2 fade-out hide, 3 fade-out toggle
        double visualX = 0, visualY = 0, exitY0 = 0;
        int animFrames = 0;
        double lastProgressPaint = 0, lastRefresh = 0;
        long tickAll = 0;
        double quick1 = 0, quick2 = 0;
        double scale = 1.0;
        string positionKey = "bottom-center";
        int positionIdx = 4;
        double hoverHoldUntil = 0, forceUntil = 0;
        bool dismissed = false;
        double dismissedAt = 0;
        int restLeft = 0, restTop = 0, restRight = 0, restBottom = 0, restCx = 0;
        bool? lastWant = null;
        bool lastVis = false, lastHeld = false;
        double leaveUntil = 0;
        double leaveLinger = 1400.0;

        // own volume bar state
        bool volActive = false;
        double volUntil = 0;
        const double volShowTime = 2000.0, volKeepAlive = 1400.0;
        bool volShown = false;
        int volFadeMode = 0; // 0 steady, 1 fade-in, 2 fade-out hide
        double volFadeStart = 0, volFadeFrom = 0, volOpacity = 0, volVisualX = 0, volVisualY = 0;
        int volAnimFrames = 0;
        double volLevel = -1.0;
        bool volMute = false;
        int volStep = 2;          // % of slider range per volume-key press: 1, 2, 5 or 10
        string volCurve = "windows"; // 'windows' = linear scalar (same curve as Windows), 'db' = logarithmic -60..0 dB
        bool volInit = false;
        double nextVolPoll = 0, lastVolLogAt = -1000.0;

        bool volGlass = true; // glass appearance (false = plain translucent surface)

        // update check (notify only; one coordinator + one atomic result)
        bool volUpdateCheck = true;
        string volLanguage = "auto"; // auto | cs | en (persisted setting)
        readonly UpdateService updateSvc = new UpdateService();
        UpdateResult lastUpdateSnap = null;
        int balloonMode = 0; // 0 none, 1 auto (balloon only when an update is found), 2 tray manual (balloon always)

        Dictionary<string, string> aumidCache = new Dictionary<string, string>();

        public bool PendingUninstall { get { return pendingUninstall; } }
        public bool PendingUninstallDeleteSettings { get { return pendingUninstallDeleteSettings; } }
        public string SavedLanguage { get { return savedLanguage; } }

        public VoluHudApp(string logFile, string lang, string initialMode)
        {
            this.logFile = logFile ?? "";
            this.langArg = lang ?? "";
            this.initialMode = initialMode ?? "";
        }

        public void Log(string m)
        {
            if (string.IsNullOrEmpty(logFile)) return;
            try { File.AppendAllText(logFile, DateTime.Now.ToString("HH:mm:ss.fff") + " " + m + "\r\n", new UTF8Encoding(false)); }
            catch { }
        }

        string Now
        {
            get { return sw.Elapsed.TotalMilliseconds.ToString("F1", Inv); }
        }

        // ---------- language ----------

        // Applies localized strings to every window / tray item and re-renders whatever is alive.
        void ApplyLanguage(string lang)
        {
            uiLang = (lang == "cs") ? "cs" : "en";
            bool cs = uiLang == "cs";
            MediaCardForm.NoMediaText = cs ? "Nic se nep\u0159ehr\u00E1v\u00E1" : "Nothing playing";
            SettingsPanelForm.ApplyLanguage(uiLang);
            AboutForm.ApplyLanguage(uiLang);
            UninstallForm.ApplyLanguage(uiLang);
            ConfirmForm.ApplyLanguage(uiLang);
            if (cs)
            {
                txtTrayShow = "Zobrazit HUD";
                txtTraySettings = "Nastaven\u00ED\u2026";
                txtTrayAbout = "O aplikaci\u2026";
                txtTrayStartup = "Start s Windows";
                txtTrayUpdates = "Zkontrolovat aktualizace";
                txtExit = "Ukon\u010Dit";
                txtUpToDate = "M\u00E1te nejnov\u011Bj\u0161\u00ED verzi ({0}).";
                txtUpdAvailable = "K dispozici je aktualizace {0}.";
                txtUpdFailed = "Kontrola aktualizac\u00ED selhala: {0}";
            }
            else
            {
                txtTrayShow = "Show HUD";
                txtTraySettings = "Settings\u2026";
                txtTrayAbout = "About\u2026";
                txtTrayStartup = "Start with Windows";
                txtTrayUpdates = "Check for updates";
                txtExit = "Exit";
                txtUpToDate = "You are up to date ({0}).";
                txtUpdAvailable = "Update available: {0}.";
                txtUpdFailed = "Update check failed: {0}";
            }
            if (tray != null) tray.SetTexts(txtTrayShow, txtTraySettings, txtTrayAbout, txtTrayStartup, txtTrayUpdates, txtExit, Program.AppName + " " + Program.Version);
            if (panel != null)
            {
                panel.SetTitle(Program.AppName + " " + SettingsPanelForm.TitleText);
                panel.SetLanguage(volLanguage, uiLang);
                panel.Render();
            }
            try { if (about != null) about.Render(); } catch { }
            try { if (confirmDlg != null) confirmDlg.Render(); } catch { }
            try { if (uninstallDlg != null) uninstallDlg.Render(); } catch { }
            try { if (card != null) card.Render(); } catch { }
            try { if (vol != null) vol.Render(); } catch { }
        }

        // ---------- volume curve ----------

        // Slider position p (0..1, what the bar shows) <-> CoreAudio master volume scalar s (0..1 linear amplitude):
        //   windows: s = p                     (same response as Windows: 50 % = 0.5 amplitude)
        //   db:      p is linear in decibels, -60 dB at 0 % .. 0 dB at 100 %  ->  s = 10^(-60*(1-p)/20)
        double PositionFromScalar(double s)
        {
            if (s <= 0.0) return 0.0;
            if (s >= 1.0) return 1.0;
            if (volCurve == "db")
            {
                double p = 1.0 + (20.0 * Math.Log10(s)) / 60.0;
                if (p < 0.0) p = 0.0;
                if (p > 1.0) p = 1.0;
                return p;
            }
            return s;
        }
        double ScalarFromPosition(double p)
        {
            if (p <= 0.0) return 0.0;
            if (p >= 1.0) return 1.0;
            if (volCurve == "db") return Math.Pow(10.0, (-60.0 * (1.0 - p)) / 20.0);
            return p;
        }
        string GetVolumeReadout(double p)
        {
            if (volCurve == "db")
            {
                double db = -60.0 * (1.0 - p);
                if (db > -0.05) db = 0.0;
                return db.ToString("0.0", Inv) + " dB";
            }
            return (p * 100.0).ToString("N0") + " %";
        }
        double UpdateVolumeBar(double scalar, bool mute)
        {
            vol.DbMode = (volCurve == "db");
            double p = PositionFromScalar(scalar);
            try { vol.SetState((float)p, mute); } catch { }
            return p;
        }

        // ---------- settings ----------

        void LoadSettings()
        {
            AppSettings s = SettingsStore.Load();
            scale = s.Scale;
            positionKey = s.Position;
            volStep = s.Step;
            volCurve = s.Curve;
            volUpdateCheck = s.UpdateCheck;
            volGlass = s.Glass;
            volLanguage = SettingsStore.NormalizeLanguage(s.Language) ?? "auto";
            savedLanguage = volLanguage;
            if (!SettingsPanelForm.IsValidStep(volStep)) volStep = 2;
            string ck = SettingsStore.NormalizeCurve(volCurve);
            volCurve = ck ?? "windows";
            positionIdx = SettingsPanelForm.KeyToIndex(positionKey);
            if (positionIdx < 0) { positionIdx = 4; positionKey = "bottom-center"; }
        }
        bool SaveSettings()
        {
            string err;
            bool ok = SettingsStore.Save(scale, positionKey, volStep, volCurve, volUpdateCheck, volGlass, volLanguage, out err);
            if (!ok) Log("settings save failed: " + err);
            if (panel != null) panel.SetSaveFailed(!ok);
            return ok;
        }
        void SyncPanelValues()
        {
            if (panel == null) return;
            panel.SetScale(scale);
            panel.SetPos(positionIdx);
            panel.SetStep(volStep);
            panel.SetCurve(SettingsPanelForm.CurveToIndex(volCurve));
            panel.SetGlass(volGlass);
            panel.SetStartup(Autostart.IsEnabled());
            panel.SetUpdateCheck(volUpdateCheck);
            panel.SetLanguage(volLanguage, uiLang);
            UpdateResult s = updateSvc.Current;
            panel.SetUpdate(s.Status == UpdateStatus.Available, s.Tag);
        }
        void ApplySettingsToForms()
        {
            Glass.Enabled = volGlass;
            card.HudAtTop = positionKey.StartsWith("top-", StringComparison.Ordinal);
            card.SetScale(scale);
            SyncPanelValues();
            vol.SetScale(scale);
            vol.DbMode = (volCurve == "db");
            ApplyUpdateToAbout();
        }

        // ---------- main ----------

        public int Run()
        {
            int rc = 1;
            try
            {
                // named events from a second process (--settings / --about / --stop / --install / --uninstall)
                try { ipcExit = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceControl.ExitEventName); } catch { }
                try { ipcSettings = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceControl.SettingsEventName); } catch { }
                try { ipcAbout = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceControl.AboutEventName); } catch { }

                CardNative.SetProcessDPIAware();
                CardNative.timeBeginPeriod(1);
                try { ServicePointManagerSecurity(); } catch { }
                // settings first: the saved Language setting must be known before any UI text is applied
                LoadSettings();
                ApplyLanguage(Localization.FromSavedSetting(savedLanguage, langArg, Environment.GetEnvironmentVariable("VOLUHUD_LANG")));
                refresh = DisplayInfo.PrimaryRefreshRate();
                frameMs = 1000.0 / refresh;
                try { mgr = WinRt.Await(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 1000); }
                catch (Exception ex) { Log("SMTC manager error: " + ex.Message); }
                try { if (!MediaKeys.Install()) throw new Exception("SetWindowsHookEx failed"); }
                catch (Exception ex) { Log("media key hook install error: " + ex.Message); }

                card = new MediaCardForm();
                panel = new SettingsPanelForm();
                vol = new VolumeBarForm();
                card.ShowInTaskbar = false;

                ApplySettingsToForms();
                // first start / migration / incomplete stores: write normalized values to both stores.
                // When both already hold all seven values, leave them untouched (no rewriting on every start).
                if (!SettingsStore.IsComplete())
                {
                    string serr;
                    if (!SettingsStore.Save(scale, positionKey, volStep, volCurve, volUpdateCheck, volGlass, volLanguage, out serr))
                        Log("settings migration save failed: " + serr);
                }
                try { Uninstaller.RefreshIfOwned(Program.ExePath); } catch { }
                Log(string.Format(Inv, "settings: scale={0}, position={1}, step={2}%, curve={3}, lang={4} (saved={5}), startup={6}, updatecheck={7}, glass={8}",
                    (scale * 100.0).ToString("0", Inv) + "%", positionKey, volStep, volCurve, uiLang, savedLanguage,
                    Autostart.IsEnabled() ? "on" : "off", volUpdateCheck ? "on" : "off", volGlass ? "on" : "off"));

                WireEvents();
                SetupTray();
                SetupUpdateCheck();

                if (initialMode == "settings") OpenSettings();
                else if (initialMode == "about") ShowAbout();

                UpdateMediaState();
                lastFrameMs = sw.Elapsed.TotalMilliseconds;
                double nextFrameMs = lastFrameMs + frameMs;
                Log(string.Format(Inv, "started; refresh={0} Hz, frame={1:N2} ms", refresh, frameMs));

                while (!quitting)
                {
                    try { Application.DoEvents(); }
                    catch (Exception ex) { Log("DoEvents error: " + ex.Message); }
                    double now = sw.Elapsed.TotalMilliseconds;
                    if (now >= nextFrameMs - 0.6)
                    {
                        try { InvokeFrame(now); }
                        catch (Exception ex) { Log("frame error: " + ex.Message); }
                        nextFrameMs += frameMs;
                        if (nextFrameMs < now - 3.0 * frameMs) nextFrameMs = now + frameMs;
                    }
                    if (cardShown || fadeMode != 0) Thread.Sleep(1); else Thread.Sleep(10);
                }
                Log("exit requested");
                rc = 0;
            }
            catch (Exception ex)
            {
                Log("fatal: " + ex);
                rc = 1;
            }
            finally
            {
                Shutdown();
            }
            return rc;
        }

        // Single cleanup path for normal exit, fatal errors and the in-app uninstaller.
        void Shutdown()
        {
            try { if (uninstallDlg != null) { uninstallDlg.Hide(); uninstallDlg.Dispose(); uninstallDlg = null; } } catch { }
            try { if (confirmDlg != null) { confirmDlg.Hide(); confirmDlg.Dispose(); confirmDlg = null; } } catch { }
            try { if (about != null) { about.Hide(); about.Dispose(); about = null; } } catch { }
            try { if (panel != null) { panel.Hide(); panel.Dispose(); panel = null; } } catch { }
            try { if (tray != null) { tray.Dispose(); tray = null; } } catch { }
            try { MediaKeys.Uninstall(); } catch { }
            try { if (card != null) { card.Hide(); card.Dispose(); card = null; } } catch { }
            try { if (vol != null) { vol.Hide(); vol.Dispose(); vol = null; } } catch { }
            try { CardNative.timeEndPeriod(1); } catch { }
            try { if (ipcExit != null) { ipcExit.Dispose(); ipcExit = null; } } catch { }
            try { if (ipcSettings != null) { ipcSettings.Dispose(); ipcSettings = null; } } catch { }
            try { if (ipcAbout != null) { ipcAbout.Dispose(); ipcAbout = null; } } catch { }
            try { mgr = null; } catch { }
        }

        // ---------- tray icon ----------

        void SetupTray()
        {
            try
            {
                tray = new TrayIcon();
                tray.SetTexts(txtTrayShow, txtTraySettings, txtTrayAbout, txtTrayStartup, txtTrayUpdates, txtExit,
                    Program.AppName + " " + Program.Version);
                tray.QueryStartup = delegate { return Autostart.IsEnabled(); };
                tray.SetStartup(Autostart.IsEnabled());
                tray.OnShow = delegate { ShowHudFromTray(); };
                tray.OnSettings = delegate { OpenSettings(); };
                tray.OnAbout = delegate { ShowAbout(); };
                tray.OnStartupToggle = delegate { ToggleStartupFromTray(); };
                tray.OnCheckUpdates = delegate { CheckUpdatesFromTray(); };
                tray.OnUpdateClick = delegate { OpenUpdatePage(); };
                tray.OnExit = delegate
                {
                    Log("tray -> exit");
                    quitting = true;
                };
            }
            catch (Exception ex) { Log("tray error: " + ex.Message); }
        }

        void ShowHudFromTray()
        {
            try
            {
                double now = sw.Elapsed.TotalMilliseconds;
                dismissed = false;
                forceUntil = now + 3500.0;
                RequestQuickRefresh();
                Log("tray -> show hud");
            }
            catch (Exception ex) { Log("tray show error: " + ex.Message); }
        }

        void ToggleStartupFromTray()
        {
            try
            {
                bool on = !Autostart.IsEnabled();
                bool ok = Autostart.SetEnabled(on);
                bool cur = Autostart.IsEnabled();
                if (tray != null) tray.SetStartup(cur);
                if (panel != null) panel.SetStartup(cur);
                Log("startup -> " + (on ? "on" : "off") + " (Run key " + (ok ? "updated" : "failed") + ")");
            }
            catch (Exception ex) { Log("startup error: " + ex.Message); }
        }

        void QueueBalloon(string title, string text)
        {
            pendingBalloonTitle = title ?? "";
            pendingBalloonText = text ?? "";
        }

        // ---------- settings window ----------

        void OpenSettings()
        {
            try
            {
                if (settingsShown)
                {
                    if (!panel.Visible) panel.Show();
                    InstanceControl.ForceForeground(panel);
                    panel.Render();
                    return;
                }
                if (collapsed)
                {
                    collapsed = false;
                    try { card.SetCollapsed(false); } catch { }
                    try { card.Render(); } catch { }
                }
                dismissed = false;
                settingsShown = true;
                SyncPanelValues();
                panel.ResetHover();
                bool hudAtTop = positionKey.StartsWith("top-", StringComparison.Ordinal);
                panel.PlaceForHud(Screen.FromPoint(Cursor.Position).WorkingArea, hudAtTop);
                card.SettingsMode = true;
                try { card.Render(); } catch { }
                panel.Show();
                panel.Render();
                InstanceControl.ForceForeground(panel);
                RequestQuickRefresh();
                Log("settings window shown at " + panel.Left + "," + panel.Top);
            }
            catch (Exception ex) { Log("settings window error: " + ex.Message); }
        }

        void CloseSettings()
        {
            if (!settingsShown) return;
            HideDialogs();
            settingsShown = false;
            try { panel.Hide(); } catch { }
            try { card.SettingsMode = false; card.Render(); } catch { }
            Log("settings window closed");
        }

        // Hides About / Reset confirmation / Uninstall dialogs without firing their callbacks.
        void HideDialogs()
        {
            try { if (about != null && about.Visible) about.Hide(); } catch { }
            try { if (confirmDlg != null && confirmDlg.Visible) confirmDlg.Hide(); } catch { }
            try { if (uninstallDlg != null && uninstallDlg.Visible) uninstallDlg.Hide(); } catch { }
        }

        Point DialogAnchor()
        {
            if (settingsShown && panel != null && panel.Visible)
                return new Point(panel.Left + panel.Width / 2, panel.Top + panel.Height / 2);
            return Cursor.Position;
        }

        // When the HUD position flips to the other half of the screen (position buttons / Reset), move the
        // Settings window to the opposite half too so the live HUD preview never covers the window.
        void KeepSettingsOppositeHud()
        {
            try
            {
                if (!settingsShown || panel == null || !panel.Visible) return;
                bool hudAtTop = positionKey.StartsWith("top-", StringComparison.Ordinal);
                panel.PlaceForHud(Screen.FromRectangle(panel.Bounds).WorkingArea, hudAtTop);
            }
            catch { }
        }

        // Keeps the active Settings window / dialog in the foreground when the topmost HUD card or volume bar
        // re-appears (toggling their TopMost flag can hand them the foreground).
        void RestoreForeground()
        {
            try
            {
                if (about != null && about.Visible) { InstanceControl.ForceForeground(about); return; }
                if (confirmDlg != null && confirmDlg.Visible) { InstanceControl.ForceForeground(confirmDlg); return; }
                if (uninstallDlg != null && uninstallDlg.Visible) { InstanceControl.ForceForeground(uninstallDlg); return; }
                if (settingsShown && panel != null && panel.Visible) InstanceControl.ForceForeground(panel);
            }
            catch { }
        }

        void ShowAbout()
        {
            try
            {
                if (about == null)
                {
                    about = new AboutForm();
                    about.OnClose = delegate { HideAbout(); };
                    about.OnOpenRepo = delegate { OpenUrl(UpdateChecker.RepoUrl); };
                    about.OnOpenReleases = delegate { OpenUrl(UpdateChecker.RepoUrl + "/releases"); };
                    about.OnCheckUpdates = delegate { CheckUpdatesFromAbout(); };
                    about.OnOpenUpdate = delegate { OpenUpdatePage(); };
                }
                ApplyUpdateToAbout();
                about.CenterOnScreen(DialogAnchor());
                if (settingsShown) { try { about.Owner = panel; } catch { } }
                about.Show();
                about.Render();
                InstanceControl.ForceForeground(about);
                Log("about window shown");
            }
            catch (Exception ex) { Log("about window error: " + ex.Message); }
        }

        void HideAbout()
        {
            if (about == null) return;
            try { about.Hide(); } catch { }
            if (settingsShown) InstanceControl.ForceForeground(panel);
            Log("about window closed");
        }

        void ShowResetConfirm()
        {
            try
            {
                if (confirmDlg == null)
                {
                    confirmDlg = new ConfirmForm();
                    confirmDlg.OnCancel = delegate { HideConfirm(); };
                    confirmDlg.OnConfirm = delegate { HideConfirm(); ResetAllSettings(); };
                }
                confirmDlg.CenterOnScreen(DialogAnchor());
                if (settingsShown) { try { confirmDlg.Owner = panel; } catch { } }
                confirmDlg.Show();
                confirmDlg.Render();
                InstanceControl.ForceForeground(confirmDlg);
                Log("reset confirm shown");
            }
            catch (Exception ex) { Log("reset dialog error: " + ex.Message); }
        }

        void HideConfirm()
        {
            if (confirmDlg == null) return;
            try { confirmDlg.Hide(); } catch { }
            if (settingsShown) InstanceControl.ForceForeground(panel);
        }

        void ResetAllSettings()
        {
            try
            {
                scale = 1.0;
                positionKey = "bottom-center"; positionIdx = 4;
                volStep = 2; volCurve = "windows";
                volUpdateCheck = true; volGlass = true;
                volLanguage = "auto"; savedLanguage = "auto";
                // autostart (HKCU Run entry) is system state, not a setting: left untouched
                ApplyLanguage(Localization.AutoLang());
                ApplySettingsToForms();
                panel.ResetHover();
                SaveSettings();
                KeepSettingsOppositeHud();
                RequestQuickRefresh();
                Log("settings reset to defaults");
                if (volUpdateCheck) StartAutoUpdateCheck();
            }
            catch (Exception ex) { Log("reset error: " + ex.Message); }
        }

        void OpenSettingsFolder()
        {
            try
            {
                Directory.CreateDirectory(SettingsStore.Dir);
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + SettingsStore.Dir + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
                Log("open settings folder -> " + SettingsStore.Dir);
            }
            catch (Exception ex) { Log("open folder error: " + ex.Message); }
        }

        void ShowUninstallDialog()
        {
            try
            {
                if (pendingUninstall) return;
                if (uninstallDlg == null)
                {
                    uninstallDlg = new UninstallForm();
                    uninstallDlg.OnCancel = delegate { HideUninstallDialog(); };
                    uninstallDlg.OnConfirm = delegate(bool del) { OnUninstallConfirmed(del); };
                }
                uninstallDlg.PrepareForShow(false);
                uninstallDlg.CenterOnScreen(DialogAnchor());
                if (settingsShown) { try { uninstallDlg.Owner = panel; } catch { } }
                uninstallDlg.Show();
                uninstallDlg.Render();
                InstanceControl.ForceForeground(uninstallDlg);
                Log("uninstall dialog shown");
            }
            catch (Exception ex) { Log("uninstall dialog error: " + ex.Message); }
        }

        void HideUninstallDialog()
        {
            if (uninstallDlg == null) return;
            try { uninstallDlg.Hide(); } catch { }
            if (settingsShown) InstanceControl.ForceForeground(panel);
            Log("uninstall canceled");
        }

        void OnUninstallConfirmed(bool deleteSettings)
        {
            if (pendingUninstall) return;
            pendingUninstall = true;
            pendingUninstallDeleteSettings = deleteSettings;
            Log("uninstall confirmed (deleteSettings=" + (deleteSettings ? "True" : "False") + ")");
            try { if (uninstallDlg != null) uninstallDlg.Hide(); } catch { }
            quitting = true;
        }

        static void ServicePointManagerSecurity()
        {
            try { System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072; } catch { }
        }

        // ---------- update check (single coordinator) ----------

        void SetupUpdateCheck()
        {
            if (volUpdateCheck) StartAutoUpdateCheck();
        }

        void StartAutoUpdateCheck()
        {
            if (!volUpdateCheck) return;
            if (updateSvc.Busy) return;
            UpdateStatus st = updateSvc.Current.Status;
            if (st == UpdateStatus.UpToDate || st == UpdateStatus.Available) return; // already checked successfully in this run
            if (StartUpdateCheck(2500, true, 1)) Log("update check -> auto scheduled");
        }

        // Runs regardless of the UpdateCheck setting (that preference only controls the automatic startup check).
        // balloon: 0 = none (About window shows the live status), 1 = auto, 2 = tray manual check.
        bool StartUpdateCheck(int delayMs, bool automatic, int balloon)
        {
            Func<bool> shouldRun = null;
            if (automatic) shouldRun = delegate { return volUpdateCheck; };
            bool started = updateSvc.CheckAsync(Program.Version, delayMs, shouldRun, null);
            if (started) { balloonMode = balloon; lastUpdateSnap = null; }
            else Log("update check -> already in progress");
            return started;
        }

        // Manual "Check for updates" from the tray menu: reports via balloon.
        void CheckUpdatesFromTray()
        {
            if (StartUpdateCheck(0, false, 2)) Log("update check -> manual (tray)");
        }
        // Manual check from the About window: the window itself shows the status, so no balloon.
        void CheckUpdatesFromAbout()
        {
            if (StartUpdateCheck(0, false, 0)) Log("update check -> manual (about)");
        }

        void ApplyUpdateToAbout()
        {
            if (about == null) return;
            UpdateResult s = updateSvc.Current;
            about.SetUpdateState((int)s.Status, s.Tag, s.Error);
        }

        // Called on the UI loop whenever the coordinator publishes a new snapshot.
        void OnUpdateChanged(UpdateResult snap)
        {
            try
            {
                if (card != null) card.UpdateAvailable = (snap.Status == UpdateStatus.Available);
                if (panel != null) panel.SetUpdate(snap.Status == UpdateStatus.Available, snap.Tag);
                ApplyUpdateToAbout();
                if (snap.Status == UpdateStatus.Checking) { Log("update check -> checking"); return; }
                if (snap.Status == UpdateStatus.NotChecked) { Log("update check -> canceled"); balloonMode = 0; return; }
                if (snap.Status == UpdateStatus.Failed)
                {
                    Log("update check failed: " + snap.Error);
                    if (balloonMode == 2) QueueBalloon(Program.AppName, string.Format(Inv, txtUpdFailed, snap.Error));
                }
                else if (snap.Status == UpdateStatus.Available)
                {
                    Log("update available: " + snap.Tag + " (" + snap.Url + ")");
                    if (balloonMode == 1)
                    {
                        if (!autoUpdateNotified)
                        {
                            autoUpdateNotified = true;
                            QueueBalloon(Program.AppName, string.Format(Inv, txtUpdAvailable, snap.Tag));
                        }
                    }
                    else if (balloonMode == 2) QueueBalloon(Program.AppName, string.Format(Inv, txtUpdAvailable, snap.Tag));
                }
                else if (snap.Status == UpdateStatus.UpToDate)
                {
                    Log("update check: up to date (" + Program.Version + ")");
                    if (balloonMode == 2) QueueBalloon(Program.AppName, string.Format(Inv, txtUpToDate, Program.Version));
                }
                balloonMode = 0;
            }
            catch (Exception ex) { Log("update state error: " + ex.Message); }
        }

        void OpenUpdatePage()
        {
            UpdateResult s = updateSvc.Current;
            if (s.Status == UpdateStatus.Available) OpenUrl(s.Url);
        }

        void OpenUrl(string url)
        {
            try
            {
                if (string.IsNullOrEmpty(url)) return;
                if (!url.StartsWith("https://github.com/Sogo165/VoluHUD", StringComparison.OrdinalIgnoreCase)) return;
                ProcessStartInfo psi = new ProcessStartInfo(url);
                psi.UseShellExecute = true;
                Process.Start(psi);
                Log("open url -> " + url);
            }
            catch (Exception ex) { Log("open url error: " + ex.Message); }
        }

        // ---------- callbacks ----------

        void WireEvents()
        {
            card.OnPrev = delegate
            {
                var s = activeSession;
                if (s != null)
                {
                    try { if (WinRt.Await(s.TrySkipPreviousAsync(), 300)) RequestQuickRefresh(); }
                    catch { }
                }
            };
            card.OnPlayPause = delegate
            {
                var s = activeSession;
                if (s != null)
                {
                    try
                    {
                        bool ok = WinRt.Await(s.TryTogglePlayPauseAsync(), 300);
                        if (ok)
                        {
                            long nowTick = Stopwatch.GetTimestamp();
                            long pos = basePos;
                            if (playing) pos += (long)((nowTick - baseStamp) * 10000000.0 / Stopwatch.Frequency);
                            if (tlEnd > tlStart && pos > tlEnd) pos = tlEnd;
                            basePos = pos; baseStamp = nowTick;
                            playing = !playing;
                            card.IsPlaying = playing;
                            card.Render();
                            RequestQuickRefresh();
                            Log("click playpause -> playing=" + (playing ? "True" : "False"));
                        }
                    }
                    catch { }
                }
            };
            card.OnNext = delegate
            {
                var s = activeSession;
                if (s != null)
                {
                    try { if (WinRt.Await(s.TrySkipNextAsync(), 300)) RequestQuickRefresh(); }
                    catch { }
                }
            };
            card.OnSeek = delegate(double f)
            {
                var s = activeSession;
                if (s != null && tlEnd > tlStart)
                {
                    try
                    {
                        long ticks = (long)(tlStart + f * (tlEnd - tlStart));
                        WinRt.Await(s.TryChangePlaybackPositionAsync(ticks), 250);
                        basePos = ticks; baseStamp = Stopwatch.GetTimestamp();
                        RequestQuickRefresh();
                        Log("click seek " + f.ToString(Inv));
                    }
                    catch { }
                }
            };
            vol.OnSeek = delegate(double f)
            {
                try
                {
                    // f is the slider position (0..1); the curve maps it to the CoreAudio scalar
                    if (f < 0.0) f = 0.0; if (f > 1.0) f = 1.0;
                    double now = sw.Elapsed.TotalMilliseconds;
                    double scalar = ScalarFromPosition(f);
                    if (volMute) { VolumeProbe.SetMute(false); volMute = false; }
                    VolumeProbe.Set((float)scalar);
                    volLevel = scalar;
                    vol.DbMode = (volCurve == "db");
                    vol.SetState((float)f, false);
                    volActive = true;
                    volUntil = now + volShowTime;
                    hoverHoldUntil = now + 1500.0;
                    if ((now - lastVolLogAt) > 150.0)
                    {
                        lastVolLogAt = now;
                        Log("volume slider -> " + GetVolumeReadout(f) + string.Format(Inv, " (scalar {0:F3})", scalar));
                    }
                }
                catch (Exception ex) { Log("volume slider error: " + ex.Message); }
            };
            vol.OnToggleMute = delegate
            {
                try
                {
                    double now = sw.Elapsed.TotalMilliseconds;
                    bool m = !volMute;
                    VolumeProbe.SetMute(m);
                    volMute = m;
                    double lv = volLevel < 0.0 ? 0.0 : volLevel;
                    vol.DbMode = (volCurve == "db");
                    vol.SetState((float)PositionFromScalar(lv), m);
                    volActive = true;
                    volUntil = now + volShowTime;
                    hoverHoldUntil = now + 1500.0;
                    Log("volume mute -> " + (m ? "True" : "False"));
                }
                catch (Exception ex) { Log("volume mute error: " + ex.Message); }
            };
            card.OnOpenPlayer = delegate
            {
                try
                {
                    string appId = "";
                    if (activeSession != null) { try { appId = activeSession.SourceAppUserModelId ?? ""; } catch { } }
                    IntPtr h = PlayerLocator.FindPlayerWindow(appId, mTitle, activeSession, lastPlayAppId, aumidCache);
                    if (h != IntPtr.Zero) { CardNative.OpenWindow(h); Log(string.Format("click open player -> hwnd=0x{0:X}", h.ToInt64())); }
                    else Log("click open player -> no window found");
                }
                catch (Exception ex) { Log("click open player error: " + ex.Message); }
            };
            card.OnCollapseToggle = delegate
            {
                try
                {
                    if (cardShown && fadeMode != 3)
                    {
                        fadeFrom = opacity;
                        fadeStart = sw.Elapsed.TotalMilliseconds;
                        fadeMode = 3;
                        animFrames = 0;
                        Log("toggle collapse requested; now collapsed=" + (collapsed ? "True" : "False"));
                    }
                }
                catch { }
            };
            // gear button: open or bring the Settings window to the front (never a hidden toggle)
            card.OnSettingsToggle = delegate
            {
                try { OpenSettings(); }
                catch { }
            };
            panel.OnScaleChanged = delegate(double s)
            {
                try
                {
                    // live preview while dragging; the value is persisted on commit (slider release / arrow key)
                    scale = s;
                    card.SetScale(s);
                    vol.SetScale(s);
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
                }
                catch { }
            };
            panel.OnScaleCommit = delegate(double s)
            {
                try
                {
                    scale = s;
                    SaveSettings();
                    Log("scale -> " + (s * 100.0).ToString("0", Inv) + "%");
                }
                catch { }
            };
            panel.OnPosChanged = delegate(int i)
            {
                try
                {
                    if (i < 0 || i >= SettingsPanelForm.PosKeys.Length) return;
                    positionIdx = i;
                    positionKey = SettingsPanelForm.PosKeys[i];
                    card.HudAtTop = positionKey.StartsWith("top-", StringComparison.Ordinal);
                    try { card.Render(); } catch { }
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
                    SaveSettings();
                    KeepSettingsOppositeHud();
                    Log("position -> " + positionKey + " (" + SettingsPanelForm.PosNames[i] + ")");
                }
                catch { }
            };
            panel.OnStepChanged = delegate(int pct)
            {
                try
                {
                    if (!SettingsPanelForm.IsValidStep(pct)) return;
                    volStep = pct;
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
                    SaveSettings();
                    Log("volume step -> " + pct + "%");
                }
                catch { }
            };
            panel.OnCurveChanged = delegate(int i)
            {
                try
                {
                    if (i < 0 || i >= SettingsPanelForm.CurveKeys.Length) return;
                    volCurve = SettingsPanelForm.CurveKeys[i];
                    vol.DbMode = (volCurve == "db");
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
                    SaveSettings();
                    double lvNow = volLevel < 0.0 ? 0.0 : volLevel;
                    double pNow = PositionFromScalar(lvNow);
                    vol.DbMode = (volCurve == "db");
                    vol.SetState((float)pNow, volMute);
                    Log("volume curve -> " + volCurve + " (now " + GetVolumeReadout(pNow) + ", scalar " + lvNow.ToString("F3", Inv) + ")");
                }
                catch { }
            };
            panel.OnGlassToggled = delegate(bool on)
            {
                try
                {
                    volGlass = on;
                    Glass.Enabled = on;
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
                    try { card.Render(); } catch { }
                    try { vol.Render(); } catch { }
                    try { panel.Render(); } catch { }
                    try { if (about != null) about.Render(); } catch { }
                    try { if (confirmDlg != null) confirmDlg.Render(); } catch { }
                    try { if (uninstallDlg != null) uninstallDlg.Render(); } catch { }
                    SaveSettings();
                    Log("appearance -> " + (on ? "glass" : "plain"));
                }
                catch { }
            };
            panel.OnStartupToggled = delegate(bool on)
            {
                try
                {
                    bool ok = Autostart.SetEnabled(on);
                    bool cur = Autostart.IsEnabled();
                    if (!ok || cur != on) { panel.SetStartup(cur); } else { panel.SetStartup(on); }
                    if (tray != null) tray.SetStartup(cur);
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
                    Log("startup -> " + (on ? "on" : "off") + " (Run key " + (ok ? "updated" : "failed") + ")");
                }
                catch { }
            };
            panel.OnUpdateCheckToggled = delegate(bool on)
            {
                try
                {
                    volUpdateCheck = on;
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
                    SaveSettings();
                    Log("update check -> " + (on ? "on" : "off"));
                    if (on) StartAutoUpdateCheck();
                }
                catch { }
            };
            panel.OnLanguageChanged = delegate(string key)
            {
                try
                {
                    string k = SettingsStore.NormalizeLanguage(key) ?? "auto";
                    volLanguage = k; savedLanguage = k;
                    string eff = (k == "auto") ? Localization.AutoLang() : k;
                    ApplyLanguage(eff);
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
                    SaveSettings();
                    Log("language -> " + k + " (" + eff + ")");
                }
                catch { }
            };
            panel.OnOpenUpdate = delegate { OpenUpdatePage(); };
            panel.OnOpenAbout = delegate { ShowAbout(); };
            panel.OnOpenFolder = delegate { OpenSettingsFolder(); };
            panel.OnReset = delegate { ShowResetConfirm(); };
            panel.OnUninstall = delegate { ShowUninstallDialog(); };
            panel.OnClose = delegate { CloseSettings(); };
            card.OnClose = delegate
            {
                try
                {
                    // the X button closes everything right away: card, settings window and volume bar (no waiting for the auto-hide timer)
                    CloseSettings();
                    forceUntil = 0.0; leaveUntil = 0.0; hoverHoldUntil = 0.0;
                    dismissed = true;
                    dismissedAt = sw.Elapsed.TotalMilliseconds;
                    opacity = 0.0; fadeMode = 0; animFrames = 0;
                    quick1 = 0.0; quick2 = 0.0;
                    card.VisualOpacity = 0.0;
                    try { card.Hide(); card.ClearHover(); } catch { }
                    cardShown = false;
                    wasVis = false;
                    volActive = false; volUntil = 0.0;
                    volOpacity = 0.0; volFadeMode = 0; volAnimFrames = 0;
                    vol.VisualOpacity = 0.0;
                    try { vol.Hide(); vol.ClearHover(); } catch { }
                    volShown = false;
                    lastWant = null; lastVis = false; lastHeld = false;
                    Log("click close -> card + settings + volume bar hidden");
                }
                catch (Exception ex) { Log("click close error: " + ex.Message); }
            };
        }

        // ---------- layout helpers ----------

        void RequestQuickRefresh()
        {
            double n = sw.Elapsed.TotalMilliseconds;
            quick1 = n + 200.0;
            quick2 = n + 650.0;
        }
        // Layout of the app's own volume bar + media card for the chosen screen position.
        // Returns (vx, vy, cx, cy) = window top-left corners of the volume bar and of the card.
        // top-*:    volume bar at the very top, media card right below it
        // bottom-*: volume bar at the very bottom, media card right above it
        // (both windows carry Pad*scale px of transparent padding around the visible content)
        double[] GetGroupPos()
        {
            double s = scale;
            double pad = MediaCardForm.Pad * s;
            double barVh = VolumeBarForm.BarH * s;
            double cardVh = (collapsed ? MediaCardForm.StripH : MediaCardForm.CardH) * s;
            double vw = vol.Width, vh = vol.Height;
            double cw = card.Width, ch = card.Height;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            double m = 16.0;
            double gap = 10.0 * s; // same spacing in expanded and collapsed (strip) states
            bool isTop = positionKey.StartsWith("top-", StringComparison.Ordinal);
            double vx;
            switch (positionKey)
            {
                case "top-left":
                case "bottom-left": vx = wa.Left + m - pad; break;
                case "top-right":
                case "bottom-right": vx = wa.Right - m + pad - vw; break;
                default: vx = wa.Left + (wa.Width - vw) / 2.0; break;
            }
            double vy, cy;
            if (isTop)
            {
                vy = wa.Top + m - pad;
                cy = vy + barVh + gap;
            }
            else
            {
                vy = wa.Bottom - m - pad - barVh;
                cy = vy - gap - cardVh;
            }
            double cx = vx + (vw - cw) / 2.0;
            return new double[] { Math.Round(vx), Math.Round(vy), Math.Round(cx), Math.Round(cy) };
        }
        double[] GetCardPos()
        {
            double[] gp = GetGroupPos();
            return new double[] { gp[2], gp[3] };
        }
        bool TestPointerInHotArea(int x, int y)
        {
            try
            {
                double s = scale;
                int padPx = (int)Math.Round(MediaCardForm.Pad * s);
                int mvw = collapsed ? 96 : 300;
                int mvh = collapsed ? 24 : 90;
                double cl = card.Left + padPx - 4, ct = card.Top + padPx - 4;
                double cr = cl + mvw * s + 8, cb = ct + mvh * s + 8;
                if (x >= cl && x < cr && y >= ct && y < cb) return true;
                if (volShown)
                {
                    // over the app's own volume bar (visible area)
                    double vl = vol.Left + padPx - 4, vt = vol.Top + padPx - 4;
                    double vr = vl + 300 * s + 8, vb = vt + 50 * s + 8;
                    if (x >= vl && x < vr && y >= vt && y < vb) return true;
                    // narrow gap between the card and the volume bar (expanded card has the same virtual width as the bar)
                    if (!collapsed)
                    {
                        double gy1 = Math.Min(ct, vt), gy2 = Math.Max(cb, vb);
                        if (x >= cl && x < cr && y >= gy1 && y < gy2) return true;
                    }
                }
            }
            catch { }
            return false;
        }
        bool GetHoverHeld(double now)
        {
            try
            {
                if (!cardShown) return false;
                if (dismissed) return false;
                if (volShown && vol.IsDragging) return true;
                if (now < hoverHoldUntil) return true;
                Point p = Cursor.Position;
                if (TestPointerInHotArea(p.X, p.Y)) return true;
            }
            catch { }
            return false;
        }

        // ---------- media (SMTC) ----------

        bool IsPlayingSession(GlobalSystemMediaTransportControlsSession s)
        {
            try { return s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
            catch { return false; }
        }

        void UpdateMediaState()
        {
            try
            {
                double nowMs = sw.Elapsed.TotalMilliseconds;
                lastRefresh = nowMs;
                if (mgr == null)
                {
                    mgr = WinRt.Await(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 500);
                }
                if (mgr == null) return;
                GlobalSystemMediaTransportControlsSession cur = null;
                try { cur = mgr.GetCurrentSession(); } catch { }
                var sessions = mgr.GetSessions();
                mediaErrors = 0;
                GlobalSystemMediaTransportControlsSession pick = null;
                if (cur != null && IsPlayingSession(cur)) pick = cur;
                if (pick == null && sessions != null)
                {
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        var s = sessions[i];
                        if (IsPlayingSession(s)) { pick = s; break; }
                    }
                }
                if (pick == null && !string.IsNullOrEmpty(lastPlayAppId) && sessions != null)
                {
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        var s = sessions[i];
                        try { if ((s.SourceAppUserModelId ?? "") == lastPlayAppId) { pick = s; break; } } catch { }
                    }
                }
                if (pick == null) pick = cur;
                if (pick != null)
                {
                    activeSession = pick;
                    bool isPlaying = IsPlayingSession(pick);
                    GlobalSystemMediaTransportControlsSessionMediaProperties props = null;
                    try { props = WinRt.Await(pick.TryGetMediaPropertiesAsync(), 200); } catch { }
                    string title = "", artist = "";
                    Windows.Storage.Streams.IRandomAccessStreamReference thumb = null;
                    if (props != null)
                    {
                        title = props.Title ?? ""; artist = props.Artist ?? ""; thumb = props.Thumbnail;
                        if (title.Length == 0) title = props.AlbumTitle ?? "";
                    }
                    else
                    {
                        title = mTitle; artist = mArtist;
                    }
                    string appId = "";
                    try { appId = pick.SourceAppUserModelId ?? ""; } catch { }
                    if (isPlaying) lastPlayAppId = appId;
                    GlobalSystemMediaTransportControlsSessionTimelineProperties tl = null;
                    try { tl = pick.GetTimelineProperties(); } catch { }
                    long startT = 0, endT = 0, posT = 0;
                    if (tl != null) { startT = tl.StartTime.Ticks; endT = tl.EndTime.Ticks; posT = tl.Position.Ticks; }
                    long total = endT - startT; if (total < 0) total = 0;
                    long elapsedActual = posT - startT; if (elapsedActual < 0) elapsedActual = 0;
                    if (total > 0 && elapsedActual > total) elapsedActual = total;

                    string key = title + "|" + artist + "|" + appId;
                    bool keyChanged = (key != mCoverKey);
                    double freq = (double)Stopwatch.Frequency;
                    long nowTick = Stopwatch.GetTimestamp();

                    bool snap = false;
                    if (keyChanged || lastPlayState == null || lastTotalTicks != total || !isPlaying || lastPlayState != isPlaying) snap = true;
                    if (!snap)
                    {
                        long expPos = basePos + (long)((nowTick - baseStamp) * 10000000.0 / freq);
                        long drift = posT - expPos;
                        if (Math.Abs(drift) > 15000000) snap = true;
                        else if (Math.Abs(drift) > 2500000) basePos = basePos + (long)(drift * 0.15);
                    }
                    if (snap) { basePos = posT; baseStamp = nowTick; }
                    tlStart = startT; tlEnd = endT; playing = isPlaying;
                    lastPlayState = isPlaying; lastTotalTicks = total;

                    long elapsed = basePos + (long)((nowTick - baseStamp) * 10000000.0 / freq) - startT;
                    if (isPlaying)
                    {
                        if (elapsed < 0) elapsed = 0;
                        if (total > 0 && elapsed > total) elapsed = total;
                    }
                    else elapsed = elapsedActual;

                    if (keyChanged)
                    {
                        Image newCover = null;
                        if (thumb != null)
                        {
                            try
                            {
                                newCover = MediaHelpers.DecodeCover(thumb);
                                if (newCover == null) Log("cover error: stream timeout or unreadable");
                            }
                            catch (Exception ex) { Log("cover error: " + ex.Message); }
                        }
                        if (mCover != null) { try { mCover.Dispose(); } catch { } }
                        mCover = newCover;
                        mCoverKey = key;
                    }
                    double turn = 0.0;
                    if (total > 0) turn = (double)elapsed / (double)total;
                    mHasData = true;
                    mTitle = title;
                    mArtist = artist;
                    mAppId = appId;
                    mIsPlaying = isPlaying;
                    mTimeTotal = MediaHelpers.FormatTime(total);
                    mTimeElapsed = MediaHelpers.FormatTime(elapsed);
                    mProgress = turn;

                    card.Title = title; card.Artist = artist; card.Cover = mCover;
                    card.HasMedia = true; card.ButtonsEnabled = true; card.IsPlaying = isPlaying;
                    card.TimeTotal = mTimeTotal; card.TimeElapsed = mTimeElapsed; card.Progress = turn;
                    return;
                }
                activeSession = null;
                lastPlayState = null;
                if (mHasData)
                {
                    card.Title = mTitle; card.Artist = mArtist; card.Cover = mCover;
                    card.HasMedia = true; card.ButtonsEnabled = false; card.IsPlaying = false;
                    card.Progress = mProgress; card.TimeElapsed = mTimeElapsed; card.TimeTotal = mTimeTotal;
                }
                else
                {
                    card.Title = ""; card.Artist = ""; card.Cover = null;
                    card.HasMedia = false; card.ButtonsEnabled = false; card.IsPlaying = false;
                    card.Progress = 0; card.TimeElapsed = ""; card.TimeTotal = "";
                }
                playing = false;
            }
            catch (Exception ex)
            {
                Log("UpdateMediaState error: " + ex.Message);
                mediaErrors++;
                // media service restarted / session manager went stale: drop it so the next call requests a fresh one
                if (mediaErrors >= 3) { mgr = null; mediaErrors = 0; }
            }
        }

        void UpdateProgress()
        {
            if (activeSession != null)
            {
                long total = tlEnd - tlStart;
                if (total > 0)
                {
                    long pos = basePos;
                    if (playing)
                    {
                        long now = Stopwatch.GetTimestamp();
                        pos += (long)((now - baseStamp) * 10000000.0 / Stopwatch.Frequency);
                    }
                    long el = pos - tlStart; if (el < 0) el = 0; if (el > total) el = total;
                    double frac = (double)el / (double)total;
                    card.Progress = frac;
                    card.TimeElapsed = MediaHelpers.FormatTime(el);
                    mProgress = frac;
                    mTimeElapsed = card.TimeElapsed;
                }
            }
            card.Render();
        }

        // ---------- frame ----------

        static string B(bool v) { return v ? "True" : "False"; }

        void InvokeFrame(double now)
        {
            double dtMs = now - lastFrameMs;
            lastFrameMs = now;
            if (dtMs > 100) dtMs = frameMs;
            double dt = dtMs / 1000.0;
            if (logFile.Length > 0)
            {
                try
                {
                    string pe = MediaCardForm.LastPaintError;
                    if (!string.IsNullOrEmpty(pe)) { MediaCardForm.LastPaintError = ""; Log("paint error: " + pe); }
                }
                catch { }
            }
            tickAll++;

            // named-event commands from a second process (--settings / --about / --stop / --install / --uninstall)
            try
            {
                if (ipcExit != null && ipcExit.WaitOne(0)) { Log("exit requested via IPC"); quitting = true; return; }
                if (ipcSettings != null && ipcSettings.WaitOne(0)) { Log("IPC -> show settings"); OpenSettings(); }
                if (ipcAbout != null && ipcAbout.WaitOne(0)) { Log("IPC -> show about"); ShowAbout(); }
            }
            catch { }

            // single update coordinator: publish each new snapshot to card gear dot / Settings / About (+ balloon rules)
            try
            {
                UpdateResult snap = updateSvc.Current;
                if (!ReferenceEquals(snap, lastUpdateSnap))
                {
                    lastUpdateSnap = snap;
                    OnUpdateChanged(snap);
                }
            }
            catch (Exception ex) { Log("update sync error: " + ex.Message); }

            // balloon notifications queued by the update check (handled on the UI loop thread)
            string bTitle = pendingBalloonTitle, bText = pendingBalloonText;
            if (bTitle.Length > 0)
            {
                pendingBalloonTitle = ""; pendingBalloonText = "";
                if (tray != null) tray.ShowBalloon(bTitle, bText, 5000);
            }

            // only the keyboard media keys (play/pause, stop, next, prev) show the card on their own;
            // background playback changes (YouTube previews, next track, other apps) never pop it up
            try
            {
                int mk = MediaKeys.Take();
                if (mk != 0)
                {
                    forceUntil = now + 3200.0;
                    RequestQuickRefresh();
                    try { UpdateMediaState(); } catch { }
                    lastProgressPaint = now;
                    if (cardShown) { try { card.Render(); } catch { } }
                    if (logFile.Length > 0) Log("media key pressed (mask=" + mk + ") -> show card (playing=" + B(playing) + ", title='" + card.Title + "')");
                }
            }
            catch { }

            // volume keys (volume up/down/mute): swallowed by our keyboard hook, applied here directly via CoreAudio.
            // Step size (1/2/5/10 % of the slider range, key auto-repeat gives repeated steps) and curve (Windows linear
            // or logarithmic dB) come from the settings panel; volume change unmutes, mute key toggles mute.
            try
            {
                int vup, vdn, vmt;
                MediaKeys.TakeVolume(out vup, out vdn, out vmt);
                if (vup != 0 || vdn != 0 || vmt != 0)
                {
                    float lv = 0f; bool mu = false;
                    bool okR = false;
                    try { okR = VolumeProbe.Read(out lv, out mu); } catch { }
                    if (okR)
                    {
                        bool newMute = mu;
                        double scalar = lv;
                        if (vmt != 0)
                        {
                            if ((vmt % 2) == 1) newMute = !newMute;
                            VolumeProbe.SetMute(newMute);
                        }
                        if (vup != 0 || vdn != 0)
                        {
                            int steps = vup - vdn;
                            double pos = PositionFromScalar(scalar);
                            pos = pos + steps * (volStep / 100.0);
                            if (pos < 0.0) pos = 0.0; if (pos > 1.0) pos = 1.0;
                            pos = Math.Round(pos * 100.0) / 100.0;
                            scalar = ScalarFromPosition(pos);
                            if (newMute) { VolumeProbe.SetMute(false); newMute = false; }
                            VolumeProbe.Set((float)scalar);
                        }
                        volLevel = scalar; volMute = newMute;
                        double posShown = UpdateVolumeBar(scalar, newMute);
                        volActive = true;
                        volUntil = now + volShowTime;
                        if (logFile.Length > 0 && (now - lastVolLogAt) > 150.0)
                        {
                            lastVolLogAt = now;
                            Log("volume key (up=" + vup + ", down=" + vdn + ", mute=" + vmt + ") -> " + GetVolumeReadout(posShown) + string.Format(Inv, " (scalar {0:F3})", scalar) + " mute=" + B(newMute));
                        }
                    }
                }
            }
            catch { }

            // rest rect = the app's own volume bar window (follows the chosen screen position)
            double[] gp = GetGroupPos();
            restLeft = (int)gp[0]; restTop = (int)gp[1];
            restRight = restLeft + vol.Width; restBottom = restTop + vol.Height;
            restCx = (int)(restLeft + vol.Width / 2);

            // master volume via CoreAudio: any change (volume keys, mute key, slider, Volume mixer, other apps) pops our own volume bar
            if (now >= nextVolPoll)
            {
                nextVolPoll = now + 25.0;
                float lv = 0f; bool mu = false;
                bool okRead = false;
                try { okRead = VolumeProbe.Read(out lv, out mu); } catch { }
                if (okRead)
                {
                    if (!volInit)
                    {
                        volInit = true;
                        volLevel = lv; volMute = mu;
                        UpdateVolumeBar(lv, mu);
                    }
                    else
                    {
                        double chg = Math.Abs((double)lv - volLevel);
                        if (chg > 0.0006 || mu != volMute)
                        {
                            volLevel = lv; volMute = mu;
                            double pNow = UpdateVolumeBar(lv, mu);
                            volActive = true;
                            volUntil = now + volShowTime;
                            if (logFile.Length > 0 && (now - lastVolLogAt) > 150.0)
                            {
                                lastVolLogAt = now;
                                Log("volume change -> " + GetVolumeReadout(pNow) + string.Format(Inv, " (scalar {0:F3})", (double)lv) + " mute=" + B(mu) + " shown=" + B(volShown));
                            }
                        }
                    }
                }
            }

            // after the X button closed everything, stay closed while the cursor still rests over the card / panel / volume bar area;
            // a media key press, a fresh volume change or leaving the area clears the dismissal
            if (dismissed)
            {
                Point cp = Cursor.Position;
                bool inZone = TestPointerInHotArea(cp.X, cp.Y);
                if ((now < forceUntil) || (now < volUntil) || !inZone) dismissed = false;
            }

            bool held = GetHoverHeld(now);
            if (held)
            {
                leaveUntil = now + leaveLinger;
                // the volume bar stays alive as long as the mouse rests on the card / bar (fades out together with the card after leaving)
                if (volActive) volUntil = now + volKeepAlive;
            }
            bool vis = volActive && (now < volUntil);
            bool osdAppeared = (vis && !wasVis);
            wasVis = vis;
            bool linger = (now < leaveUntil);
            // while the Settings window is open the HUD stays visible as a live preview of size/position/glass changes
            bool want = vis || (now < forceUntil) || held || linger || settingsShown;
            if (logFile.Length > 0)
            {
                if (vis != lastVis)
                {
                    lastVis = vis;
                    Point cp = Cursor.Position;
                    Log("volBarVis=" + B(vis) + " (cursor=" + cp.X + "," + cp.Y + ", restTop=" + restTop + ")");
                }
                if (held != lastHeld)
                {
                    lastHeld = held;
                    Point cp = Cursor.Position;
                    Log("held=" + B(held) + " (cursor=" + cp.X + "," + cp.Y + ")");
                }
                if (lastWant == null || want != lastWant.Value)
                {
                    lastWant = want;
                    Log("want=" + B(want) + " (vis=" + B(vis) + ", held=" + B(held) + ", linger=" + B(linger) + ", force=" + B(now < forceUntil) + ", settings=" + B(settingsShown) + ", mode=" + fadeMode + ", shown=" + B(cardShown) + ")");
                }
            }

            if (want)
            {
                if (!cardShown)
                {
                    cardShown = true;
                    card.ClearHover();
                    double[] tp = GetCardPos();
                    double tx = tp[0], ty = tp[1];
                    visualX = tx;
                    visualY = ty + 8.0;
                    opacity = 0.0;
                    card.VisualOpacity = 0.0;
                    card.Location = new Point((int)visualX, (int)Math.Round(visualY));
                    try { UpdateMediaState(); } catch { }
                    UpdateProgress();
                    card.Show();
                    card.Render();
                    card.TopMost = false; card.TopMost = true;
                    CardNative.AssertTopMost(card.Handle);
                    // re-asserting topmost on the HUD card can pull the foreground away from Settings/its dialogs
                    RestoreForeground();
                    fadeFrom = 0.0; fadeStart = now; fadeMode = 1; animFrames = 0;
                }
                else if (fadeMode == 2)
                {
                    // OSD reappeared or the Settings window was opened while the card was fading out: fade back in
                    fadeFrom = opacity; fadeStart = now; fadeMode = 1; animFrames = 0;
                }
            }
            else if (cardShown)
            {
                if (fadeMode == 0 || fadeMode == 1 || fadeMode == 3)
                {
                    fadeMode = 2; fadeStart = now; fadeFrom = opacity; exitY0 = visualY; animFrames = 0;
                }
            }

            // own volume bar: show / fade / follow the group position (mirrors the card animation)
            double vxPos = gp[0], vyPos = gp[1];
            if (vis)
            {
                if (!volShown)
                {
                    volShown = true;
                    vol.ClearHover();
                    volVisualX = vxPos;
                    volVisualY = vyPos + 8.0;
                    volOpacity = 0.0;
                    vol.VisualOpacity = 0.0;
                    vol.Location = new Point((int)volVisualX, (int)Math.Round(volVisualY));
                    vol.Show();
                    vol.Render();
                    vol.TopMost = false; vol.TopMost = true;
                    CardNative.AssertTopMost(vol.Handle);
                    RestoreForeground();
                    volFadeFrom = 0.0; volFadeStart = now; volFadeMode = 1; volAnimFrames = 0;
                }
                else if (volFadeMode == 2)
                {
                    volFadeFrom = volOpacity; volFadeStart = now; volFadeMode = 1; volAnimFrames = 0;
                }
            }
            else if (volShown && volFadeMode != 2)
            {
                volFadeMode = 2; volFadeStart = now; volFadeFrom = volOpacity; volAnimFrames = 0;
            }
            if (volShown)
            {
                volVisualX = vxPos;
                double k = 1.0 - Math.Exp(-dt * 26.0);
                volVisualY += (vyPos - volVisualY) * k;
                if (Math.Abs(vyPos - volVisualY) < 0.3) volVisualY = vyPos;
                bool vNeed = false;
                if (volFadeMode == 1)
                {
                    volAnimFrames++;
                    double t = (now - volFadeStart) / 180.0;
                    if (t >= 1.0)
                    {
                        volOpacity = 1.0; volFadeMode = 0;
                        if (logFile.Length > 0) { double dur = now - volFadeStart; Log(string.Format(Inv, "volume bar fade-in: {0} frames / {1:N0} ms", volAnimFrames, dur)); }
                    }
                    else
                    {
                        double e = 1.0 - Math.Pow(1.0 - t, 3.0);
                        volOpacity = volFadeFrom + (1.0 - volFadeFrom) * e;
                    }
                    vol.VisualOpacity = volOpacity;
                    vNeed = true;
                }
                else if (volFadeMode == 2)
                {
                    volAnimFrames++;
                    double t = (now - volFadeStart) / 150.0;
                    if (t >= 1.0)
                    {
                        if (logFile.Length > 0) { double dur = now - volFadeStart; Log(string.Format(Inv, "volume bar fade-out: {0} frames / {1:N0} ms", volAnimFrames, dur)); }
                        volOpacity = 0.0; volFadeMode = 0;
                        vol.VisualOpacity = 0.0;
                        try { vol.Hide(); } catch { }
                        volShown = false;
                        volActive = false;
                        vol.ClearHover();
                    }
                    else
                    {
                        double e = t * t;
                        volOpacity = volFadeFrom * (1.0 - e);
                        vol.VisualOpacity = volOpacity;
                        vNeed = true;
                    }
                }
                else
                {
                    if (volOpacity < 1.0) { volOpacity = 1.0; vol.VisualOpacity = 1.0; vNeed = true; }
                }
                if (volShown)
                {
                    int vix = (int)Math.Round(volVisualX); int viy = (int)Math.Round(volVisualY);
                    if (vol.Location.X != vix || vol.Location.Y != viy)
                    {
                        vol.Location = new Point(vix, viy);
                        vNeed = true;
                    }
                    if (vNeed) { try { vol.Render(); } catch { } }
                    try
                    {
                        if (!CardNative.IsTopMost(vol.Handle)) CardNative.AssertTopMost(vol.Handle);
                        if ((tickAll % 10) == 0) CardNative.AssertTopMost(vol.Handle);
                    }
                    catch { }
                }
            }

            if (cardShown)
            {
                double[] tp = GetCardPos();
                double tx = tp[0], ty = tp[1];
                visualX = tx;
                if (fadeMode == 1)
                {
                    animFrames++;
                    double t = (now - fadeStart) / 220.0;
                    if (t >= 1.0)
                    {
                        opacity = 1.0; fadeMode = 0;
                        if (logFile.Length > 0) { double dur = now - fadeStart; Log(string.Format(Inv, "fade-in: {0} frames / {1:N0} ms (~{2:N0} fps)", animFrames, dur, (1000.0 * animFrames / Math.Max(1.0, dur)))); }
                        visualY = ty;
                        UpdateMediaState();
                        card.Render();
                    }
                    else
                    {
                        double e = 1.0 - Math.Pow(1.0 - t, 3.0);
                        opacity = fadeFrom + (1.0 - fadeFrom) * e;
                        double k = 1.0 - Math.Exp(-dt * 26.0);
                        visualY += (ty - visualY) * k;
                    }
                    card.VisualOpacity = opacity;
                }
                else if (fadeMode == 3)
                {
                    animFrames++;
                    double t = (now - fadeStart) / 90.0;
                    if (t >= 1.0)
                    {
                        if (logFile.Length > 0) { double dur = now - fadeStart; Log(string.Format(Inv, "toggle-out: {0} frames / {1:N0} ms", animFrames, dur)); }
                        collapsed = !collapsed;
                        card.ClearHover();
                        card.SetCollapsed(collapsed);
                        tp = GetCardPos();
                        tx = tp[0]; ty = tp[1];
                        visualX = tx; visualY = ty;
                        opacity = 0.0; card.VisualOpacity = 0.0;
                        card.Location = new Point((int)visualX, (int)visualY);
                        card.Render();
                        fadeFrom = 0.0; fadeStart = now; fadeMode = 1; animFrames = 0;
                    }
                    else
                    {
                        double e = t * t;
                        opacity = fadeFrom * (1.0 - e);
                        card.VisualOpacity = opacity;
                        double k = 1.0 - Math.Exp(-dt * 26.0);
                        visualY += (ty - visualY) * k;
                    }
                }
                else if (fadeMode == 2)
                {
                    animFrames++;
                    double t = (now - fadeStart) / 150.0;
                    if (t >= 1.0)
                    {
                        if (logFile.Length > 0) { double dur = now - fadeStart; Log(string.Format(Inv, "fade-out: {0} frames / {1:N0} ms (~{2:N0} fps)", animFrames, dur, (1000.0 * animFrames / Math.Max(1.0, dur)))); }
                        opacity = 0.0; fadeMode = 0;
                        card.VisualOpacity = 0.0;
                        card.Hide(); card.ClearHover(); cardShown = false;
                        quick1 = 0.0; quick2 = 0.0;
                    }
                    else
                    {
                        double e = t * t;
                        opacity = fadeFrom * (1.0 - e);
                        card.VisualOpacity = opacity;
                        int iy = (int)Math.Round(exitY0 + 10.0 * e);
                        if (card.Location.Y != iy) card.Location = new Point((int)visualX, iy);
                    }
                }
                else
                {
                    double k = 1.0 - Math.Exp(-dt * 26.0);
                    visualY += (ty - visualY) * k;
                    if (Math.Abs(ty - visualY) < 0.3) visualY = ty;
                    if (opacity < 1.0) { opacity = 1.0; card.VisualOpacity = 1.0; }
                }

                if (cardShown)
                {
                    bool moved = false;
                    int ix = (int)Math.Round(visualX); int iy = (int)Math.Round(visualY);
                    if (card.Location.X != ix || card.Location.Y != iy)
                    {
                        card.Location = new Point(ix, iy);
                        moved = true;
                    }
                    if (fadeMode != 0 || moved) { try { card.Render(); } catch { } }
                    try
                    {
                        if (!CardNative.IsTopMost(card.Handle)) CardNative.AssertTopMost(card.Handle);
                    }
                    catch { }
                    if ((tickAll % 10) == 0)
                    {
                        try { CardNative.AssertTopMost(card.Handle); } catch { }
                    }
                    if (fadeMode == 0)
                    {
                        if ((now - lastRefresh) > 1200) UpdateMediaState();
                        if (quick1 > 0 && now >= quick1) { quick1 = 0.0; UpdateMediaState(); lastProgressPaint = now; card.Render(); }
                        if (quick2 > 0 && now >= quick2) { quick2 = 0.0; UpdateMediaState(); lastProgressPaint = now; card.Render(); }
                        if ((now - lastProgressPaint) > 80) { lastProgressPaint = now; UpdateProgress(); }
                    }
                }
            }
        }
    }
}
