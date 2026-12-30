# VoluHUD

A tiny, self-contained **media card + volume bar** for Windows 10/11 — a modern replacement for the plain Windows volume overlay. Dark, rounded, with a soft lavender accent and a hover glow. One small executable, no installer, no third-party apps, no network.

![VoluHUD screenshot](docs/screenshot.png)

## Features

- **Volume bar with personality** — speaker/mute button, smooth 0–100 % slider (1 % steps, drag), percentage readout (decibels in dB mode), hover glow and growth. Replaces the Windows volume OSD for volume-key changes.
- **Media card** — album art, title, artist, progress bar (click to seek), previous / play-pause / next buttons, and an **open player ↗** button. Changes of what is playing in the background never pop the card up.
- **Volume keys that belong to the app** — Volume Up / Down / Mute are handled by VoluHUD itself via CoreAudio: configurable **step** 1 / 2 / 5 / 10 % per press (default 2 %), holding a key repeats the steps, changing volume un-mutes, Mute toggles. Media keys (play/pause, next, prev, stop) are only observed and still go to your player.
- **Volume curve** — `Windows` (linear, identical to the original Windows volume keys) or `dB` (logarithmic: slider position is linear in decibels, −60 dB … 0 dB; the bar reads the level in dB, e.g. `-12.4 dB`; 1 % of the slider = 0.6 dB).
- **One group, six positions** — the volume bar and the card stay together (bar at the very top or bottom, card right below/above it). Pick a corner or center edge in the settings panel.
- **Settings panel** — gear button on the card opens a small panel with scale 80–160 % (5 % steps), 6 screen positions, volume step (1 / 2 / 5 / 10 %) and volume curve (Windows / dB).
- **Collapse to a thin strip**, expand again with one click, or close everything with ✕.
- **Auto-hide** — fades away ~2.5 s after the last action; stays visible while you hover the card, panel or volume bar.
- **Remembers everything** — scale, position, step and curve are stored in `%APPDATA%\VoluHUD\settings.ini` and mirrored to `HKCU\Software\VoluHUD`.
- **Self-contained & robust** — Windows APIs only (PowerShell 5.1 + .NET Framework 4.x that ship with Windows). Single instance, auto-restart watchdog, autostart via HKCU Run.
- **Localized** — Czech on Czech Windows, English everywhere else (`-Lang cs|en` or `VOLUHUD_LANG` to override).

## Download & run

1. Download `VoluHUD.exe` from [Releases](../../releases) (or build it yourself, see below).
2. Double-click it to start, or run in a terminal to also add it to autostart:

   ```powershell
   .\VoluHUD.exe --install
   ```

   `--install` adds `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoluHUD` and starts it right away. (It also removes the autostart entry of the older pre-VoluHUD helper if present.)
3. Press a volume key — the volume bar and media card appear at the top/bottom center (or wherever you move them with the ⚙ gear button on the card).

> The executable is not code-signed, so SmartScreen may warn on first launch — choose **More info → Run anyway**.

### Command line

| Command | What it does |
| --- | --- |
| `VoluHUD.exe` | Start in the background (keeps the helper alive). |
| `VoluHUD.exe --install` | Add to autostart, remove legacy autostart entry, start now. |
| `VoluHUD.exe --uninstall` | Remove from autostart, stop, delete the extracted helper. Settings are kept. |
| `VoluHUD.exe --stop` | Stop the running instance (watchdog + helper). |
| `VoluHUD.exe --version` | Print version. |
| `VoluHUD.exe --help` | Show usage. |
| `VoluHUD.exe -Lang cs\|en` | Force the UI language (also `VOLUHUD_LANG` env var). |

### Uninstall manually

```powershell
.\VoluHUD.exe --uninstall
Remove-Item "$env:APPDATA\VoluHUD" -Recurse -Force        # settings (optional)
Remove-Item 'HKCU:\Software\VoluHUD' -Recurse -Force      # settings backup (optional)
```

## Usage tips

- **Gear ⚙ on the card** opens the settings panel: drag the slider to scale everything (80–160 %, 5 % steps), click one of the six screen buttons to move the group (top-left, top-right, bottom-right, bottom-left, bottom-center, top-center), pick the volume **step** (1 %, 2 %, 5 %, 10 %) and the **curve** (`Windows` = linear like Windows itself, `dB` = logarithmic with a decibel readout).
- **✕** closes the card, the settings panel and the volume bar immediately; the next media or volume key brings them back.
- **⌄** collapses the card into a slim strip; click the strip (or its ⌃) to expand it again.
- **↗** opens the app that is currently playing.
- Volume bar: click the speaker to mute/unmute, click or drag on the track to set the volume.

## Files & settings

| Path | Purpose |
| --- | --- |
| `%APPDATA%\VoluHUD\settings.ini` | `Scale=` (0.80–1.60), `Position=` (`top-left`, `top-right`, `bottom-right`, `bottom-left`, `bottom-center`, `top-center`), `Step=` (1, 2, 5 or 10), `Curve=` (`windows` or `db`). |
| `HKCU\Software\VoluHUD` | Registry mirror of the same values (fallback + backup). |
| `%LOCALAPPDATA%\VoluHUD\VoluHUD.ps1` | Helper script extracted from the exe (refreshed automatically on upgrades). |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoluHUD` | Autostart entry created by `--install`. |

Settings from the older `Volume2MediaHelper` helper (`%APPDATA%\Volume2MediaHelper`, `HKCU\Software\Volume2MediaHelper`) are read automatically on first start and migrated to the new locations.

## Build from source

Requirements: Windows 10/11, PowerShell 5.1 and the C# compiler that ships with .NET Framework 4.x (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`). Nothing to download.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
```

This produces `dist\VoluHUD.exe` — a single ~0.5 MB executable with `src\VoluHUD.ps1` embedded as a resource and `src\icon.ico` as its icon.

```
VoluHUD/
├─ src/
│  ├─ VoluHUD.ps1     # the helper: layered WinForms UI, CoreAudio, SMTC media, keyboard hook
│  ├─ Launcher.cs     # watchdog + CLI (--install, --uninstall, --stop, --version)
│  └─ icon.ico        # generated by tools\make-icon.ps1
├─ tools/make-icon.ps1
├─ docs/screenshot.png
├─ build.ps1
└─ README.md, LICENSE, CHANGELOG.md
```

### How it works

- `VoluHUD.exe` (WinExe, .NET Framework 4.x) holds a single-instance mutex, extracts the embedded `VoluHUD.ps1` to `%LOCALAPPDATA%\VoluHUD\` when it changes, starts it with a hidden PowerShell and restarts it ~2 s after it exits.
- The helper draws three per-pixel-alpha layered windows (`VoluHUDCard`, `VoluHUDVolumeBar`, `VoluHUDPanel`) at ~120 fps, polls the Windows media session (SMTC) for track info/artwork, uses CoreAudio for master volume and a low-level keyboard hook (`WH_KEYBOARD_LL`) to swallow and apply the volume keys itself. Media keys pass through to Windows and merely make the card visible.

## Compatibility & notes

- Tested on Windows 11 with Windows PowerShell 5.1; Windows 10 with SMTC media sessions works as well.
- VoluHUD replaces the volume-OSD role of the old *Volume²* utility (and the earlier private helper). Don't run both at once — they would compete for the volume keys.
- Nothing is sent anywhere; there are no dependencies, services, or background downloads.

## License

[MIT](LICENSE)
