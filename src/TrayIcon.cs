// System tray icon: shows that VoluHUD is running and offers a right-click menu
// (Show HUD, Settings, Start with Windows, Check for updates, Exit). Double-click opens the settings panel.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace VoluHUD
{
    public class TrayIcon : IDisposable
    {
        readonly NotifyIcon ni;
        readonly ContextMenuStrip menu;
        readonly ToolStripMenuItem miShow, miSettings, miStartup, miUpdates, miExit;
        Icon icon;

        public Action OnShow, OnSettings, OnExit, OnUpdateClick;
        public Func<bool> QueryStartup;
        public Action OnStartupToggle;
        public Action OnCheckUpdates;

        public TrayIcon(string show, string settings, string startup, string updates, string exit, string tip)
        {
            menu = new ContextMenuStrip();
            miShow = new ToolStripMenuItem(show);
            miSettings = new ToolStripMenuItem(settings);
            miStartup = new ToolStripMenuItem(startup);
            miUpdates = new ToolStripMenuItem(updates);
            miExit = new ToolStripMenuItem(exit);
            miShow.Click += delegate { if (OnShow != null) OnShow(); };
            miSettings.Click += delegate { if (OnSettings != null) OnSettings(); };
            miStartup.Click += delegate { if (OnStartupToggle != null) OnStartupToggle(); };
            miUpdates.Click += delegate { if (OnCheckUpdates != null) OnCheckUpdates(); };
            miExit.Click += delegate { if (OnExit != null) OnExit(); };
            menu.Items.Add(miShow);
            menu.Items.Add(miSettings);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miStartup);
            menu.Items.Add(miUpdates);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miExit);
            menu.Opening += delegate
            {
                try { miStartup.Checked = (QueryStartup != null) && QueryStartup(); } catch { }
            };

            try { icon = Icon.ExtractAssociatedIcon(Program.ExePath); }
            catch { icon = null; }
            if (icon == null) icon = (Icon)SystemIcons.Application.Clone();

            ni = new NotifyIcon();
            ni.Icon = icon;
            ni.Text = Clip(tip);
            ni.ContextMenuStrip = menu;
            ni.Visible = true;
            ni.DoubleClick += delegate { if (OnSettings != null) OnSettings(); };
            ni.BalloonTipClicked += delegate { if (OnUpdateClick != null) OnUpdateClick(); };
        }

        static string Clip(string s)
        {
            if (string.IsNullOrEmpty(s)) return Program.AppName;
            return s.Length > 63 ? s.Substring(0, 63) : s;
        }

        public void SetStartup(bool on) { try { miStartup.Checked = on; } catch { } }
        public void SetText(string tip) { try { ni.Text = Clip(tip); } catch { } }

        public void ShowBalloon(string title, string text, int ms)
        {
            try { ni.ShowBalloonTip(ms, title ?? "", text ?? "", ToolTipIcon.Info); } catch { }
        }

        public void Dispose()
        {
            try { ni.Visible = false; ni.Dispose(); } catch { }
            try { menu.Dispose(); } catch { }
            try { if (icon != null) icon.Dispose(); } catch { }
        }
    }
}
