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
        string logFile = "", langArg = "", uiLang = "en";
        readonly Stopwatch sw = Stopwatch.StartNew();
        int refresh = 60;
        double frameMs = 1000.0 / 60, lastFrameMs = -1000.0;
        MediaCardForm card;
        SettingsPanelForm panel;
        VolumeBarForm vol;
        TrayIcon tray = null;
        bool quitting = false;
        bool pendingPanelOpen = false;
        volatile string pendingBalloonTitle = "", pendingBalloonText = "";
        bool autoUpdateNotified = false;
        string txtTrayShow = "Show HUD", txtTraySettings = "Settings…", txtTrayStartup = "Start with Windows",
            txtTrayUpdates = "Check for updates", txtExit = "Exit";
        string txtUpToDate = "You are up to date ({0}).", txtUpdAvailable = "Update available: {0}.", txtUpdFailed = "Update check failed: {0}.";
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
        bool panelShown = false;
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

        // one-time update check (notify only)
        bool volUpdateCheck = true;
        bool updateStarted = false;
        volatile bool updateAvailable = false;
        volatile string updateTag = "", updateUrl = "";

        Dictionary<string, string> aumidCache = new Dictionary<string, string>();

        public VoluHudApp(string logFile, string lang)
        {
            this.logFile = logFile ?? "";
            this.langArg = lang ?? "";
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

        void ApplyLanguage()
        {
            string l = (langArg ?? "").Trim().ToLowerInvariant();
            if (l.Length == 0) l = (Environment.GetEnvironmentVariable("VOLUHUD_LANG") ?? "").Trim().ToLowerInvariant();
            if (l != "cs" && l != "en") l = CultureInfo.InstalledUICulture.TwoLetterISOLanguageName == "cs" ? "cs" : "en";
            uiLang = l;
            if (uiLang == "cs")
            {
                MediaCardForm.NoMediaText = "Nic se nepřehrává";
                SettingsPanelForm.PosNames = new string[] { "vlevo nahoře", "vpravo nahoře", "vpravo dole", "vlevo dole", "uprostřed dole", "uprostřed nahoře" };
                SettingsPanelForm.LabelSize = "Velikost";
                SettingsPanelForm.LabelPosition = "Poloha";
                SettingsPanelForm.LabelStep = "Krok";
                SettingsPanelForm.LabelCurve = "Křivka";
                SettingsPanelForm.LabelGlass = "Sklo";
                SettingsPanelForm.LabelStart = "Start";
                SettingsPanelForm.LabelUpdates = "Aktualizace";
                SettingsPanelForm.ToggleOn = "Zapnuto";
                SettingsPanelForm.ToggleOff = "Vypnuto";
                SettingsPanelForm.CurveNames = new string[] { "Windows", "dB" };
                txtTrayShow = "Zobrazit HUD";
                txtTraySettings = "Nastavení…";
                txtTrayStartup = "Start s Windows";
                txtTrayUpdates = "Zkontrolovat aktualizace";
                txtExit = "Ukončit";
                txtUpToDate = "Máte nejnovější verzi ({0}).";
                txtUpdAvailable = "K dispozici je aktualizace {0}.";
                txtUpdFailed = "Kontrola aktualizací selhala: {0}";
            }
            else
            {
                MediaCardForm.NoMediaText = "Nothing playing";
                SettingsPanelForm.PosNames = new string[] { "top left", "top right", "bottom right", "bottom left", "bottom center", "top center" };
                SettingsPanelForm.LabelSize = "Size";
                SettingsPanelForm.LabelPosition = "Position";
                SettingsPanelForm.LabelStep = "Step";
                SettingsPanelForm.LabelCurve = "Curve";
                SettingsPanelForm.LabelGlass = "Glass";
                SettingsPanelForm.LabelStart = "Startup";
                SettingsPanelForm.LabelUpdates = "Updates";
                SettingsPanelForm.ToggleOn = "On";
                SettingsPanelForm.ToggleOff = "Off";
                SettingsPanelForm.CurveNames = new string[] { "Windows", "dB" };
                txtTrayShow = "Show HUD";
                txtTraySettings = "Settings…";
                txtTrayStartup = "Start with Windows";
                txtTrayUpdates = "Check for updates";
                txtExit = "Exit";
                txtUpToDate = "You are up to date ({0}).";
                txtUpdAvailable = "Update available: {0}.";
                txtUpdFailed = "Update check failed: {0}";
            }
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
            if (!SettingsPanelForm.IsValidStep(volStep)) volStep = 2;
            string ck = SettingsStore.NormalizeCurve(volCurve);
            volCurve = ck ?? "windows";
            positionIdx = SettingsPanelForm.KeyToIndex(positionKey);
            if (positionIdx < 0) { positionIdx = 4; positionKey = "bottom-center"; }
        }
        void SaveSettings()
        {
            SettingsStore.Save(scale, positionKey, volStep, volCurve, volUpdateCheck, volGlass);
        }
        void ApplySettingsToForms()
        {
            Glass.Enabled = volGlass;
            card.SetScale(scale);
            panel.SetScale(scale);
            panel.SetPos(positionIdx);
            panel.SetStep(volStep);
            panel.SetCurve(SettingsPanelForm.CurveToIndex(volCurve));
            panel.SetGlass(volGlass);
            panel.SetStartup(Autostart.IsEnabled());
            panel.SetUpdateCheck(volUpdateCheck);
            vol.SetScale(scale);
            vol.DbMode = (volCurve == "db");
        }

        // ---------- main ----------

        public int Run()
        {
            try
            {
                ApplyLanguage();
                CardNative.SetProcessDPIAware();
                CardNative.timeBeginPeriod(1);
                try { ServicePointManagerSecurity(); } catch { }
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

                LoadSettings();
                ApplySettingsToForms();
                // first start / migration / incomplete stores: write normalized values to both stores.
                // When both already hold all six values, leave them untouched (no rewriting on every start).
                if (!SettingsStore.IsComplete()) SaveSettings();
                Log(string.Format(Inv, "settings: scale={0}, position={1}, step={2}%, curve={3}, lang={4}, startup={5}, updatecheck={6}, glass={7}",
                    (scale * 100.0).ToString("0", Inv) + "%", positionKey, volStep, volCurve, uiLang,
                    Autostart.IsEnabled() ? "on" : "off", volUpdateCheck ? "on" : "off", volGlass ? "on" : "off"));

                WireEvents();
                SetupTray();
                SetupUpdateCheck();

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
                try { HideSettingsPanel(); } catch { }
                try { if (tray != null) tray.Dispose(); } catch { }
                try { MediaKeys.Uninstall(); } catch { }
                try { card.Close(); } catch { }
                try { vol.Close(); } catch { }
                try { panel.Close(); } catch { }
                return 0;
            }
            catch (Exception ex)
            {
                Log("fatal: " + ex);
                try { if (tray != null) tray.Dispose(); } catch { }
                return 1;
            }
        }

        // ---------- tray icon ----------

        void SetupTray()
        {
            try
            {
                tray = new TrayIcon(txtTrayShow, txtTraySettings, txtTrayStartup, txtTrayUpdates, txtExit,
                    Program.AppName + " " + Program.Version);
                tray.QueryStartup = delegate { return Autostart.IsEnabled(); };
                tray.SetStartup(Autostart.IsEnabled());
                tray.OnShow = delegate { ShowHudFromTray(false); };
                tray.OnSettings = delegate { ShowHudFromTray(true); };
                tray.OnStartupToggle = delegate { ToggleStartupFromTray(); };
                tray.OnCheckUpdates = delegate { CheckUpdatesFromTray(); };
                tray.OnUpdateClick = delegate { if (updateAvailable) OpenUpdatePage(); };
                tray.OnExit = delegate
                {
                    Log("tray -> exit");
                    quitting = true;
                };
            }
            catch (Exception ex) { Log("tray error: " + ex.Message); }
        }

        void ShowHudFromTray(bool withPanel)
        {
            try
            {
                double now = sw.Elapsed.TotalMilliseconds;
                dismissed = false;
                forceUntil = now + 3500.0;
                if (withPanel)
                {
                    if (collapsed) { collapsed = false; try { card.SetCollapsed(false); } catch { } }
                    pendingPanelOpen = true;
                }
                RequestQuickRefresh();
                Log("tray -> " + (withPanel ? "settings" : "show hud"));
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

        // Manual "Check for updates" from the tray menu: runs regardless of the UpdateCheck setting and reports via balloon.
        void CheckUpdatesFromTray()
        {
            Log("update check -> manual");
            Thread t = new Thread(delegate()
            {
                try
                {
                    string tag, url, err;
                    bool avail = UpdateChecker.Check(Program.Version, out tag, out url, out err);
                    if (err != null)
                    {
                        Log("update check failed: " + err);
                        QueueBalloon(Program.AppName, string.Format(Inv, txtUpdFailed, err));
                        return;
                    }
                    if (avail)
                    {
                        updateTag = tag;
                        updateUrl = url;
                        updateAvailable = true;
                        Log("update available: " + tag + " (" + url + ")");
                        QueueBalloon(Program.AppName, string.Format(Inv, txtUpdAvailable, tag));
                    }
                    else
                    {
                        Log("update check: up to date (" + Program.Version + ")");
                        QueueBalloon(Program.AppName, string.Format(Inv, txtUpToDate, Program.Version));
                    }
                }
                catch (Exception ex)
                {
                    Log("update check error: " + ex.Message);
                    QueueBalloon(Program.AppName, string.Format(Inv, txtUpdFailed, ex.Message));
                }
            });
            t.IsBackground = true;
            t.Name = "VoluHUD manual update check";
            t.Start();
        }

        void OpenSettingsPanel()
        {
            if (panelShown || !cardShown || collapsed) return;
            try
            {
                panel.SetScale(scale);
                panel.SetPos(positionIdx);
                panel.SetStep(volStep);
                panel.SetCurve(SettingsPanelForm.CurveToIndex(volCurve));
                panel.SetStartup(Autostart.IsEnabled());
                panel.SetUpdateCheck(volUpdateCheck);
                panel.SetUpdate(updateAvailable, updateTag);
                panel.ResetHover();
                panelShown = true;
                card.SettingsMode = true;
                card.UpdateAvailable = updateAvailable;
                card.Render();
                int[] pp = GetPanelPos();
                panel.Location = new Point(pp[0], pp[1]);
                panel.Show();
                panel.Render();
                panel.TopMost = false; panel.TopMost = true;
                CardNative.AssertTopMost(panel.Handle);
                Log("settings panel shown");
            }
            catch (Exception ex) { Log("settings panel error: " + ex.Message); }
        }

        static void ServicePointManagerSecurity()
        {
            try { System.Net.ServicePointManager.SecurityProtocol = (System.Net.SecurityProtocolType)3072; } catch { }
        }

        // ---------- update check ----------

        void SetupUpdateCheck()
        {
            if (volUpdateCheck) StartUpdateCheck();
        }

        void StartUpdateCheck()
        {
            if (updateStarted || !volUpdateCheck) return;
            updateStarted = true;
            Thread t = new Thread(delegate()
            {
                try
                {
                    Thread.Sleep(2500);
                    if (!volUpdateCheck) return;
                    string tag, url, err;
                    bool avail = UpdateChecker.Check(Program.Version, out tag, out url, out err);
                    if (err != null) { Log("update check failed: " + err); return; }
                    if (avail)
                    {
                        updateTag = tag;
                        updateUrl = url;
                        updateAvailable = true;
                        Log("update available: " + tag + " (" + url + ")");
                        if (!autoUpdateNotified)
                        {
                            autoUpdateNotified = true;
                            QueueBalloon(Program.AppName, string.Format(Inv, txtUpdAvailable, tag));
                        }
                    }
                    else Log("update check: up to date (" + Program.Version + ")");
                }
                catch (Exception ex) { Log("update check error: " + ex.Message); }
            });
            t.IsBackground = true;
            t.Name = "VoluHUD update check";
            t.Start();
        }

        void OpenUpdatePage()
        {
            try
            {
                string url = updateUrl;
                if (string.IsNullOrEmpty(url) || !url.StartsWith("https://github.com/Sogo165/VoluHUD/releases/", StringComparison.OrdinalIgnoreCase)) return;
                ProcessStartInfo psi = new ProcessStartInfo(url);
                psi.UseShellExecute = true;
                Process.Start(psi);
                Log("open update -> " + url);
            }
            catch (Exception ex) { Log("open update error: " + ex.Message); }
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
                    HideSettingsPanel();
                    pendingPanelOpen = false;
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
            card.OnSettingsToggle = delegate
            {
                try
                {
                    if (!cardShown || collapsed) return;
                    if (panelShown) { HideSettingsPanel(); Log("settings panel hidden"); }
                    else OpenSettingsPanel();
                }
                catch { }
            };
            panel.OnScaleChanged = delegate(double s)
            {
                try
                {
                    scale = s;
                    card.SetScale(s);
                    vol.SetScale(s);
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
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
                    hoverHoldUntil = sw.Elapsed.TotalMilliseconds + 1500.0;
                    try { panel.ResetHover(); } catch { }
                    SaveSettings();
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
                    try { panel.ResetHover(); } catch { }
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
                    try { panel.ResetHover(); } catch { }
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
                    try { panel.ResetHover(); } catch { }
                    try { card.Render(); } catch { }
                    try { vol.Render(); } catch { }
                    try { panel.Render(); } catch { }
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
                    try { panel.ResetHover(); } catch { }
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
                    try { panel.ResetHover(); } catch { }
                    SaveSettings();
                    Log("update check -> " + (on ? "on" : "off"));
                    if (on && !updateStarted) StartUpdateCheck();
                }
                catch { }
            };
            panel.OnOpenUpdate = delegate { OpenUpdatePage(); };
            card.OnClose = delegate
            {
                try
                {
                    // the X button closes everything right away: card, settings panel and volume bar (no waiting for the auto-hide timer)
                    HideSettingsPanel();
                    pendingPanelOpen = false;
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
                    Log("click close -> card + panel + volume bar hidden");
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
        void HideSettingsPanel()
        {
            if (panelShown)
            {
                panelShown = false;
                try { panel.Hide(); } catch { }
                card.SettingsMode = false;
                try { card.Render(); } catch { }
            }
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
            double gap = collapsed ? 0.0 : 10.0 * s;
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
        int[] GetPanelPos()
        {
            int padPx = (int)Math.Round(MediaCardForm.Pad * scale);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            double pcx = card.Location.X + (card.Width - panel.Width) / 2.0;
            double above = card.Location.Y + padPx - 8 - panel.Height;
            double below = card.Location.Y + card.Height - padPx + 8;
            double pcy;
            if (positionKey.StartsWith("top-", StringComparison.Ordinal))
            {
                // top positions: the volume bar sits above the card, so the panel always goes below the card
                pcy = below;
            }
            else if (above >= wa.Top + 8) pcy = above;
            else pcy = below;
            if (pcx < wa.Left + 8) pcx = wa.Left + 8;
            else if (pcx > wa.Right - panel.Width - 8) pcx = wa.Right - panel.Width - 8;
            if (pcy < wa.Top + 8) pcy = wa.Top + 8;
            else if (pcy > wa.Bottom - panel.Height - 8) pcy = wa.Bottom - panel.Height - 8;
            return new int[] { (int)Math.Round(pcx), (int)Math.Round(pcy) };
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
                if (panelShown)
                {
                    double pl = panel.Left, pt = panel.Top;
                    if (x >= pl && x < pl + panel.Width && y >= pt && y < pt + panel.Height) return true;
                }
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
                if (panelShown && panel.IsDragging) return true;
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

            // keep the gear dot / update button in sync with the background update check result
            if (card.UpdateAvailable != updateAvailable) card.UpdateAvailable = updateAvailable;
            if (panelShown && (panel.UpdateAvailable != updateAvailable || panel.UpdateTag != (updateTag ?? ""))) panel.SetUpdate(updateAvailable, updateTag);

            // balloon notifications queued by the update check thread (handled on the UI loop thread)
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
                // the volume bar stays alive as long as the mouse rests on the card / panel / bar (fades out together with the card after leaving)
                if (volActive) volUntil = now + volKeepAlive;
            }
            bool vis = volActive && (now < volUntil);
            bool osdAppeared = (vis && !wasVis);
            wasVis = vis;
            bool linger = (now < leaveUntil);
            bool want = vis || (now < forceUntil) || held || linger;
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
                    Log("want=" + B(want) + " (vis=" + B(vis) + ", held=" + B(held) + ", linger=" + B(linger) + ", force=" + B(now < forceUntil) + ", mode=" + fadeMode + ", shown=" + B(cardShown) + ")");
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
                    fadeFrom = 0.0; fadeStart = now; fadeMode = 1; animFrames = 0;
                }
                else if (osdAppeared && fadeMode == 2)
                {
                    fadeFrom = opacity; fadeStart = now; fadeMode = 1; animFrames = 0;
                }
            }
            else if (cardShown)
            {
                if (fadeMode == 0 || fadeMode == 1 || fadeMode == 3)
                {
                    if (fadeMode != 3) HideSettingsPanel();
                    fadeMode = 2; fadeStart = now; fadeFrom = opacity; exitY0 = visualY; animFrames = 0;
                }
            }
            // tray "Settings…": wait until the card is fully shown, then open the panel on top of it
            if (pendingPanelOpen)
            {
                if (!want) pendingPanelOpen = false;
                else if (cardShown && fadeMode == 0 && !collapsed)
                {
                    pendingPanelOpen = false;
                    OpenSettingsPanel();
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
                        HideSettingsPanel();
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
                    if (panelShown)
                    {
                        int[] pp = GetPanelPos();
                        int pcx = pp[0]; int pcy = pp[1];
                        if (panel.Location.X != pcx || panel.Location.Y != pcy)
                        {
                            panel.Location = new Point(pcx, pcy);
                            panel.Render();
                        }
                    }
                    if (fadeMode != 0 || moved) { try { card.Render(); } catch { } }
                    try
                    {
                        if (!CardNative.IsTopMost(card.Handle)) CardNative.AssertTopMost(card.Handle);
                        if (panelShown && !CardNative.IsTopMost(panel.Handle)) CardNative.AssertTopMost(panel.Handle);
                    }
                    catch { }
                    if ((tickAll % 10) == 0)
                    {
                        try { CardNative.AssertTopMost(card.Handle); } catch { }
                        if (panelShown) { try { CardNative.AssertTopMost(panel.Handle); } catch { } }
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
