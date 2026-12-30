# Changelog

## 1.0.0 - 2026-12-30

First public release (successor of the private `Volume2MediaHelper` helper and its earlier Volume²-based versions).

- Renamed to **VoluHUD**: window titles, mutex, settings folder (`%APPDATA%\VoluHUD`), registry key (`HKCU\Software\VoluHUD`).
- Single-file `VoluHUD.exe` launcher: embeds the helper script, extracts it to `%LOCALAPPDATA%\VoluHUD`, runs it hidden, restarts it on exit; `--install`, `--uninstall`, `--stop`, `--version`, `--help`.
- Application icon.
- UI language follows Windows: Czech on Czech Windows, English otherwise (`-Lang cs|en` / `VOLUHUD_LANG`).
- Automatic migration of scale/position from the legacy `Volume2MediaHelper` settings file and registry key.
- Media card with album art, progress seeking, playback buttons, open-player, collapse strip, close, settings panel (scale 80–160 %, 6 positions).
- Own volume bar with mute button and slider; own volume-key handling (CoreAudio, 2 % steps, auto-unmute, mute toggle); media keys pass through.
