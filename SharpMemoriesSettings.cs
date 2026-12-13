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
            }
        }

        public string GamepadRecordButtonText => IsRecordingGamepad ? "Cancel" : "Record new combination";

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
                    return $"\u2022 {p.Name}  ({p.Brand})  -  native screenshot button: {native}";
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

        public RelayCommand ToggleGamepadRecordingCommand => new RelayCommand(() =>
        {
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
            StopGamepadRecording();
            if (info?.Buttons == null || info.Buttons.Length == 0) return;
            AddCombo(info.Buttons, info.Brand, info.PadName);
        }

        private void AddCombo(int[] buttons, GamepadBrand brand, string padName)
        {
            var combo = GamepadButtons.ComboToString(buttons);
            var display = GamepadButtons.ComboToDisplay(buttons, brand);
            var sorted = buttons.OrderBy(b => b).ToArray();

            if (Settings.GamepadUseDefaults && GamepadButtons.DefaultShortcut(brand).OrderBy(b => b).SequenceEqual(sorted))
            {
                GamepadStatus = $"{display} is already the native screenshot button of this controller - it works without adding it.";
                return;
            }

            if (Settings.GamepadCombos.Any(c => GamepadButtons.ParseCombo(c)?.OrderBy(b => b).SequenceEqual(sorted) == true))
            {
                GamepadStatus = $"{display} is already in the list.";
                return;
            }

            Settings.GamepadCombos.Add(combo);

            var note = string.Empty;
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