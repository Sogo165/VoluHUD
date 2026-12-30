# VoluHUD

A tiny, self-contained **media card + volume bar** for Windows 10/11 — a modern replacement for the plain Windows volume overlay. Dark, rounded, with an iOS-like frosted **glass** look, a soft lavender accent and a soft shadow instead of a glow. One small native executable, no installer, no third-party apps, no background services.

![VoluHUD screenshot](docs/screenshot.png)

## Features

- **Glass appearance** — frosted, translucent glass surfaces (cool tint, fine frost grain, top sheen, crisp white edge) on the card, volume bar and settings panel; the card and volume bar also sit on a soft dark drop shadow. Prefer it plainer? Turn **Glass** off in the panel for a flat translucent dark surface with no frost or sheen.
- **Volume bar with personality** — speaker/mute button, smooth 0–100 % slider (1 % steps, drag), percentage readout (decibels in dB mode), hover shadow and growth. Replaces the Windows volume OSD for volume-key changes.
- **Media card** — album art, title, artist, progress bar (click to seek), previous / play-pause / next buttons, and an **open player ↗** button. Changes of what is playing in the background never pop the card up.
- **Volume keys that belong to the app** — Volume Up / Down / Mute are handled by VoluHUD itself via CoreAudio: configurable **step** 1 / 2 / 5 / 10 % per press (default 2 %), holding a key repeats the steps, changing volume un-mutes, Mute toggles. Media keys (play/pause, next, prev, stop) are only observed and still go to your player.
- **Volume curve** — `Windows` (linear 0–100 % amplitude, like the original VoluHUD / the CoreAudio master scalar) or `dB` (logarithmic: slider position is linear in decibels, −60 dB … 0 dB; the bar reads the level in dB, e.g. `-12.4 dB`; 1 % of the slider = 0.6 dB).
- **One group, six positions** — the volume bar and the card stay together (bar at the very top or bottom, card right below/above it). Pick a corner or center edge in the settings panel.
- **Settings panel** — gear button on the card opens a small panel with scale 80–160 % (5 % steps), 6 screen positions, volume step (1 / 2 / 5 / 10 %), volume curve (Windows / dB), **Glass**, **Start with Windows** and **Updates** toggles.
- **Tray icon** — the notification-area icon shows that VoluHUD is running. Right-click it for **Show HUD**, **Settings…**, **Start with Windows**, **Check for updates** and **Exit**; double-click opens the settings panel. (New icons may start in the hidden-icons chevron; drag it onto the taskbar to pin it.)
- **Start with Windows** — one toggle in the settings panel (or the tray menu) adds/removes the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoluHUD` entry (no admin rights, no scheduled task). `--install` / `--uninstall` set the same entry from the command line.
- **Update notification (notify only)** — once per start, a few seconds after launch, VoluHUD asks GitHub for the latest release and, if it is newer, shows a small accent dot on the gear and a tag button (e.g. `v2.0.0`) in the settings panel. Clicking the tag opens the release page in your browser. Nothing is downloaded or installed automatically, and the check can be turned off in the panel (`UpdateCheck=off`).
- **Collapse to a thin strip**, expand again with one click, or close everything with ✕.
- **Auto-hide** — fades away ~2.5 s after the last action; stays visible while you hover the card, panel or volume bar.
- **Remembers everything** — scale, position, step, curve, glass and the update-check preference are stored in `%APPDATA%\VoluHUD\settings.ini` and mirrored to `HKCU\Software\VoluHUD`. The startup state lives in the real Run key.
- **Native & self-contained** — a single C# WinExe on .NET Framework 4.x (both ship with Windows). No PowerShell child process, no script extracted to disk, no watchdog, no WMI. Single instance, autostart via HKCU Run.
- **Localized** — Czech on Czech Windows, English everywhere else (`-Lang cs|en` or `VOLUHUD_LANG` to override).

## Download & run

1. Download `VoluHUD.exe` from [Releases](../../releases) (or build it yourself, see below).
2. Double-click it to start, or run in a terminal to also add it to autostart:

   ```powershell
   .\VoluHUD.exe --install
   ```

   `--install` adds `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoluHUD` and starts it right away. (It also removes the autostart entry of the older pre-VoluHUD helper if present and cleans up the old extracted script.)
3. Press a volume key — the volume bar and media card appear at the top/bottom center (or wherever you move them with the ⚙ gear button on the card).

> The executable is not code-signed, so SmartScreen may warn on first launch ("Windows protected your PC") — choose **More info → Run anyway**. A code-signing certificate is the only way to remove that prompt for good.

### Command line

| Command | What it does |
| --- | --- |
| `VoluHUD.exe` | Start in the background (single process, single instance). |
| `VoluHUD.exe --install` | Add to autostart, remove legacy autostart entry and old helper script, start now. |
| `VoluHUD.exe --uninstall` | Remove from autostart, stop, delete the old helper folder if present. Settings are kept. |
| `VoluHUD.exe --stop` | Stop the running instance. |
| `VoluHUD.exe --version` | Print version. |
| `VoluHUD.exe --help` | Show usage. |
| `VoluHUD.exe -Lang cs\|en` | Force the UI language (also `VOLUHUD_LANG` env var). |
| `VoluHUD.exe -LogFile path` | Write a diagnostic log (optional). |

### Uninstall manually

```powershell
.\VoluHUD.exe --uninstall
Remove-Item "$env:APPDATA\VoluHUD" -Recurse -Force        # settings (optional)
Remove-Item 'HKCU:\Software\VoluHUD' -Recurse -Force      # settings backup (optional)
```

## Usage tips

- **Gear ⚙ on the card** opens the settings panel: drag the slider to scale everything (80–160 %, 5 % steps), click one of the six screen buttons to move the group (top-left, top-right, bottom-right, bottom-left, bottom-center, top-center), pick the volume **step** (1 %, 2 %, 5 %, 10 %), the **curve** (`Windows` = linear amplitude 0–100 %, `dB` = logarithmic with a decibel readout), toggle **Glass** (frosted vs. plain translucent), **Start with Windows** and the **Updates** check.
- A small accent **dot on the gear** means a newer release exists; open the panel and click the tag button (e.g. `v2.0.0`) to open its GitHub release page. The tray balloon on update availability opens the same page when clicked.
- **Tray icon** (right click) is the quickest way to open the HUD or settings, toggle autostart, check for updates manually (a balloon reports the result) or quit VoluHUD.
- **✕** closes the card, the settings panel and the volume bar immediately; the next media or volume key brings them back.
- **⌄** collapses the card into a slim strip; click the strip (or its ⌃) to expand it again.
- **↗** opens the app that is currently playing.
- Volume bar: click the speaker to mute/unmute, click or drag on the track to set the volume.

## Files & settings

| Path | Purpose |
| --- | --- |
| `%APPDATA%\VoluHUD\settings.ini` | `Scale=` (0.80–1.60), `Position=` (`top-left`, `top-right`, `bottom-right`, `bottom-left`, `bottom-center`, `top-center`), `Step=` (1, 2, 5 or 10), `Curve=` (`windows` or `db`), `UpdateCheck=` (`on` or `off`, default `on`), `Glass=` (`on` or `off`, default `on`). |
| `HKCU\Software\VoluHUD` | Registry mirror of the same values (fallback + backup). |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoluHUD` | Autostart entry created by `--install` or the **Start with Windows** toggle; removed by `--uninstall` or the toggle. |
| `%LOCALAPPDATA%\VoluHUD\VoluHUD.ps1` | Only in v1.x — the old extracted PowerShell helper. v2.0 uses no script; it is deleted automatically on start / install / uninstall. |

