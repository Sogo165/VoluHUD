# Changelog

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
