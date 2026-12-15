## Gamepad screenshot shortcut / 手柄截图快捷键 (new)

Take on-demand screenshots with your controller while a game is running (handy for Playnite on a TV).
Powered by SDL3 running in a separate helper process (`SharpMemoriesGamepadHelper.exe`, `SDL3.dll` and `gamecontrollerdb.txt` are bundled), ideas ported from [Gamepad-Screenshot](https://github.com/AfonsoJeremias/Gamepad-Screenshot).

- **Native buttons by default**: Xbox Share, PlayStation Create/Share, Nintendo Switch Capture.
- **Custom mapping**: *Settings → Gamepad Screenshot Shortcut → Record new combination*, then press (and release) any button or combination on the controller (e.g. L3 + R3, or the Guide/Home button). Up to 4 buttons per combo, any number of combos, all connected controllers are listened to. The shortcut fires when the buttons are released.
- **Feedback**: sound (system sound or your own `.wav`), a short screen flash (borderless/windowed games) and controller rumble, each switchable. Also applies to the keyboard hotkey.
- **Image output** (from Gamepad-Screenshot): PNG or JPEG with quality, optional mouse cursor.
- The shortcut uses the same per-library filter as the keyboard hotkey (Steam is off by default).
- The "automatic screenshots" switch now only controls the timed captures and the folder monitor; the hotkey and the gamepad shortcut work independently.

Requirements: Windows 10/11 and the Microsoft Visual C++ runtime (both 32-bit and 64-bit Playnite are supported: `SDL3.dll` for 64-bit, `x86\SDL3.dll` for 32-bit). Note that Windows Game Bar / Steam Input may also react to the same button.

Paths (output folder, monitor folder, custom sound) accept Windows variables such as `%USERPROFILE%`, `%APPDATA%` and Playnite variables such as `{PlayniteDir}`, `{ExtensionDir}`, `{InstallDir}`, `{InstallDirName}`, `{Name}`, `{Platform}`, `{ImagePath}`.

Capture pipeline (v1.2): hotkey and gamepad only queue a request; one worker grabs the screen with a single BitBlt (like ShareX), gives feedback at once and encodes/saves in parallel, so rapid presses are never dropped. File names have millisecond resolution (`Game_yyyyMMdd_HHmmss_fff.png`) and never overwrite each other. The gamepad shortcut triggers on press by default (setting available).

### Feedback options (v1.2)
Each feedback is independent and customizable (settings page has test buttons and a reset):
- **Sound**: built-in shutter click, Windows system sound or your own file (`.wav` 16-bit gets exact volume control, mp3/others also work), volume 0-100%.
- **Flash**: style (border / tint / both), colour, intensity and duration. The overlay is excluded from screenshots.
- **Rumble**: strength 0-100% and duration 50 ms - 2 s (gamepad shortcuts only).
- Master switch to disable all feedback.

### Capture options
Capture area (game window or whole monitor), mouse cursor on/off separately for hotkey, gamepad and timed captures, PNG/JPEG, per-game subfolder, and an "Open screenshots folder" button.

### Why a helper process?
SDL3 is **not** loaded inside Playnite. Running it in-process (init/quit around every game) interfered with Playnite's own controller handling and left Playnite without controller input after a game closed. The plugin now starts `SharpMemoriesGamepadHelper.exe` when a game starts (or the settings page opens) and stops it afterwards; it also exits by itself if Playnite closes. Playnite's process never touches SDL.

## Video recording (v1.2)

Record your game with a hotkey or from the controller. Everything heavy runs outside Playnite, in `SharpMemoriesRecorder.exe` (low priority), which drives FFmpeg:

- **Capture**: Windows Desktop Duplication (`ddagrab`), frames stay on the GPU.
- **Encoding**: NVIDIA NVENC, AMD AMF or Intel Quick Sync (H.264); CPU x264 only as a fallback. "Automatic" picks the lightest one that really works on your PC (tested with a real encode).
- **Audio**: the system audio (what you hear) captured with WASAPI loopback, encoded as AAC. Audio and video share one clock so they stay in sync.
- **Quality presets** (based on YouTube/OBS recommendations): Low 30 fps 6 Mbps, Standard 60 fps 12 Mbps (default), High 60 fps 20 Mbps (all at 1080p, scaled by resolution), or Custom. AAC 160 kbps by default.
- **Crash-safe files**: fragmented MP4 (or MKV), so a crash or a power cut still leaves a playable file.
- **Start/stop**: dedicated hotkey (toggle, default F10) and, on the controller, the native capture button **held** for 2 s (configurable 0.5 - 10 s). A tap is still a screenshot, and no screenshot is taken while you hold.
- **Feedback**: a flash in a primary colour (red) when recording starts and a secondary colour (green) when it ends, plus the usual sound/rumble. The colours are configurable.
- **Safety**: stops by itself when the game closes, at a maximum length, or when the disk is nearly full; timed screenshots pause while recording.
- **FFmpeg** is not bundled (about 90 MB). Use *Download FFmpeg* in the settings (pinned release, SHA-256 verified) or point to your own `ffmpeg.exe`. *Record 5 seconds now* checks picture and sound, and `recording.log` shows the exact FFmpeg command.

Tips for the best performance: keep the encoder on Automatic (a GPU encoder), keep the resolution at "same as the monitor", keep the low-priority option on, and use Low/Standard if the GPU is already at 100 % in the game.

Also from the ERROR0cai fork: file name template, Playnite notifications, timed screenshots only when the game is in the foreground and never on a locked PC, and a 10-second test mode.
