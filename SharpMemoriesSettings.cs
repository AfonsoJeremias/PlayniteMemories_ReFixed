using Playnite.SDK;
using Playnite.SDK.Data;
using Playnite.SDK.Plugins;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;

namespace SharpMemories
{
    // Helper class for UI binding to library plugin settings
    public class LibraryPluginInfo : ObservableObject
    {
        private bool isHotkeyEnabled;

        public Guid Id { get; set; }
        public string Name { get; set; }
        public bool IsHotkeyEnabled
        {
            get => isHotkeyEnabled;
            set => SetValue(ref isHotkeyEnabled, value);
        }
    }

    public class SharpMemoriesSettings : ObservableObject
    {
        private bool enabled = true;
        private int intervalMinutes = 15;
        private string outputFolder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Playnite");
        private string monitorFolder = string.Empty;
        private bool enableMonitoring = true;

        // Hotkey settings
        private bool enableHotkey = true;
        private Key hotkeyKey = Key.F12;
        private bool hotkeyCtrl = false;
        private bool hotkeyAlt = false;
        private bool hotkeyShift = false;
        private bool hotkeySuppressKey = true; // Prevent the key from being passed to the application

        // Per-library hotkey enable flags - dynamic dictionary keyed by library plugin ID
        private Dictionary<Guid, bool> hotkeyEnabledByLibrary = new Dictionary<Guid, bool>();

        // Gamepad shortcut settings
        private bool enableGamepad = true;
        private bool gamepadUseDefaults = true;
        private bool gamepadTriggerOnPress = true;
        private ObservableCollection<string> gamepadCombos = new ObservableCollection<string>();

        // Feedback after on-demand captures (hotkey and gamepad)
        private bool feedbackEnabled = true;
        private bool feedbackSound = true;
        private string feedbackSoundSource = "builtin"; // builtin | system | custom
        private string feedbackSoundPath = string.Empty;
        private int feedbackSoundVolume = 70;
        private bool feedbackFlash = true;
        private int feedbackFlashMs = 350;
        private int feedbackFlashIntensity = 60;
        private string feedbackFlashColor = "#FFFFFF";
        private string feedbackFlashStyle = "both"; // border | fill | both
        private bool feedbackRumble = true;
        private int feedbackRumbleStrength = 60;
        private int feedbackRumbleMs = 220;

        // Image output / capture
        private string imageFormat = "png";
        private int jpegQuality = 85;
        private string captureArea = "game"; // game | monitor
        private bool cursorInHotkey = false;
        private bool cursorInGamepad = false;
        private bool cursorInTimed = false;
        private bool subfolderPerGame = true;

        // Naming, notifications and timed-capture behaviour
        private string fileNameTemplate = FileNaming.DefaultTemplate;
        private bool notifyOnScreenshot = false;
        private bool renameImportedFiles = false;
        private bool timedOnlyWhenForeground = true;
        private bool timedPauseWhileRecording = true;
        private bool timedTestMode = false;

        // Video recording
        private bool enableRecording = true;
        private bool enableRecordHotkey = true;
        private Key recordHotkeyKey = Key.F10;
        private bool recordHotkeyCtrl = false;
        private bool recordHotkeyAlt = false;
        private bool recordHotkeyShift = false;
        private bool recordHotkeySuppressKey = true;
        private bool gamepadRecordEnabled = true;
        private bool gamepadRecordUseDefaults = true;
        private ObservableCollection<string> gamepadRecordCombos = new ObservableCollection<string>();
        private double gamepadRecordHoldSeconds = 2.0;
        private string recordingFolder = string.Empty;
        private string ffmpegPath = string.Empty;
        private string recordPreset = "standard"; // low | standard | high | custom
        private int recordFps = 60;
        private int recordHeight = 0;             // 0 = monitor's own height
        private int recordBitrateKbps = 0;        // custom preset only, 0 = automatic
        private string recordEncoder = "auto";    // auto | nvenc | amf | qsv | x264
        private string recordContainer = "mp4";   // mp4 | mkv
        private bool recordAudio = true;
        private int recordAudioKbps = 160;
        private int recordAudioOffsetMs = 0;
        private string recordCaptureArea = "monitor"; // monitor | game
        private bool recordCursor = false;
        private int recordMonitorIndex = -1;      // -1 = automatic
        private bool recordLowPriority = true;
        private int recordMaxMinutes = 0;         // 0 = unlimited
        private int recordMinFreeMb = 1000;
        private string recordFlashStartColor = "#FF2D2D";
        private string recordFlashStopColor = "#2DFF5A";
        private bool recordNotify = true;
        private string probeSummary = string.Empty;
        private string probeStamp = string.Empty;

        public bool Enabled { get => enabled; set => SetValue(ref enabled, value); }
        public int IntervalMinutes { get => intervalMinutes; set => SetValue(ref intervalMinutes, value); }
        public string OutputFolder { get => outputFolder; set => SetValue(ref outputFolder, value); }
        public string MonitorFolder { get => monitorFolder; set => SetValue(ref monitorFolder, value); }
        public bool EnableMonitoring { get => enableMonitoring; set => SetValue(ref enableMonitoring, value); }

