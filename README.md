# VoluHUD

A tiny, self-contained **media card + volume bar** for Windows 10/11 — a modern replacement for the plain Windows volume overlay. Dark, rounded, with an iOS-like frosted **glass** look, a soft lavender accent and a soft shadow instead of a glow. One small native executable, no third-party apps, no background services — plus a dedicated Settings window, an About window and a proper per-user uninstaller.

![VoluHUD screenshot](docs/screenshot.png)

## Features

- **Glass appearance** — frosted, translucent glass surfaces (cool tint, fine frost grain, top sheen, crisp white edge) on the card, volume bar and windows; the card and volume bar also sit on a soft dark drop shadow. Prefer it plainer? Turn **Glass** off for a flat translucent dark surface with no frost or sheen.
- **Volume bar with personality** — speaker/mute button, smooth 0–100 % slider (1 % steps, drag), percentage readout (decibels in dB mode), hover shadow and growth. Replaces the Windows volume OSD for volume-key changes.
- **Media card** — album art, title, artist, progress bar (click to seek), previous / play-pause / next buttons, and an **open player ↗** button. Changes of what is playing in the background never pop the card up.
- **Volume keys that belong to the app** — Volume Up / Down / Mute are handled by VoluHUD itself via CoreAudio: configurable **step** 1 / 2 / 5 / 10 % per press (default 2 %), holding a key repeats the steps, changing volume un-mutes, Mute toggles. Media keys (play/pause, next, prev, stop) are only observed and still go to your player.
- **Volume curve** — `Windows` (linear 0–100 % amplitude, like the original VoluHUD / the CoreAudio master scalar) or `dB` (logarithmic: slider position is linear in decibels, −60 dB … 0 dB; the bar reads the level in dB, e.g. `-12.4 dB`; 1 % of the slider = 0.6 dB).
- **One group, six positions** — the volume bar and the card stay together (bar at the very top or bottom, card right below/above it). Pick a corner or center edge in Settings.
- **Dedicated Settings window** — gear button on the card (or tray, or `--settings`) opens a standalone 420×528 window with its own taskbar button: scale 80–160 % (5 % steps), 6 screen positions, **Glass**, volume **Step** (1 / 2 / 5 / 10 %), volume **Curve** (Windows / dB), **Start with Windows**, **Updates** and **Language**, plus **About**, **Open folder**, **Reset** and **Uninstall…** buttons. It sits on the opposite half of the screen from the HUD (and moves there when the position flips), so the HUD stays visible as a live preview; changes are saved automatically. Fully keyboard accessible (Tab / arrows / Space / Enter / Esc).
- **About window** — version, description, license, links to the GitHub repository and releases, live update status and a **Check for updates** button (Settings footer, tray menu or `--about`).
- **Uninstaller** — `--install` registers VoluHUD in **Settings → Apps → Installed apps** (per-user, no admin rights, with `UninstallString` and `QuietUninstallString`). The **Uninstall…** button in Settings and `--uninstall` show a confirmation dialog with an optional *Also delete my settings* checkbox; the running executable removes itself and its (now empty) folder.
- **Reset** — restores the default appearance and behaviour (scale 100 %, bottom-center, step 2 %, Windows curve, updates on, glass on, language Auto) after a confirmation; autostart is left untouched. **Open folder** opens `%APPDATA%\VoluHUD`.
- **Tray icon** — the notification-area icon shows that VoluHUD is running. Right-click it for **Show HUD**, **Settings…**, **About**, **Start with Windows**, **Check for updates** and **Exit**; double-click opens Settings. (New icons may start in the hidden-icons chevron; drag it onto the taskbar to pin it.)
- **Start with Windows** — one toggle in Settings (or the tray menu) adds/removes the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoluHUD` entry (no admin rights, no scheduled task). `--install` / `--uninstall` set the same entry from the command line.
- **Update notification (notify only)** — once per start, a few seconds after launch, VoluHUD asks GitHub for the latest release and, if it is newer, shows a small accent dot on the gear and a tag button (e.g. `v3.0.0`) in Settings. Clicking the tag, or the tray balloon, opens the release page in your browser; the About window shows the full status. Nothing is downloaded or installed automatically, manual checks work even with `UpdateCheck=off`, and the automatic check can be turned off in Settings.
- **Collapse to a thin strip**, expand again with one click, or close everything with ✕. The collapse/expand chevron flips with the HUD position (top: expand down / collapse up; bottom: expand up / collapse down) and the strip keeps the same gap from the volume bar as the full card.
- **Auto-hide** — fades away ~2.5 s after the last action; stays visible while you hover the card, volume bar or open Settings window.
- **Remembers everything** — scale, position, step, curve, glass, language and the update-check preference are stored in `%APPDATA%\VoluHUD\settings.ini` and mirrored to `HKCU\Software\VoluHUD`. The startup state lives in the real Run key. Unhandled errors are appended to `%APPDATA%\VoluHUD\error.log`.
- **Native & self-contained** — a single C# WinExe on .NET Framework 4.x (both ship with Windows). No PowerShell child process, no script extracted to disk, no watchdog, no WMI. Single instance, autostart via HKCU Run.
- **Localized** — Czech on Czech Windows, English everywhere else. Language can be forced in Settings (Auto / Čeština / English) or per run with `-Lang cs|en|auto` / `VOLUHUD_LANG`.

## Download & run

1. Download `VoluHUD.exe` from [Releases](../../releases) (or build it yourself, see below).
2. Double-click it to start, or run in a terminal to also add it to autostart and Apps & features:

   ```powershell
   .\VoluHUD.exe --install
   ```

   `--install` adds `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoluHUD`, registers the uninstaller in `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\VoluHUD` and starts VoluHUD right away. (It also removes the autostart entry of the older pre-VoluHUD helper if present and cleans up the old extracted script.)
3. Press a volume key — the volume bar and media card appear at the top/bottom center (or wherever you set them in Settings via the ⚙ gear button on the card).

> The executable is not code-signed, so SmartScreen may warn on first launch ("Windows protected your PC") — choose **More info → Run anyway**. A code-signing certificate is the only way to remove that prompt for good.

### Command line

| Command | What it does |
| --- | --- |
| `VoluHUD.exe` | Start in the background (single process, single instance). |
| `VoluHUD.exe --install` | Add to autostart, register in Apps & features, remove legacy autostart entry and old helper script, start now. |
| `VoluHUD.exe --uninstall` | Show the uninstall confirmation, then stop, remove autostart + Apps & features entry, delete the program file (settings kept unless *delete settings* is checked). |
| `VoluHUD.exe --uninstall --quiet` (`/S`) | No dialog. Keeps settings. |
| `VoluHUD.exe --uninstall --purge` | No dialog and also deletes `%APPDATA%\VoluHUD` and `HKCU\Software\VoluHUD`. (`--purge` without `--quiet` only pre-checks the *delete settings* box.) |
| `VoluHUD.exe --stop` | Stop the running instance gracefully. |
| `VoluHUD.exe --settings` | Open the Settings window (in the running instance, or start with it open). |
| `VoluHUD.exe --about` | Open the About window (in the running instance, or start with it open). |
| `VoluHUD.exe --version` | Print version. |
| `VoluHUD.exe --help` | Show usage. |
| `VoluHUD.exe -Lang cs\|en\|auto` | Force the UI language for this run (also `VOLUHUD_LANG` env var). |
| `VoluHUD.exe -LogFile path` | Write a diagnostic log (optional). |

`--uninstall` exit codes: `0` = uninstalled, `1` = error, `2` = canceled. Unknown or conflicting options print an error and exit with code `1`.

### Uninstall

Use **Settings → Uninstall…**, **Settings → Apps → Installed apps → VoluHUD → Uninstall**, or:

```powershell
.\VoluHUD.exe --uninstall              # asks first, keeps settings
.\VoluHUD.exe --uninstall --quiet      # no dialog, keeps settings
.\VoluHUD.exe --uninstall --quiet --purge   # no dialog, also deletes settings
```

`--uninstall` removes the autostart value and the Apps & features entry only when they point to the executable being uninstalled. `--purge` deletes `%APPDATA%\VoluHUD` (settings + update-independent data) and `HKCU\Software\VoluHUD`; legacy `Volume2MediaHelper` data is never touched. The program file is deleted right after the process exits.

## Usage tips

- **Gear ⚙ on the card** opens Settings (or brings it to the front): drag the slider to scale everything (80–160 %, 5 % steps), click one of the six screen buttons to move the group (top-left, top-right, bottom-right, bottom-left, bottom-center, top-center), pick the volume **step** (1 %, 2 %, 5 %, 10 %), the **curve** (`Windows` = linear amplitude 0–100 %, `dB` = logarithmic with a decibel readout), toggle **Glass**, **Start with Windows** and the **Updates** check, choose the **Language**, or use **About / Open folder / Reset / Uninstall…**.
- A small accent **dot on the gear** means a newer release exists; open Settings and click the tag button (e.g. `v3.0.0`) or open **About** to see the status and open the release page. The tray balloon on update availability opens the same page when clicked.
- **Tray icon** (right click) is the quickest way to show the HUD, open Settings or About, toggle autostart, check for updates manually (a balloon reports the result) or quit VoluHUD.
- **✕** closes the card, the Settings window and the volume bar immediately; the next media or volume key brings them back.
- **⌃ / ⌄** collapses the card into a slim strip; click the strip (or its chevron) to expand it again. At the top of the screen the card expands downward and collapses upward; at the bottom it is the other way round.
- **↗** opens the app that is currently playing.
- Volume bar: click the speaker to mute/unmute, click or drag on the track to set the volume.
- **Keyboard in Settings / About / dialogs**: Tab and Shift+Tab move focus, arrows (Home / End) change the focused value, Space / Enter activate, Esc or Alt+F4 close. In the confirmation dialogs Enter defaults to Cancel.

## Files & settings

| Path | Purpose |
| --- | --- |
| `%APPDATA%\VoluHUD\settings.ini` | `Scale=` (0.80–1.60), `Position=` (`top-left`, `top-right`, `bottom-right`, `bottom-left`, `bottom-center`, `top-center`), `Step=` (1, 2, 5 or 10), `Curve=` (`windows` or `db`), `UpdateCheck=` (`on` or `off`, default `on`), `Glass=` (`on` or `off`, default `on`), `Language=` (`auto`, `cs` or `en`, default `auto`). |
| `%APPDATA%\VoluHUD\error.log` | Crash log of unhandled errors (created only when an error occurs). |
| `HKCU\Software\VoluHUD` | Registry mirror of the same values (fallback + backup). |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoluHUD` | Autostart entry created by `--install` or the **Start with Windows** toggle; removed by `--uninstall` or the toggle. |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\VoluHUD` | Apps & features entry created by `--install` (refreshed on start when it points to the same exe); removed by `--uninstall` or the in-app uninstaller. |
| `%LOCALAPPDATA%\VoluHUD\VoluHUD.ps1` | Only in v1.x — the old extracted PowerShell helper. v2+ uses no script; it is deleted selectively on start / install / uninstall. |

Settings from the older `Volume2MediaHelper` helper (`%APPDATA%\Volume2MediaHelper`, `HKCU\Software\Volume2MediaHelper`) are read automatically on first start and migrated to the new locations.

## Build from source

Requirements: Windows 10/11, PowerShell 5.1 and the C# compiler that ships with .NET Framework 4.x (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`). Nothing to download.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