Settings from the older `Volume2MediaHelper` helper (`%APPDATA%\Volume2MediaHelper`, `HKCU\Software\Volume2MediaHelper`) are read automatically on first start and migrated to the new locations.

## Build from source

Requirements: Windows 10/11, PowerShell 5.1 and the C# compiler that ships with .NET Framework 4.x (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`). Nothing to download.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

This produces `dist\VoluHUD.exe` — a single native WinExe (~0.48 MB, `/target:winexe`, C# 5) compiled from all `src\*.cs` files with `src\icon.ico` as its icon.

```
VoluHUD/
├─ src/
│  ├─ Program.cs        # entry point, CLI (--install, --uninstall, --stop, --version, --help), HKCU Run autostart
│  ├─ Settings.cs       # settings.ini + HKCU\Software\VoluHUD + legacy Volume2MediaHelper migration
│  ├─ VoluHudApp.cs     # message loop, animations, SMTC media, volume keys/curve/step, update check thread
│  ├─ CardForms.cs      # layered media card and volume bar windows
│  ├─ Glass.cs          # glass / plain translucent surface painting (tint, frost grain, sheen, edge, shadow)
│  ├─ SettingsPanel.cs  # settings panel window (scale, position, step, curve, glass, startup, updates)
│  ├─ Media.cs          # WinRT/SMTC helpers, album-art decoding, "open player" window lookup
│  ├─ Native.cs         # CoreAudio, low-level keyboard hook, layered window and display P/Invoke
│  ├─ UpdateChecker.cs  # notify-only GitHub Releases check
│  ├─ TrayIcon.cs       # notification-area icon + right-click menu
│  └─ icon.ico          # generated by tools\make-icon.ps1
├─ tools/make-icon.ps1
├─ docs/screenshot.png
├─ build.ps1
└─ README.md, LICENSE, CHANGELOG.md
```

### How it works

- `VoluHUD.exe` is one WinExe process (.NET Framework 4.x): it holds a single-instance mutex `Local\VoluHUD` and runs the message loop directly — there is no PowerShell child, no embedded or extracted script, no watchdog helper. Running the old v1.x `VoluHUD.ps1` from `%LOCALAPPDATA%\VoluHUD` is cleaned up on start. It also puts a `NotifyIcon` in the notification area (menu: Show HUD, Settings, Start with Windows, Check for updates, Exit).
- It draws three per-pixel-alpha layered windows (`VoluHUDCard`, `VoluHUDVolumeBar`, `VoluHUDPanel`) at ~120 fps (follows the primary display refresh rate), polls the Windows media session (SMTC via WinRT) for track info and artwork, uses CoreAudio for master volume and a low-level keyboard hook (`WH_KEYBOARD_LL`) to swallow and apply the volume keys itself. Media keys pass through to Windows and merely make the card visible.
- The glass look is painted directly into the layered bitmaps (translucent cool tint, tiled frost grain, top sheen, white edge highlight, dark drop shadow), so it does not depend on DWM acrylic/blur support; with `Glass=off` the same windows draw a flat translucent dark surface with a neutral border and shadow.
- The update check runs on a background thread once per start (~2.5 s after launch): `GET https://api.github.com/repos/Sogo165/VoluHUD/releases/latest` with a `VoluHUD/<version>` User-Agent and an 8 s timeout. It only compares version numbers and shows a notification; it never downloads or runs anything.

## Compatibility & notes

- Tested on Windows 11; Windows 10 with SMTC media sessions works as well.
- VoluHUD replaces the volume-OSD role of the old *Volume²* utility (and the earlier private helper). Don't run both at once — they would compete for the volume keys.
- No telemetry, no accounts, no auto-updates. The only network request is the optional update check described above; turn it off in the panel or set `UpdateCheck=off` and VoluHUD never touches the network.
- Upgrading from v1.x keeps your settings; the old extracted PowerShell helper script is removed automatically. If a v1.x helper (`powershell.exe` running `VoluHUD.ps1`) was running during the upgrade, end it once in Task Manager (or sign out and back in) so only the new version handles the volume keys.

## License

[MIT](LICENSE)