        // Hotkey properties
        public bool EnableHotkey { get => enableHotkey; set => SetValue(ref enableHotkey, value); }
        public Key HotkeyKey { get => hotkeyKey; set => SetValue(ref hotkeyKey, value); }
        public bool HotkeyCtrl { get => hotkeyCtrl; set => SetValue(ref hotkeyCtrl, value); }
        public bool HotkeyAlt { get => hotkeyAlt; set => SetValue(ref hotkeyAlt, value); }
        public bool HotkeyShift { get => hotkeyShift; set => SetValue(ref hotkeyShift, value); }
        public bool HotkeySuppressKey { get => hotkeySuppressKey; set => SetValue(ref hotkeySuppressKey, value); }

        // Gamepad properties
        public bool EnableGamepad { get => enableGamepad; set => SetValue(ref enableGamepad, value); }
        /// <summary>Fire as soon as the button goes down (fastest) instead of when it is released.</summary>
        public bool GamepadTriggerOnPress { get => gamepadTriggerOnPress; set => SetValue(ref gamepadTriggerOnPress, value); }
        /// <summary>Use the controller's native Share / Create / Capture button.</summary>
        public bool GamepadUseDefaults { get => gamepadUseDefaults; set => SetValue(ref gamepadUseDefaults, value); }
        /// <summary>Custom combinations, SDL button names joined by commas, e.g. "leftstick,rightstick".</summary>
        public ObservableCollection<string> GamepadCombos { get => gamepadCombos; set => SetValue(ref gamepadCombos, value); }

        // Feedback properties
        public bool FeedbackEnabled { get => feedbackEnabled; set => SetValue(ref feedbackEnabled, value); }
        public bool FeedbackSound { get => feedbackSound; set => SetValue(ref feedbackSound, value); }
        public string FeedbackSoundSource { get => feedbackSoundSource; set { SetValue(ref feedbackSoundSource, value); OnPropertyChanged(nameof(IsSoundCustom)); OnPropertyChanged(nameof(IsSoundVolumeAdjustable)); } }
        public string FeedbackSoundPath { get => feedbackSoundPath; set => SetValue(ref feedbackSoundPath, value); }
        public int FeedbackSoundVolume { get => feedbackSoundVolume; set => SetValue(ref feedbackSoundVolume, value); }
        public bool FeedbackFlash { get => feedbackFlash; set => SetValue(ref feedbackFlash, value); }
        public int FeedbackFlashMs { get => feedbackFlashMs; set => SetValue(ref feedbackFlashMs, value); }
        public int FeedbackFlashIntensity { get => feedbackFlashIntensity; set => SetValue(ref feedbackFlashIntensity, value); }
        public string FeedbackFlashColor { get => feedbackFlashColor; set => SetValue(ref feedbackFlashColor, value); }
        public string FeedbackFlashStyle { get => feedbackFlashStyle; set => SetValue(ref feedbackFlashStyle, value); }
        public bool FeedbackRumble { get => feedbackRumble; set => SetValue(ref feedbackRumble, value); }
        public int FeedbackRumbleStrength { get => feedbackRumbleStrength; set => SetValue(ref feedbackRumbleStrength, value); }
        public int FeedbackRumbleMs { get => feedbackRumbleMs; set => SetValue(ref feedbackRumbleMs, value); }

        [Playnite.SDK.Data.DontSerialize]
        public bool IsSoundCustom => string.Equals(feedbackSoundSource, "custom", StringComparison.OrdinalIgnoreCase);

        [Playnite.SDK.Data.DontSerialize]
        public bool IsSoundVolumeAdjustable => !string.Equals(feedbackSoundSource, "system", StringComparison.OrdinalIgnoreCase);

        // Image output / capture properties
        public string ImageFormat { get => imageFormat; set { SetValue(ref imageFormat, value); OnPropertyChanged(nameof(IsJpeg)); } }
        public int JpegQuality { get => jpegQuality; set => SetValue(ref jpegQuality, value); }
        public string CaptureArea { get => captureArea; set => SetValue(ref captureArea, value); }
        public bool CursorInHotkey { get => cursorInHotkey; set => SetValue(ref cursorInHotkey, value); }
        public bool CursorInGamepad { get => cursorInGamepad; set => SetValue(ref cursorInGamepad, value); }
        public bool CursorInTimed { get => cursorInTimed; set => SetValue(ref cursorInTimed, value); }
        public bool SubfolderPerGame { get => subfolderPerGame; set => SetValue(ref subfolderPerGame, value); }

        [Playnite.SDK.Data.DontSerialize]
        public bool IsJpeg => string.Equals(imageFormat, "jpg", StringComparison.OrdinalIgnoreCase)
                           || string.Equals(imageFormat, "jpeg", StringComparison.OrdinalIgnoreCase);

        // Naming / notifications / timed capture
        public string FileNameTemplate { get => fileNameTemplate; set => SetValue(ref fileNameTemplate, value); }
        public bool NotifyOnScreenshot { get => notifyOnScreenshot; set => SetValue(ref notifyOnScreenshot, value); }
        public bool RenameImportedFiles { get => renameImportedFiles; set => SetValue(ref renameImportedFiles, value); }
        public bool TimedOnlyWhenForeground { get => timedOnlyWhenForeground; set => SetValue(ref timedOnlyWhenForeground, value); }
        public bool TimedPauseWhileRecording { get => timedPauseWhileRecording; set => SetValue(ref timedPauseWhileRecording, value); }
        public bool TimedTestMode { get => timedTestMode; set => SetValue(ref timedTestMode, value); }