This produces `dist\VoluHUD.exe` — a single native WinExe (~0.53 MB, `/target:winexe`, C# 5) compiled from all `src\*.cs` files with `src\icon.ico` as its icon.

```
VoluHUD/
├─ src/
│  ├─ Program.cs         # entry point, CLI (--install, --uninstall, --stop, --settings, --about, --version, --help), crash log
│  ├─ Settings.cs        # settings.ini + HKCU\Software\VoluHUD + legacy Volume2MediaHelper migration
│  ├─ Localization.cs    # language precedence (CLI > env > saved > Windows)
│  ├─ VoluHudApp.cs      # message loop, animations, SMTC media, volume keys/curve/step, windows lifecycle
│  ├─ CardForms.cs       # layered media card and volume bar windows
│  ├─ Glass.cs           # glass / plain translucent surface painting (tint, frost grain, sheen, edge, shadow)
│  ├─ SettingsPanel.cs   # standalone Settings window (420×528, keyboard accessible, auto-save)
│  ├─ AboutForm.cs       # About window with update status and links
│  ├─ ConfirmForm.cs     # confirmation dialog (Reset)
│  ├─ UninstallForm.cs   # uninstall confirmation dialog (also used by --uninstall)
│  ├─ Uninstaller.cs     # Apps & features registration, selective cleanup, self-delete helper
│  ├─ InstanceControl.cs # single-instance named events (--settings/--about/--stop), process targeting
│  ├─ UpdateService.cs   # single update-check coordinator (state, tag, url, error)
│  ├─ TrayIcon.cs        # notification-area icon + right-click menu
│  ├─ Media.cs           # WinRT/SMTC helpers, album-art decoding, "open player" window lookup
│  ├─ Native.cs          # CoreAudio, low-level keyboard hook, layered window and display P/Invoke
│  ├─ UpdateChecker.cs   # notify-only GitHub Releases check
│  └─ icon.ico           # generated by tools\make-icon.ps1
├─ tools/make-icon.ps1
├─ docs/screenshot.png
├─ build.ps1
└─ README.md, LICENSE, CHANGELOG.md
```

### How it works

- `VoluHUD.exe` is one WinExe process (.NET Framework 4.x): it holds a single-instance mutex `Local\VoluHUD` and runs the message loop directly — there is no PowerShell child, no embedded or extracted script, no watchdog helper. A second launch with `--settings` / `--about` signals the running instance through named events (`Local\VoluHUD.Cmd.Settings`, `Local\VoluHUD.Cmd.About`) and exits; `--stop`, `--install` and `--uninstall` use `Local\VoluHUD.Exit` for a graceful shutdown and only then fall back to terminating the process. The tray icon (`NotifyIcon`) menu offers Show HUD, Settings, About, Start with Windows, Check for updates and Exit.
- It draws per-pixel-alpha layered windows: the media card (`VoluHUDCard`) and volume bar (`VoluHUDVolumeBar`) at ~120 fps (follows the primary display refresh rate), plus on-demand windows `VoluHUD Settings` (a normal taskbar window), `VoluHUDAbout`, `VoluHUDConfirm` and `VoluHUDUninstall`. It polls the Windows media session (SMTC via WinRT) for track info and artwork, uses CoreAudio for master volume and a low-level keyboard hook (`WH_KEYBOARD_LL`) to swallow and apply the volume keys itself. Media keys pass through to Windows and merely make the card visible.
- The glass look is painted directly into the layered bitmaps (translucent cool tint, tiled frost grain, top sheen, white edge highlight, dark drop shadow), so it does not depend on DWM acrylic/blur support; with `Glass=off` the same windows draw a flat translucent dark surface with a neutral border and shadow.
- The update check runs on a background thread once per start (~2.5 s after launch): `GET https://api.github.com/repos/Sogo165/VoluHUD/releases/latest` with a `VoluHUD/<version>` User-Agent and an 8 s timeout. It only compares version numbers and shows a notification; it never downloads or runs anything. Manual checks from the tray menu / About share the same service.
- The uninstaller is per-user: `HKCU\...\Uninstall\VoluHUD` is written by `--install` and contains the standard Apps & features values (`DisplayName`, `DisplayVersion`, `Publisher`, `DisplayIcon`, `InstallLocation`, `EstimatedSize`, `InstallDate`, `UninstallString`, `QuietUninstallString`, `URLInfoAbout`, `URLUpdateInfo`, `NoModify`, `NoRepair`). On removal the running exe renames itself to `VoluHUD.exe.del` and a short detached hidden `cmd.exe` helper deletes it after the process exits, then removes the folder if it is empty.

## Compatibility & notes

- Tested on Windows 11; Windows 10 with SMTC media sessions works as well.
- VoluHUD replaces the volume-OSD role of the old *Volume²* utility (and the earlier private helper). Don't run both at once — they would compete for the volume keys.
- No telemetry, no accounts, no auto-updates. The only network request is the optional update check described above; turn it off in Settings (or set `UpdateCheck=off`) and no automatic request is made (manual checks from tray/About still work on demand).
- Upgrading from v1.x / v2.x keeps your settings; the old extracted PowerShell helper script is removed automatically. If a v1.x helper (`powershell.exe` running `VoluHUD.ps1`) was running during the upgrade, end it once in Task Manager (or sign out and back in) so only the new version handles the volume keys.
- **Upgrading from v2.x:** run the new `VoluHUD.exe --install` once (or use **Start with Windows** in Settings) so the Apps & features entry points to the new executable; existing `settings.ini` / registry values are kept and gain `Language=auto`.

## License

[MIT](LICENSE)
