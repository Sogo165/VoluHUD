# Changelog

## 3.0.0 - 2026-12-30

VoluHUD is now a full desktop app: a dedicated Settings window, an About window, a real per-user uninstaller registered in Windows, selectable language and crash logging.

- **Dedicated Settings window** — the in-HUD panel is replaced by a standalone 420×528 window with its own taskbar button. It opens from the gear button on the card, the tray menu or `--settings`. It is placed on the opposite half of the screen from the HUD (top ↔ bottom), moves to the other half when the position flips, and keeps the HUD visible beside it as a live preview. Changes save automatically; if the settings cannot be written, a warning line appears in the footer.
- **Settings window contents** — Size (80–160 %, 5 % steps), Position (6 positions), Glass, Step, Curve, Startup, Updates, Language, then About / Open folder / Reset / Uninstall… and a save-status line. Fully keyboard accessible: Tab / Shift+Tab, arrows, Home / End, Space / Enter, Esc / Alt+F4.
- **About window** — icon, version, description, MIT license, links to the GitHub repository and releases, live update status (not checked / checking / up to date / update available with a link / failed) and a **Check for updates** button. Reachable from the Settings footer, the tray menu and `--about`.
- **Language setting** — Auto / Čeština / English (`Language=auto|cs|en`, default `auto` follows Windows). Switching applies immediately to the Settings window, tray menu, About window and dialogs. `-Lang cs|en|auto` and `VOLUHUD_LANG` override the saved value for one run (precedence: command line > env > saved > Windows).
- **Uninstaller**
  - `--install` registers VoluHUD in **Settings → Apps → Installed apps** (`HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\VoluHUD`, no admin rights): display name, version, publisher, icon, install location, size, date, URLs, `NoModify`/`NoRepair` and `UninstallString` / `QuietUninstallString`. The entry is refreshed on start only when it already points to the same exe; simply running a portable copy never creates it.
  - The in-app **Uninstall…** button and `--uninstall` show a confirmation dialog with an optional *Also delete my settings* checkbox. After confirmation VoluHUD stops, removes its autostart value and Apps & features entry (only if they point to this exe), optionally deletes `%APPDATA%\VoluHUD` and `HKCU\Software\VoluHUD`, then renames and deletes its own executable (the install folder is removed when empty).
  - New command line `VoluHUD.exe --uninstall [--quiet|/S] [--purge]`. Exit codes: `0` = uninstalled, `1` = error, `2` = canceled. **Breaking:** `--uninstall` now asks for confirmation first (it used to uninstall silently); use `--uninstall --quiet` in scripts. `--quiet` keeps settings unless `--purge` is given; `--purge` also deletes the settings folder and registry key.
  - Legacy helper cleanup stays selective (`%LOCALAPPDATA%\VoluHUD\VoluHUD.ps1` only) and legacy `Volume2MediaHelper` data is never touched.
- **Reset** — confirmation dialog (default button Cancel) that restores the defaults: scale 100 %, bottom-center, step 2 %, Windows curve, update check on, glass on, language Auto. Autostart is left untouched.
- **Open folder** — opens `%APPDATA%\VoluHUD` in File Explorer.
- **`--settings` and `--about`** — show the Settings / About window in the already running instance (via `Local\VoluHUD.Cmd.Settings` / `Local\VoluHUD.Cmd.About` named events) or start the app with that window open. A second instance forwards the command and exits.
- **Update checks** — one coordinator shared by the card gear dot, the Settings tag button, the About status line and tray balloons. Automatic check once per start (respects `UpdateCheck`), manual checks from the tray and About work even when `UpdateCheck=off`; the tray balloon reports manual results, the automatic one only announces an available update once.
- **Crash log** — unhandled UI and domain exceptions are appended to `%APPDATA%\VoluHUD\error.log`.
- **HUD polish** — the collapsed strip keeps the same gap from the volume bar as the expanded card, and the collapse/expand chevrons follow the HUD position (at the top: expand down / collapse up; at the bottom: expand up / collapse down).
- **CLI validation** — unknown or conflicting options print an error and exit with code `1`; `--quiet` and `--purge` are accepted only with `--uninstall`; `-Lang` accepts `cs`, `en` or `auto`.
- New setting `Language=auto|cs|en` (default `auto`) in `%APPDATA%\VoluHUD\settings.ini` and `HKCU\Software\VoluHUD`; existing settings gain it on first start with all other values untouched. Everything from 2.1.0 (glass look, volume bar, dB curve, step 1/2/5/10 %, six positions, scale 80–160 %, media card with seek/cover/open-player/collapse, auto-hide, close ✕, single instance, migration) is kept.

## 2.1.0 - 2026-12-30