        // Video recording
        public bool EnableRecording { get => enableRecording; set => SetValue(ref enableRecording, value); }
        public bool EnableRecordHotkey { get => enableRecordHotkey; set => SetValue(ref enableRecordHotkey, value); }
        public Key RecordHotkeyKey { get => recordHotkeyKey; set => SetValue(ref recordHotkeyKey, value); }
        public bool RecordHotkeyCtrl { get => recordHotkeyCtrl; set => SetValue(ref recordHotkeyCtrl, value); }
        public bool RecordHotkeyAlt { get => recordHotkeyAlt; set => SetValue(ref recordHotkeyAlt, value); }
        public bool RecordHotkeyShift { get => recordHotkeyShift; set => SetValue(ref recordHotkeyShift, value); }
        public bool RecordHotkeySuppressKey { get => recordHotkeySuppressKey; set => SetValue(ref recordHotkeySuppressKey, value); }
        public bool GamepadRecordEnabled { get => gamepadRecordEnabled; set => SetValue(ref gamepadRecordEnabled, value); }
        public bool GamepadRecordUseDefaults { get => gamepadRecordUseDefaults; set => SetValue(ref gamepadRecordUseDefaults, value); }
        public ObservableCollection<string> GamepadRecordCombos { get => gamepadRecordCombos; set => SetValue(ref gamepadRecordCombos, value); }
        public double GamepadRecordHoldSeconds { get => gamepadRecordHoldSeconds; set => SetValue(ref gamepadRecordHoldSeconds, value); }
        public string RecordingFolder { get => recordingFolder; set => SetValue(ref recordingFolder, value); }
        public string FfmpegPath { get => ffmpegPath; set => SetValue(ref ffmpegPath, value); }
        public string RecordPreset { get => recordPreset; set { SetValue(ref recordPreset, value); OnPropertyChanged(nameof(IsRecordPresetCustom)); } }
        public int RecordFps { get => recordFps; set => SetValue(ref recordFps, value); }
        public int RecordHeight { get => recordHeight; set => SetValue(ref recordHeight, value); }
        public int RecordBitrateKbps { get => recordBitrateKbps; set => SetValue(ref recordBitrateKbps, value); }
        public string RecordEncoder { get => recordEncoder; set => SetValue(ref recordEncoder, value); }
        public string RecordContainer { get => recordContainer; set => SetValue(ref recordContainer, value); }
        public bool RecordAudio { get => recordAudio; set => SetValue(ref recordAudio, value); }
        public int RecordAudioKbps { get => recordAudioKbps; set => SetValue(ref recordAudioKbps, value); }
        public int RecordAudioOffsetMs { get => recordAudioOffsetMs; set => SetValue(ref recordAudioOffsetMs, value); }
        public string RecordCaptureArea { get => recordCaptureArea; set => SetValue(ref recordCaptureArea, value); }
        public bool RecordCursor { get => recordCursor; set => SetValue(ref recordCursor, value); }
        public int RecordMonitorIndex { get => recordMonitorIndex; set => SetValue(ref recordMonitorIndex, value); }
        public bool RecordLowPriority { get => recordLowPriority; set => SetValue(ref recordLowPriority, value); }
        public int RecordMaxMinutes { get => recordMaxMinutes; set => SetValue(ref recordMaxMinutes, value); }
        public int RecordMinFreeMb { get => recordMinFreeMb; set => SetValue(ref recordMinFreeMb, value); }
        public string RecordFlashStartColor { get => recordFlashStartColor; set => SetValue(ref recordFlashStartColor, value); }
        public string RecordFlashStopColor { get => recordFlashStopColor; set => SetValue(ref recordFlashStopColor, value); }
        public bool RecordNotify { get => recordNotify; set => SetValue(ref recordNotify, value); }
        public string ProbeSummary { get => probeSummary; set => SetValue(ref probeSummary, value); }
        public string ProbeStamp { get => probeStamp; set => SetValue(ref probeStamp, value); }

        [Playnite.SDK.Data.DontSerialize]
        public bool IsRecordPresetCustom => string.Equals(recordPreset, "custom", StringComparison.OrdinalIgnoreCase);

        public string GetRecordHotkeyDisplayString()
        {
            var parts = new List<string>();
            if (recordHotkeyCtrl) parts.Add("Ctrl");
            if (recordHotkeyAlt) parts.Add("Alt");
            if (recordHotkeyShift) parts.Add("Shift");
            parts.Add(recordHotkeyKey.ToString());
            return string.Join(" + ", parts);
        }

        public void ResetFeedbackToDefaults()
        {
            var d = new SharpMemoriesSettings();
            FeedbackEnabled = d.feedbackEnabled;
            FeedbackSound = d.feedbackSound;
            FeedbackSoundSource = d.feedbackSoundSource;
            FeedbackSoundPath = d.feedbackSoundPath;
            FeedbackSoundVolume = d.feedbackSoundVolume;
            FeedbackFlash = d.feedbackFlash;
            FeedbackFlashMs = d.feedbackFlashMs;
            FeedbackFlashIntensity = d.feedbackFlashIntensity;
            FeedbackFlashColor = d.feedbackFlashColor;
            FeedbackFlashStyle = d.feedbackFlashStyle;
            FeedbackRumble = d.feedbackRumble;
            FeedbackRumbleStrength = d.feedbackRumbleStrength;
            FeedbackRumbleMs = d.feedbackRumbleMs;
            RecordFlashStartColor = d.recordFlashStartColor;
            RecordFlashStopColor = d.recordFlashStopColor;
        }

