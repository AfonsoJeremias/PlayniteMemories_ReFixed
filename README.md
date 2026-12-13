<img width="961" height="2866" alt="image" src="https://github.com/user-attachments/assets/d3431753-3744-44eb-a918-c59e25722299" />



基于John Wuller的[SharpMemories](https://github.com/2br-2b/PlayniteMemories)：
- 进行了字符串本地化
- 可自定义重命名（可用变量: {{game}} 游戏名, {{date}} 日期, {{time}} 时间, {{datetime}} 日期时间, {{original}} 原名）
<img width="749" height="298" alt="image" src="https://github.com/user-attachments/assets/1ad255e4-430b-4c03-b540-ebcf4870c367" />

- 可选调用API刷新[screenshotsvisualizer_Fixed](https://github.com/ERROR0cai/screenshotsvisualizer_Fixed)
<img width="941" height="53" alt="image" src="https://github.com/user-attachments/assets/236b3a39-de3a-478d-9aa9-2ae791375d33" />

- 加入截图黑白名单模式
<img width="997" height="763" alt="image" src="https://github.com/user-attachments/assets/852ca297-8992-4d4c-ab59-878c33f2640b" />

- 加入通知功能及其黑白名单模式
<img width="664" height="948" alt="image" src="https://github.com/user-attachments/assets/720b44a9-c4dc-43c8-8736-cbc0bc1afa53" />


- 加入测试功能（当间隔设置为0时，每10秒自动截图1次）
<img width="546" height="57" alt="image" src="https://github.com/user-attachments/assets/0e851d25-d924-40f4-9d2b-b237b9ebaae1" />

- 修复当电脑锁屏息屏时继续截图的bug，可自由选择当游戏在后台时是否继续自动截图（默认禁用）
<img width="448" height="131" alt="image" src="https://github.com/user-attachments/assets/2f44a56c-4cec-4c80-bb9d-0ec34805750f" />

---
虽然[SharpMemories](https://github.com/2br-2b/PlayniteMemories)原版貌似也有调用API刷新，但是我测试下了没效果，好像是[ScreenshotsVisualizer](https://github.com/Lacro59/playnite-screenshotsvisualizer-plugin)不支持（大概）。由于[ScreenshotsVisualizer](https://github.com/Lacro59/playnite-screenshotsvisualizer-plugin)插件默认关闭游戏后自动刷新，并不是截图后立刻刷新，所以我在[ScreenshotsVisualizer](https://github.com/Lacro59/playnite-screenshotsvisualizer-plugin)原版基础上加入了API变成[screenshotsvisualizer_Fixed](https://github.com/ERROR0cai/screenshotsvisualizer_Fixed)，顺便对[SharpMemories](https://github.com/2br-2b/PlayniteMemories)修改了API调用变成[PlayniteMemories_Fixed](https://github.com/ERROR0cai/PlayniteMemories_Fixed)（本插件）


---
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

Capture pipeline (v1.1): hotkey and gamepad only queue a request; one worker grabs the screen with a single BitBlt (like ShareX), gives feedback at once and encodes/saves in parallel, so rapid presses are never dropped. File names have millisecond resolution (`Game_yyyyMMdd_HHmmss_fff.png`) and never overwrite each other. The gamepad shortcut triggers on press by default (setting available).

### Feedback options (v1.1)
Each feedback is independent and customizable (settings page has test buttons and a reset):
- **Sound**: built-in shutter click, Windows system sound or your own file (`.wav` 16-bit gets exact volume control, mp3/others also work), volume 0-100%.
- **Flash**: style (border / tint / both), colour, intensity and duration. The overlay is excluded from screenshots.
- **Rumble**: strength 0-100% and duration 50 ms - 2 s (gamepad shortcuts only).
- Master switch to disable all feedback.

### Capture options
Capture area (game window or whole monitor), mouse cursor on/off separately for hotkey, gamepad and timed captures, PNG/JPEG, per-game subfolder, and an "Open screenshots folder" button.

### Why a helper process?
SDL3 is **not** loaded inside Playnite. Running it in-process (init/quit around every game) interfered with Playnite's own controller handling and left Playnite without controller input after a game closed. The plugin now starts `SharpMemoriesGamepadHelper.exe` when a game starts (or the settings page opens) and stops it afterwards; it also exits by itself if Playnite closes. Playnite's process never touches SDL.