- **Glass appearance (default on)** — iOS-like frosted glass: translucent cool tint, fine frost grain, top sheen and crisp white glass edge on the media card, volume bar and settings panel; the card and volume bar also get a soft dark drop shadow instead of the old bright lavender glow.
- **Glass toggle** — new **Glass** row in the settings panel (`Sklo` in Czech): turn it off for a plain flat translucent dark surface without frost or sheen.
- New setting `Glass=on|off` (default `on`) in `%APPDATA%\VoluHUD\settings.ini` and `HKCU\Software\VoluHUD`; existing settings keep their values and gain `Glass=on` on first start.
- **Toned-down UI** — softer lavender accent, neutral translucent controls, tracks and dividers, and translucent white borders on selected pills/buttons (no more glowing outline).

## 2.0.0 - 2026-12-30

Complete native rewrite: a single C# WinExe, no PowerShell child process and no script on disk.

- **Single native executable** — all logic is compiled C# (.NET Framework 4.x, `csc.exe` that ships with Windows): message loop, layered WinForms UI, CoreAudio volume, SMTC media (WinRT), keyboard hook and the update check run in one process. The v1.x launcher/watchdog pair, the embedded `VoluHUD.ps1` and `powershell -WindowStyle Hidden -ExecutionPolicy Bypass` are gone, and the legacy `%LOCALAPPDATA%\VoluHUD\VoluHUD.ps1` is deleted automatically on start / install / uninstall.
- **Tray icon** — VoluHUD now shows a notification-area icon so you can tell it is running. Right-click menu: **Show HUD**, **Settings…**, **Start with Windows** (checkable), **Check for updates**, **Exit**; double-click opens the settings panel. Update-check results are also reported by a tray balloon (clicking it opens the release page when an update is available).
- **Settings panel: Startup toggle** — adds/removes the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoluHUD` entry (same entry as `--install` / `--uninstall`; state is read from the real Run key).
- **Settings panel: Updates toggle + notify-only update check** — once per start (~2.5 s after launch) VoluHUD asks GitHub Releases for the latest version. When a newer release exists, the gear button gets a small accent dot and the panel shows a tag button (e.g. `v2.0.0`); clicking it opens the release page in the browser. Nothing is downloaded or installed automatically and the check can be disabled.
- New setting `UpdateCheck=on|off` (default `on`) in `%APPDATA%\VoluHUD\settings.ini` and `HKCU\Software\VoluHUD`; `--install` / `--uninstall` / `--stop` no longer rely on WMI.
- Fixed `-Lang` / `-LogFile` argument parsing when they are not the first argument.
- Everything from 1.1.0 is kept: volume bar, dB curve, step 1/2/5/10 %, six positions, scale 80–160 %, media card with seek/cover/open-player/collapse, auto-hide, close ✕, single instance, legacy `Volume2MediaHelper` settings migration, Czech/English UI.

## 1.1.0 - 2026-12-30

- Settings panel: **Step** row — volume step per key press: 1 %, 2 %, 5 % or 10 % (default 2 %).
- Settings panel: **Curve** row — volume curve `Windows` (linear, same as the original Windows volume keys) or `dB` (logarithmic: slider position is linear in decibels, −60 dB … 0 dB, 1 % = 0.6 dB). In dB mode the volume bar shows the level in decibels (e.g. `-12.4 dB`) instead of percent.
- Slider and volume keys follow the chosen curve and step; changes stay valid while switching between curves.
- Settings `Step=` and `Curve=` added to `%APPDATA%\VoluHUD\settings.ini` and `HKCU\Software\VoluHUD` (old settings files and registry keys migrate with defaults 2 % / Windows).

## 1.0.0 - 2026-12-30

First public release (successor of the private `Volume2MediaHelper` helper and its earlier Volume²-based versions).

- Renamed to **VoluHUD**: window titles, mutex, settings folder (`%APPDATA%\VoluHUD`), registry key (`HKCU\Software\VoluHUD`).
- Single-file `VoluHUD.exe` launcher: embeds the helper script, extracts it to `%LOCALAPPDATA%\VoluHUD`, runs it hidden, restarts it on exit; `--install`, `--uninstall`, `--stop`, `--version`, `--help`.
- Application icon.
- UI language follows Windows: Czech on Czech Windows, English otherwise (`-Lang cs|en` / `VOLUHUD_LANG`).
- Automatic migration of scale/position from the legacy `Volume2MediaHelper` settings file and registry key.
- Media card with album art, progress seeking, playback buttons, open-player, collapse strip, close, settings panel (scale 80–160 %, 6 positions).
- Own volume bar with mute button and slider; own volume-key handling (CoreAudio, 2 % steps, auto-unmute, mute toggle); media keys pass through.