        // Per-library hotkey enable property - exposed as dictionary
        public Dictionary<Guid, bool> HotkeyEnabledByLibrary
        {
            get => hotkeyEnabledByLibrary;
            set => SetValue(ref hotkeyEnabledByLibrary, value);
        }

        // Helper method to check if hotkey is enabled for a specific library
        public bool IsHotkeyEnabledForLibrary(Guid libraryId)
        {
            // If we have an explicit setting for this library, use it
            if (hotkeyEnabledByLibrary.TryGetValue(libraryId, out bool enabled))
            {
                return enabled;
            }

            // Steam library ID (CB91DFC9-B977-43BF-8E70-55F46E410FAB) - disable hotkey by default
            // Other libraries default to enabled
            return libraryId != Guid.Parse("CB91DFC9-B977-43BF-8E70-55F46E410FAB");
        }

        // Helper method to set hotkey enabled state for a specific library
        public void SetHotkeyEnabledForLibrary(Guid libraryId, bool enabled)
        {
            hotkeyEnabledByLibrary[libraryId] = enabled;
            OnPropertyChanged(nameof(HotkeyEnabledByLibrary));
        }

        // Combinations that should trigger a screenshot for a controller family
        public List<int[]> GetGamepadCombos(GamepadBrand brand)
        {
            var result = new List<int[]>();
            if (!enableGamepad) return result;

            if (gamepadUseDefaults)
                result.Add(GamepadButtons.DefaultShortcut(brand));

            foreach (var text in gamepadCombos)
            {
                var combo = GamepadButtons.ParseCombo(text);
                if (combo != null && !result.Any(r => r.OrderBy(x => x).SequenceEqual(combo.OrderBy(x => x))))
                    result.Add(combo);
            }
            return result;
        }

        /// <summary>Controller combinations that must be HELD to start/stop a recording.</summary>
        public List<int[]> GetGamepadRecordCombos(GamepadBrand brand)
        {
            var result = new List<int[]>();
            if (!enableGamepad || !enableRecording || !gamepadRecordEnabled) return result;

            if (gamepadRecordUseDefaults)
                result.Add(GamepadButtons.DefaultShortcut(brand));

            foreach (var text in gamepadRecordCombos)
            {
                var combo = GamepadButtons.ParseCombo(text);
                if (combo != null && !result.Any(r => r.OrderBy(x => x).SequenceEqual(combo.OrderBy(x => x))))
                    result.Add(combo);
            }
            return result;
        }

        // Helper method to get a formatted display string for the current hotkey
        public string GetHotkeyDisplayString()
        {
            var parts = new List<string>();
            if (hotkeyCtrl) parts.Add("Ctrl");
            if (hotkeyAlt) parts.Add("Alt");
            if (hotkeyShift) parts.Add("Shift");
            parts.Add(hotkeyKey.ToString());

            return string.Join(" + ", parts);
        }
    }

    public class SharpMemoriesSettingsViewModel : ObservableObject, ISettings
    {
        private readonly SharpMemories plugin;
        private SharpMemoriesSettings editingClone { get; set; }

