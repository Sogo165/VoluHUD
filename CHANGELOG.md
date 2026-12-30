# Changelog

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
