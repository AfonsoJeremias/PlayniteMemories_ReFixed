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
        private bool feedbackSound = true;
        private string feedbackSoundPath = string.Empty;
        private bool feedbackFlash = true;
        private int feedbackFlashMs = 350;
        private bool feedbackRumble = true;

        // Image output
        private string imageFormat = "png";
        private int jpegQuality = 85;
        private bool captureCursor = false;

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
        public bool FeedbackSound { get => feedbackSound; set => SetValue(ref feedbackSound, value); }
        public string FeedbackSoundPath { get => feedbackSoundPath; set => SetValue(ref feedbackSoundPath, value); }
        public bool FeedbackFlash { get => feedbackFlash; set => SetValue(ref feedbackFlash, value); }
        public int FeedbackFlashMs { get => feedbackFlashMs; set => SetValue(ref feedbackFlashMs, value); }
        public bool FeedbackRumble { get => feedbackRumble; set => SetValue(ref feedbackRumble, value); }

        // Image output properties
        public string ImageFormat { get => imageFormat; set { SetValue(ref imageFormat, value); OnPropertyChanged(nameof(IsJpeg)); } }
        public int JpegQuality { get => jpegQuality; set => SetValue(ref jpegQuality, value); }
        public bool CaptureCursor { get => captureCursor; set => SetValue(ref captureCursor, value); }

        [Playnite.SDK.Data.DontSerialize]
        public bool IsJpeg => string.Equals(imageFormat, "jpg", StringComparison.OrdinalIgnoreCase)
                           || string.Equals(imageFormat, "jpeg", StringComparison.OrdinalIgnoreCase);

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

        /// <summary>Set by the plugin so the settings page can record controller combinations.</summary>
        public GamepadInputManager GamepadManager { get; set; }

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

        private string gamepadStatus = string.Empty;
        public string GamepadStatus
        {
            get => gamepadStatus;
            set { gamepadStatus = value; OnPropertyChanged(); }
        }

        public string GamepadDefaultsDescription =>
            "Xbox: Share button  |  PlayStation: Create / Share button  |  Switch Pro: Capture button";

        public RelayCommand ToggleGamepadRecordingCommand => new RelayCommand(() =>
        {
            if (IsRecordingGamepad)
            {
                StopGamepadRecording();
                GamepadStatus = string.Empty;
                return;
            }

            if (GamepadManager == null || !GamepadManager.IsAvailable)
            {
                GamepadStatus = "Gamepad support is unavailable: " + (Sdl3.LoadError ?? "unknown error") + " (see the Playnite log)";
                return;
            }

            IsRecordingGamepad = true;
            GamepadStatus = "Press the button(s) on your controller, then release them...";
            GamepadManager.Acquire();
            GamepadManager.StartRecording(
                buttons => RunOnUi(() =>
                {
                    var combo = GamepadButtons.ComboToString(buttons);
                    if (Settings.GamepadCombos.Contains(combo))
                        GamepadStatus = $"'{GamepadButtons.ComboToDisplay(buttons)}' is already in the list.";
                    else
                    {
                        Settings.GamepadCombos.Add(combo);
                        GamepadStatus = $"Added: {GamepadButtons.ComboToDisplay(buttons)}";
                    }
                    StopGamepadRecording();
                }),
                buttons => RunOnUi(() =>
                    GamepadStatus = $"Detected: {GamepadButtons.ComboToDisplay(buttons)} (release to confirm)")
            );
        });

        public RelayCommand<string> RemoveGamepadComboCommand => new RelayCommand<string>(combo =>
        {
            if (combo != null) Settings.GamepadCombos.Remove(combo);
        });

        private void StopGamepadRecording()
        {
            if (!IsRecordingGamepad) return;
            GamepadManager?.StopRecording();
            GamepadManager?.Release();
            IsRecordingGamepad = false;
        }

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
            StopGamepadRecording();
            Settings = editingClone;
        }

        public void EndEdit()
        {
            // Code executed when user decides to confirm changes made since BeginEdit was called.
            StopGamepadRecording();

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
            if (!string.IsNullOrWhiteSpace(Settings.FeedbackSoundPath) && !System.IO.File.Exists(PathVariables.Expand(Settings.FeedbackSoundPath)))
                errors.Add("The custom screenshot sound file does not exist.");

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