        private SharpMemoriesSettings settings;
        public SharpMemoriesSettings Settings
        {
            get => settings;
            set
            {
                settings = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HotkeyDisplayString));
            }
        }

        private List<LibraryPluginInfo> libraryPlugins;
        public List<LibraryPluginInfo> LibraryPlugins
        {
            get => libraryPlugins;
            set
            {
                libraryPlugins = value;
                OnPropertyChanged();
            }
        }

        private bool isRecordingHotkey = false;
        public bool IsRecordingHotkey
        {
            get => isRecordingHotkey;
            set
            {
                isRecordingHotkey = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(RecordButtonText));
            }
        }

        public string RecordButtonText => IsRecordingHotkey ? "Press a key combination..." : "Record Hotkey";

        public string HotkeyDisplayString => Settings?.GetHotkeyDisplayString() ?? "None";

        // ---- Gamepad shortcut UI support ----

        private const int RecordTimeoutSeconds = 20;

        /// <summary>Set by the plugin so the settings page can record controller combinations.</summary>
        public GamepadInputManager GamepadManager { get; set; }

        /// <summary>Set by the plugin so the settings page can test sound / flash / rumble.</summary>
        public FeedbackManager Feedback { get; set; }

        private bool gamepadAcquired;
        private System.Threading.Timer recordTimeout;

        private bool isRecordingGamepad = false;
        public bool IsRecordingGamepad
        {
            get => isRecordingGamepad;
            set
            {
                isRecordingGamepad = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(GamepadRecordButtonText));
                OnPropertyChanged(nameof(GamepadVideoRecordButtonText));
            }
        }

        private bool recordingTargetVideo;
        public string GamepadRecordButtonText => IsRecordingGamepad && !recordingTargetVideo ? "Cancel" : "Record new combination";
        public string GamepadVideoRecordButtonText => IsRecordingGamepad && recordingTargetVideo ? "Cancel" : "Record new combination";

        private string gamepadStatus = "Press \"Record\", then press (or hold) the button(s) you want on your controller and release them.";
        public string GamepadStatus
        {
            get => gamepadStatus;
            set { gamepadStatus = value; OnPropertyChanged(); }
        }

        private string connectedControllersText = string.Empty;
        public string ConnectedControllersText
        {
            get => connectedControllersText;
            set { connectedControllersText = value; OnPropertyChanged(); }
        }

        private string manualCombo = string.Empty;
        public string ManualCombo
        {
            get => manualCombo;
            set { manualCombo = value; OnPropertyChanged(); }
        }

        public string GamepadDefaultsDescription =>
            "Xbox: Share button   |   PlayStation: Create (PS5) / Share (PS4) button   |   Switch Pro: Capture button";

        private string feedbackTestStatus = string.Empty;
        public string FeedbackTestStatus
        {
            get => feedbackTestStatus;
            set { feedbackTestStatus = value; OnPropertyChanged(); }
        }

        private void RefreshConnectedControllers()
        {
            RunOnUi(() =>
            {
                if (GamepadManager == null || !GamepadManager.IsAvailable)
                {
                    ConnectedControllersText = "Gamepad support is unavailable: " + (GamepadInputManager.LoadError ?? "unknown error") + " (see the Playnite log).";
                    return;
                }

                var pads = GamepadManager.GetPads();
                if (pads.Count == 0)
                {
                    ConnectedControllersText = "No controller detected. Connect one (USB or Bluetooth) and press any button - it is detected automatically.";
                    return;
                }

                ConnectedControllersText = string.Join("\n", pads.Select(p =>
                {
                    var native = GamepadButtons.ComboToDisplay(GamepadButtons.DefaultShortcut(p.Brand), p.Brand);
                    return $"\u2022 {p.Name}  ({p.Brand})  -  native button: {native}  (tap = screenshot, hold = video)";
                }));
            });
        }

        private void StartGamepadSession()
        {
            if (gamepadAcquired) return;
            if (GamepadManager != null && GamepadManager.IsAvailable)
            {
                GamepadManager.PadsChanged += RefreshConnectedControllers;
                GamepadManager.Acquire();
                gamepadAcquired = true;
            }
            RefreshConnectedControllers();
        }

        private void EndGamepadSession()
        {
            StopGamepadRecording();
            if (!gamepadAcquired) return;
            gamepadAcquired = false;
            GamepadManager.PadsChanged -= RefreshConnectedControllers;
            GamepadManager.Release();
        }

        /// <param name="target">"video" = a combination to HOLD for recording, anything else = screenshot</param>
        public RelayCommand<string> ToggleGamepadRecordingCommand => new RelayCommand<string>(target =>
        {
            bool video = target == "video";
            if (IsRecordingGamepad)
            {
                StopGamepadRecording();
                GamepadStatus = "Recording cancelled.";
                return;
            }

            if (GamepadManager == null || !GamepadManager.IsAvailable)
            {
                GamepadStatus = "Gamepad support is unavailable: " + (GamepadInputManager.LoadError ?? "unknown error") + " (see the Playnite log).";
                return;
            }

            StartGamepadSession();
            if (GamepadManager.GetPads().Count == 0)
            {
                GamepadStatus = "No controller detected. Connect a controller, press any button, then try again.";
                return;
            }

            recordingTargetVideo = video;
            IsRecordingGamepad = true;
            GamepadStatus = $"Listening on all controllers... press the button, or hold the combination, then release. ({RecordTimeoutSeconds}s)";

            recordTimeout?.Dispose();
            recordTimeout = new System.Threading.Timer(_ => RunOnUi(() =>
            {
                if (!IsRecordingGamepad) return;
                StopGamepadRecording();
                GamepadStatus = "Nothing was pressed - recording stopped. Click \"Record new combination\" to try again.";
            }), null, RecordTimeoutSeconds * 1000, System.Threading.Timeout.Infinite);

            GamepadManager.StartRecording(
                info => RunOnUi(() => OnComboRecorded(info)),
                info => RunOnUi(() =>
                {
                    if (!IsRecordingGamepad) return;
                    var text = GamepadButtons.ComboToDisplay(info.Buttons, info.Brand);
                    GamepadStatus = info.Buttons.Length >= GamepadButtons.MaxComboButtons
                        ? $"Detected: {text} on {info.PadName} (maximum of {GamepadButtons.MaxComboButtons} buttons) - release to confirm."
                        : $"Detected: {text} on {info.PadName} - keep holding to add more buttons, or release to confirm.";
                })
            );
        });

        private void OnComboRecorded(RecordingInfo info)
        {
            bool video = recordingTargetVideo;
            StopGamepadRecording();
            if (info?.Buttons == null || info.Buttons.Length == 0) return;
            AddCombo(info.Buttons, info.Brand, info.PadName, video);
        }

        private void AddCombo(int[] buttons, GamepadBrand brand, string padName, bool video = false)
        {
            var combo = GamepadButtons.ComboToString(buttons);
            var display = GamepadButtons.ComboToDisplay(buttons, brand);
            var sorted = buttons.OrderBy(b => b).ToArray();

            var targetList = video ? Settings.GamepadRecordCombos : Settings.GamepadCombos;
            bool useDefaults = video ? Settings.GamepadRecordUseDefaults : Settings.GamepadUseDefaults;
            string what = video ? "recording (hold)" : "screenshot";

            if (useDefaults && GamepadButtons.DefaultShortcut(brand).OrderBy(b => b).SequenceEqual(sorted))
            {
                GamepadStatus = $"{display} is already the native button of this controller for {what} - it works without adding it.";
                return;
            }

            if (targetList.Any(c => GamepadButtons.ParseCombo(c)?.OrderBy(b => b).SequenceEqual(sorted) == true))
            {
                GamepadStatus = $"{display} is already in the {what} list.";
                return;
            }

            targetList.Add(combo);

            var note = string.Empty;
            if (video)
                note = $" Hold it for {Settings.GamepadRecordHoldSeconds:0.#} s to start or stop a recording.";
            if (buttons.Length == 1 && buttons[0] == GamepadButtons.Guide)
                note = " Note: the Xbox/PS/Home button may also open the Game Bar, Steam or the console overlay - if it conflicts, use a combination.";
            else if (buttons.Length == 1 && buttons[0] <= 3)
                note = " Warning: this is a face button the game also uses. A combination such as L3 + R3 is safer.";

            GamepadStatus = string.IsNullOrEmpty(padName)
                ? $"Added: {display}.{note}"
                : $"Added: {display} (recorded on {padName}).{note}";
        }

        public RelayCommand AddManualComboCommand => new RelayCommand(() =>
        {
            var text = ManualCombo?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                GamepadStatus = "Type button names separated by + or , (for example: leftstick+rightstick).";
                return;
            }

            foreach (var part in text.Split(new[] { ',', '+' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (GamepadButtons.Parse(part) < 0)
                {
                    GamepadStatus = $"Unknown button name '{part.Trim()}'. Valid names: a, b, x, y, back, guide, start, leftstick, rightstick, leftshoulder, rightshoulder, dpup, dpdown, dpleft, dpright, misc1, paddle1-4, touchpad, share, xbox.";
                    return;
                }
            }

            var buttons = GamepadButtons.ParseCombo(text);
            if (buttons == null)
            {
                GamepadStatus = $"A combination needs 1 to {GamepadButtons.MaxComboButtons} different buttons.";
                return;
            }

            AddCombo(buttons, GamepadBrand.Generic, null);
            ManualCombo = string.Empty;
        });

        public RelayCommand<string> RemoveGamepadRecordComboCommand => new RelayCommand<string>(combo =>
        {
            if (combo != null)
            {
                Settings.GamepadRecordCombos.Remove(combo);
                GamepadStatus = $"Removed: {GamepadButtons.ComboStringToDisplay(combo)}";
            }
        });

        public RelayCommand<string> RemoveGamepadComboCommand => new RelayCommand<string>(combo =>
        {
            if (combo != null)
            {
                Settings.GamepadCombos.Remove(combo);
                GamepadStatus = $"Removed: {GamepadButtons.ComboStringToDisplay(combo)}";
            }
        });

        private void StopGamepadRecording()
        {
            recordTimeout?.Dispose();
            recordTimeout = null;
            if (!IsRecordingGamepad) return;
            GamepadManager?.StopRecording();
            IsRecordingGamepad = false;
        }

        // ---- Video recording: hotkey ----

        private bool isRecordingVideoHotkey;
        public bool IsRecordingVideoHotkey
        {
            get => isRecordingVideoHotkey;
            set
            {
                isRecordingVideoHotkey = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(VideoRecordButtonText));
            }
        }

        public string VideoRecordButtonText => IsRecordingVideoHotkey ? "Press a key combination..." : "Record Hotkey";
        public string VideoHotkeyDisplayString => Settings?.GetRecordHotkeyDisplayString() ?? "None";

        public void UpdateVideoHotkey(Key key, bool ctrl, bool alt, bool shift)
        {
            Settings.RecordHotkeyKey = key;
            Settings.RecordHotkeyCtrl = ctrl;
            Settings.RecordHotkeyAlt = alt;
            Settings.RecordHotkeyShift = shift;
            OnPropertyChanged(nameof(VideoHotkeyDisplayString));
        }

        // ---- Video recording: FFmpeg, encoders, test ----

        /// <summary>Set by the plugin.</summary>
        public FfmpegManager Ffmpeg { get; set; }
        public RecordingManager Recording { get; set; }

        private string ffmpegStatusText = string.Empty;
        public string FfmpegStatusText { get => ffmpegStatusText; set { ffmpegStatusText = value; OnPropertyChanged(); } }

        private string encoderStatusText = string.Empty;
        public string EncoderStatusText { get => encoderStatusText; set { encoderStatusText = value; OnPropertyChanged(); } }

        private string recordingTestStatus = string.Empty;
        public string RecordingTestStatus { get => recordingTestStatus; set { recordingTestStatus = value; OnPropertyChanged(); } }

        private bool isFfmpegBusy;
        public bool IsFfmpegBusy
        {
            get => isFfmpegBusy;
            set { isFfmpegBusy = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsFfmpegIdle)); }
        }
        public bool IsFfmpegIdle => !isFfmpegBusy;

        public void RefreshFfmpegStatus()
        {
            if (Ffmpeg == null) return;
            var path = Ffmpeg.Find(Settings.FfmpegPath);
            FfmpegStatusText = path != null
                ? "FFmpeg found: " + path
                : "FFmpeg is not installed. Recording needs it (one-time download, about 90 MB), or choose your own ffmpeg.exe below.";
            EncoderStatusText = string.IsNullOrEmpty(Settings.ProbeSummary)
                ? (path != null ? "Encoders not checked yet - click \"Detect encoders\"." : string.Empty)
                : ProbeResult.FromSummary(Settings.ProbeSummary).ToDisplay();
        }

        public RelayCommand DownloadFfmpegCommand => new RelayCommand(async () =>
        {
            if (Ffmpeg == null || IsFfmpegBusy) return;
            IsFfmpegBusy = true;
            try
            {
                await Ffmpeg.DownloadAsync(msg => RunOnUi(() => FfmpegStatusText = msg), System.Threading.CancellationToken.None);
                RunOnUi(RefreshFfmpegStatus);
                await DetectEncodersAsync();
            }
            catch (Exception ex)
            {
                LogManager.GetLogger().Error(ex, "FFmpeg download failed");
                RunOnUi(() => FfmpegStatusText = "Download failed: " + ex.Message);
            }
            finally
            {
                RunOnUi(() => IsFfmpegBusy = false);
            }
        });

        public RelayCommand DetectEncodersCommand => new RelayCommand(async () =>
        {
            if (Ffmpeg == null || IsFfmpegBusy) return;
            IsFfmpegBusy = true;
            try { await DetectEncodersAsync(); }
            finally { RunOnUi(() => IsFfmpegBusy = false); }
        });

        private async System.Threading.Tasks.Task DetectEncodersAsync()
        {
            var path = Ffmpeg.Find(Settings.FfmpegPath);
            if (path == null) { RunOnUi(RefreshFfmpegStatus); return; }

            RunOnUi(() => EncoderStatusText = "Testing encoders on this PC (a few seconds)...");
            var result = await System.Threading.Tasks.Task.Run(() => Ffmpeg.Probe(path));
            RunOnUi(() =>
            {
                if (result.Encoders.Count > 0)
                {
                    Settings.ProbeSummary = result.ToSummary();
                    Settings.ProbeStamp = FfmpegManager.Stamp(path);
                    EncoderStatusText = result.ToDisplay();
                }
                else
                {
                    EncoderStatusText = "Could not test the encoders (see the Playnite log).";
                }
            });
        }

        public RelayCommand RemoveFfmpegCommand => new RelayCommand(() =>
        {
            Ffmpeg?.DeleteBundled();
            Settings.ProbeSummary = string.Empty;
            Settings.ProbeStamp = string.Empty;
            RefreshFfmpegStatus();
        });

        public RelayCommand TestRecordingCommand => new RelayCommand(async () =>
        {
            if (Recording == null) return;
            if (Recording.IsBusyOrRecording)
            {
                RecordingTestStatus = "A recording is already running.";
                return;
            }

            RecordingTestStatus = "Recording 5 seconds of your screen... (play some sound to test the audio)";
            var file = await Recording.RunTestAsync(5);
            RunOnUi(() =>
            {
                RecordingTestStatus = file != null && System.IO.File.Exists(file)
                    ? "Saved: " + file + "  - open it to check picture and sound."
                    : "The test recording failed: " + (Recording.LastError ?? "see recording.log in the extension data folder.");
                if (file != null) RecordingManager.OpenInExplorer(file);
            });
        });

        public RelayCommand OpenRecordingLogCommand => new RelayCommand(() =>
        {
            try
            {
                if (Ffmpeg != null && System.IO.File.Exists(Ffmpeg.LogPath))
                    System.Diagnostics.Process.Start("notepad.exe", "\"" + Ffmpeg.LogPath + "\"");
                else
                    RecordingTestStatus = "No recording log yet.";
            }
            catch { }
        });

        public RelayCommand TestRecordStartFlashCommand => new RelayCommand(() => Feedback?.TestRecordingCue(true));
        public RelayCommand TestRecordStopFlashCommand => new RelayCommand(() => Feedback?.TestRecordingCue(false));

        // ---- Feedback test / misc commands ----

        public RelayCommand TestSoundCommand => new RelayCommand(() =>
        {
            Feedback?.TestSound();
            FeedbackTestStatus = Settings.FeedbackSoundSource == "system"
                ? "Playing the Windows sound (its volume is controlled by Windows)."
                : "Playing the sound.";
        });

        public RelayCommand TestFlashCommand => new RelayCommand(() =>
        {
            Feedback?.TestFlash();
            FeedbackTestStatus = "Flash shown on the monitor with focus.";
        });

        public RelayCommand TestRumbleCommand => new RelayCommand(() =>
        {
            StartGamepadSession();
            int n = Feedback?.TestRumble() ?? 0;
            FeedbackTestStatus = n > 0
                ? $"Rumble sent to {n} controller(s)."
                : "No controller rumbled. Connect a controller that supports vibration (over Bluetooth some pads do not).";
        });

        public RelayCommand ResetFeedbackCommand => new RelayCommand(() =>
        {
            Settings.ResetFeedbackToDefaults();
            FeedbackTestStatus = "Feedback settings reset to the defaults.";
        });

        public RelayCommand OpenScreenshotsFolderCommand => new RelayCommand(() =>
        {
            try
            {
                var folder = PathVariables.Expand(Settings.OutputFolder);
                if (string.IsNullOrWhiteSpace(folder)) return;
                System.IO.Directory.CreateDirectory(folder);
                System.Diagnostics.Process.Start("explorer.exe", $"\"{folder}\"");
            }
            catch (Exception ex)
            {
                LogManager.GetLogger().Error(ex, "Could not open the screenshots folder");
            }
        });

        private static void RunOnUi(Action action)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess()) action();
            else dispatcher.BeginInvoke(action);
        }

        public SharpMemoriesSettingsViewModel(SharpMemories plugin)
        {
            // Injecting your plugin instance is required for Save/Load method because Playnite saves data to a location based on what plugin requested the operation.
            this.plugin = plugin;

            // Load saved settings.
            var savedSettings = plugin.LoadPluginSettings<SharpMemoriesSettings>();

            // LoadPluginSettings returns null if no saved data is available.
            if (savedSettings != null)
            {
                Settings = savedSettings;
            }
            else
            {
                Settings = new SharpMemoriesSettings();
                // Set default monitor folder to Steam screenshot folder if available
                var steamFolder = SteamHelpers.GetSteamScreenshotFolder();
                Settings.MonitorFolder = steamFolder ?? string.Empty;
            }
        }

        public void BeginEdit()
        {
            // Code executed when settings view is opened and user starts editing values.
            editingClone = Serialization.GetClone(Settings);

            // Keeps controllers open while the page is visible: connected-controller list,
            // recording and the rumble test all need it.
            StartGamepadSession();
            RefreshFfmpegStatus();

            // Populate library plugins list from Playnite API
            try
            {
                var plugins = plugin.PlayniteApi.Addons.Plugins.OfType<LibraryPlugin>().ToList();
                LibraryPlugins = plugins
                    .OrderBy(p => p.Name)
                    .Select(p => new LibraryPluginInfo
                    {
                        Id = p.Id,
                        Name = p.Name,
                        IsHotkeyEnabled = Settings.IsHotkeyEnabledForLibrary(p.Id)
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                // Log error and provide empty list as fallback
                LogManager.GetLogger().Error(ex, "Failed to enumerate library plugins");
                LibraryPlugins = new List<LibraryPluginInfo>();
            }
        }

        public void CancelEdit()
        {
            // Code executed when user decides to cancel any changes made since BeginEdit was called.
            // This method should revert any changes made to Option1 and Option2.
            EndGamepadSession();
            Settings = editingClone;
        }

        public void EndEdit()
        {
            // Code executed when user decides to confirm changes made since BeginEdit was called.
            EndGamepadSession();

            // Save the library plugin settings back to the dictionary
            if (LibraryPlugins != null)
            {
                foreach (var libraryPlugin in LibraryPlugins)
                {
                    Settings.SetHotkeyEnabledForLibrary(libraryPlugin.Id, libraryPlugin.IsHotkeyEnabled);
                }
            }

            plugin.SavePluginSettings(Settings);
        }

        public bool VerifySettings(out List<string> errors)
        {
            // Code execute when user decides to confirm changes made since BeginEdit was called.
            // Executed before EndEdit is called and EndEdit is not called if false is returned.
            // List of errors is presented to user if verification fails.
            errors = new List<string>();

            if (Settings.JpegQuality < 1 || Settings.JpegQuality > 100)
                errors.Add("JPEG quality must be between 1 and 100.");
            if (Settings.FeedbackFlashMs < 100 || Settings.FeedbackFlashMs > 2000)
                errors.Add("Flash duration must be between 100 and 2000 ms.");
            if (Settings.FeedbackRumbleMs < 50 || Settings.FeedbackRumbleMs > 2000)
                errors.Add("Rumble duration must be between 50 and 2000 ms.");
            if (Settings.FeedbackSoundVolume < 0 || Settings.FeedbackSoundVolume > 100)
                errors.Add("Sound volume must be between 0 and 100.");
            if (Settings.IsSoundCustom)
            {
                if (string.IsNullOrWhiteSpace(Settings.FeedbackSoundPath))
                    errors.Add("Choose a sound file, or switch the sound source to Built-in / Windows.");
                else if (!System.IO.File.Exists(PathVariables.Expand(Settings.FeedbackSoundPath)))
                    errors.Add("The custom screenshot sound file does not exist.");
            }
            if (Settings.GamepadRecordHoldSeconds < 0.5 || Settings.GamepadRecordHoldSeconds > 10)
                errors.Add("The hold time to start a recording must be between 0.5 and 10 seconds.");
            if (Settings.RecordFps < 10 || Settings.RecordFps > 144)
                errors.Add("Recording frame rate must be between 10 and 144.");
            if (Settings.RecordAudioKbps < 64 || Settings.RecordAudioKbps > 512)
                errors.Add("Audio bitrate must be between 64 and 512 kbps.");
            if (Settings.RecordBitrateKbps != 0 && (Settings.RecordBitrateKbps < 1500 || Settings.RecordBitrateKbps > 150000))
                errors.Add("Custom video bitrate must be 0 (automatic) or between 1500 and 150000 kbps.");
            if (Settings.RecordAudioOffsetMs < -2000 || Settings.RecordAudioOffsetMs > 2000)
                errors.Add("Audio offset must be between -2000 and 2000 ms.");
            if (Settings.RecordMaxMinutes < 0) errors.Add("Maximum recording length cannot be negative.");
            if (Settings.RecordMinFreeMb < 0) errors.Add("Minimum free disk space cannot be negative.");
            foreach (var c in new[] { Settings.RecordFlashStartColor, Settings.RecordFlashStopColor })
            {
                try { System.Windows.Media.ColorConverter.ConvertFromString(c); }
                catch { errors.Add("A recording flash colour is not valid. Use a value like #FF2D2D."); break; }
            }
            try
            {
                System.Windows.Media.ColorConverter.ConvertFromString(Settings.FeedbackFlashColor);
            }
            catch
            {
                errors.Add("Flash colour is not valid. Use a value like #FFFFFF.");
            }

            return errors.Count == 0;
        }

        // Update hotkey settings and refresh the display
        public void UpdateHotkey(Key key, bool ctrl, bool alt, bool shift)
        {
            Settings.HotkeyKey = key;
            Settings.HotkeyCtrl = ctrl;
            Settings.HotkeyAlt = alt;
            Settings.HotkeyShift = shift;
            OnPropertyChanged(nameof(HotkeyDisplayString));
        }
    }
}