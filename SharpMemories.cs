using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Plugins;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace SharpMemories
{
    public class SharpMemories : GenericPlugin
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private SharpMemoriesSettingsViewModel settings { get; set; }

        // Manager classes
        private ScreenshotCaptureManager screenshotCapture;
        private FolderMonitorManager folderMonitor;
        private KeyboardHookManager keyboardHook;
        private GamepadInputManager gamepadInput;
        private FeedbackManager feedback;
        private FfmpegManager ffmpeg;
        private RecordingManager recording;
        private bool gamepadAcquired;

        public override Guid Id { get; } = Guid.Parse("f6e5e286-47b0-4fa9-bc5d-2c17587d215d");

        public SharpMemories(IPlayniteAPI api) : base(api)
        {
            PathVariables.Api = api;
            logger.Info("SharpMemories plugin initialized");
            settings = new SharpMemoriesSettingsViewModel(this);
            screenshotCapture = new ScreenshotCaptureManager(settings);
            folderMonitor = new FolderMonitorManager(settings);
            keyboardHook = new KeyboardHookManager();

            gamepadInput = new GamepadInputManager
            {
                ComboProvider = brand => settings.Settings.GetGamepadCombos(brand),
                TriggerOnPress = () => settings.Settings.GamepadTriggerOnPress
            };
            settings.GamepadManager = gamepadInput;
            feedback = new FeedbackManager(settings, gamepadInput);
            screenshotCapture.Feedback = feedback;
            settings.Feedback = feedback;

            // Video recording (FFmpeg runs in a separate helper process, never inside Playnite)
            Action<Action> onUi = a =>
            {
                var d = System.Windows.Application.Current?.Dispatcher;
                if (d == null || d.CheckAccess()) a();
                else d.BeginInvoke(a);
            };
            ffmpeg = new FfmpegManager(GetPluginUserDataPath());
            recording = new RecordingManager(api, settings, ffmpeg, onUi) { Feedback = feedback };
            settings.Ffmpeg = ffmpeg;
            settings.Recording = recording;

            screenshotCapture.Api = api;
            screenshotCapture.RunOnUi = onUi;
            screenshotCapture.IsRecording = () => recording.IsBusyOrRecording;
            SessionState.Initialize();

            gamepadInput.RecordComboProvider = brand => settings.Settings.GetGamepadRecordCombos(brand);
            gamepadInput.RecordHoldMs = () => (int)(settings.Settings.GamepadRecordHoldSeconds * 1000);

            Properties = new GenericPluginProperties
            {
                HasSettings = true
            };
        }

        private bool ShouldEnableHotkeyForGame(Playnite.SDK.Models.Game game)
        {
            if (!settings?.Settings?.EnableHotkey ?? true)
            {
                return false;
            }

            var pluginId = game?.PluginId ?? Guid.Empty;

            // Use the helper method to check if hotkey is enabled for this library
            // Defaults to true if the library is not in the dictionary
            return settings.Settings.IsHotkeyEnabledForLibrary(pluginId);
        }

        private bool ShouldEnableRecordHotkeyForGame(Playnite.SDK.Models.Game game)
        {
            if (settings?.Settings == null || !settings.Settings.EnableRecording || !settings.Settings.EnableRecordHotkey)
            {
                return false;
            }

            return settings.Settings.IsHotkeyEnabledForLibrary(game?.PluginId ?? Guid.Empty);
        }

        private bool ShouldEnableGamepadForGame(Playnite.SDK.Models.Game game)
        {
            if (!settings?.Settings?.EnableGamepad ?? true)
            {
                return false;
            }

            // Same per-library switch as the keyboard hotkey (Steam is off by default
            // because Steam has its own screenshot handling).
            return settings.Settings.IsHotkeyEnabledForLibrary(game?.PluginId ?? Guid.Empty);
        }

        public override void OnGameInstalled(OnGameInstalledEventArgs args)
        {
            // Add code to be executed when game is finished installing.
        }

        public override void OnGameStarted(OnGameStartedEventArgs args)
        {
            try
            {
                var gameName = args?.Game?.Name ?? "Unknown";
                logger.Info($"OnGameStarted event received for game: {gameName}");

                if (settings?.Settings == null)
                {
                    logger.Info("Settings are null, skipping");
                    return;
                }

                var pid = 0;
                try
                {
                    pid = args?.StartedProcessId ?? 0;
                }
                catch { pid = 0; }

                var title = args?.Game?.Name ?? "unknown";
                PathVariables.CurrentGame = args?.Game;

                // "Enabled" only controls the automatic (timed) screenshots and the folder monitor;
                // the on-demand keyboard hotkey and gamepad shortcut work independently of it.
                if (settings.Settings.Enabled)
                {
                    if (settings.Settings.OutputFolder != null)
                    {
                        logger.Info($"Starting capture loop for '{title}' (pid={pid})");
                        screenshotCapture.StartCaptureForProcess(pid, title);
                    }
                    else
                    {
                        logger.Warn("Output folder is not configured, skipping screenshot capture");
                    }

                    // Start monitoring the monitor folder if enabled
                    if (settings.Settings.EnableMonitoring && !string.IsNullOrWhiteSpace(settings.Settings.MonitorFolder))
                    {
                        folderMonitor.StartMonitoring(gameName);
                    }
                }
                else
                {
                    logger.Info("Automatic screenshots are disabled; on-demand shortcuts remain available");
                }

                // Register keyboard hotkey if enabled for this game's library
                // The flash window is created ahead of time so its capture exclusion is known
                feedback.Warmup();

                // Probe the encoders in the background the first time (never blocks the game start)
                if (settings.Settings.EnableRecording && string.IsNullOrEmpty(settings.Settings.ProbeSummary))
                {
                    var ffPath = ffmpeg.Find(settings.Settings.FfmpegPath);
                    if (ffPath != null && System.IO.File.Exists(ffmpeg.RecorderExe))
                    {
                        Task.Run(() =>
                        {
                            try
                            {
                                var probe = ffmpeg.Probe(ffPath);
                                if (probe.Encoders.Count > 0)
                                {
                                    settings.Settings.ProbeSummary = probe.ToSummary();
                                    settings.Settings.ProbeStamp = FfmpegManager.Stamp(ffPath);
                                }
                            }
                            catch (Exception ex) { logger.Error(ex, "Encoder probe failed"); }
                        });
                    }
                }

                if (ShouldEnableHotkeyForGame(args?.Game))
                {
                    logger.Info($"Registering hotkey for '{title}'");

                    keyboardHook.RegisterHotkey(
                        "screenshot",
                        settings.Settings.HotkeyKey,
                        settings.Settings.HotkeyCtrl,
                        settings.Settings.HotkeyAlt,
                        settings.Settings.HotkeyShift,
                        settings.Settings.HotkeySuppressKey,
                        // Only enqueues the request: returns instantly, never blocks the keyboard hook
                        () => screenshotCapture.CaptureOnDemand(pid, title)
                    );
                }

                // Dedicated recording hotkey (toggle). Enqueues work and returns at once.
                if (ShouldEnableRecordHotkeyForGame(args?.Game))
                {
                    logger.Info($"Registering recording hotkey for '{title}'");

                    keyboardHook.RegisterHotkey(
                        "record",
                        settings.Settings.RecordHotkeyKey,
                        settings.Settings.RecordHotkeyCtrl,
                        settings.Settings.RecordHotkeyAlt,
                        settings.Settings.RecordHotkeyShift,
                        settings.Settings.RecordHotkeySuppressKey,
                        () => ThreadPool.QueueUserWorkItem(_ => recording.Toggle(pid, title, null))
                    );
                }

                // Start listening to controllers (Share / Create / Capture button or custom combos)
                if (ShouldEnableGamepadForGame(args?.Game) && gamepadInput.IsAvailable)
                {
                    logger.Info($"Starting gamepad shortcut listener for '{title}'");
                    gamepadInput.TriggerCallback = trigger =>
                    {
                        screenshotCapture.CaptureOnDemand(pid, title, trigger.PadId);
                    };
                    gamepadInput.RecordTriggerCallback = trigger =>
                    {
                        ThreadPool.QueueUserWorkItem(_ => recording.Toggle(pid, title, trigger.PadId));
                    };
                    if (!gamepadAcquired)
                    {
                        gamepadInput.Acquire();
                        gamepadAcquired = true;
                    }
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Error in OnGameStarted");
            }
        }


        public override void OnGameStarting(OnGameStartingEventArgs args)
        {
            // Add code to be executed when game is preparing to be started.
        }

        public override void OnGameStopped(OnGameStoppedEventArgs args)
        {
            var gameName = args?.Game?.Name ?? "Unknown";
            logger.Info($"OnGameStopped event received for game: {gameName}");

            try
            {
                screenshotCapture.StopCapture();
            }
            catch (Exception e)
            {
                logger.Error(e, "Error stopping capture loop in OnGameStopped");
            }

            try
            {
                folderMonitor.StopMonitoring();
            }
            catch (Exception e)
            {
                logger.Error(e, "Error stopping folder monitor in OnGameStopped");
            }

            try
            {
                keyboardHook.UnregisterHotkey();
            }
            catch (Exception e)
            {
                logger.Error(e, "Error unregistering hotkey in OnGameStopped");
            }

            try
            {
                StopGamepadListener();
            }
            catch (Exception e)
            {
                logger.Error(e, "Error stopping gamepad listener in OnGameStopped");
            }

            // Close and finalize a running recording without blocking Playnite
            try
            {
                if (recording != null && recording.IsBusyOrRecording)
                {
                    Task.Run(() => recording.StopAndWait(25000));
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Error stopping the recording in OnGameStopped");
            }
        }

        public override void OnGameUninstalled(OnGameUninstalledEventArgs args)
        {
            // Add code to be executed when game is uninstalled.
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            //logger.Info("Playnite application started");
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            logger.Info("Playnite application stopping, cleaning up resources");
            // Ensure capture loop is stopped when Playnite exits.
            try
            {
                screenshotCapture.StopCapture();
                recording?.Dispose();
                keyboardHook?.Dispose();
                gamepadInput?.Dispose();
                screenshotCapture.Dispose();
                feedback?.Dispose();
                logger.Info("Cleanup completed successfully");
            }
            catch (Exception e)
            {
                logger.Error(e, "Error in OnApplicationStopped");
            }
        }

        private void StopGamepadListener()
        {
            gamepadInput.TriggerCallback = null;
            gamepadInput.RecordTriggerCallback = null;
            if (gamepadAcquired)
            {
                gamepadAcquired = false;
                gamepadInput.Release();
            }
        }

        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args)
        {
            // Add code to be executed when library is updated.
        }

        public override ISettings GetSettings(bool firstRunSettings)
        {
            return settings;
        }

        public override UserControl GetSettingsView(bool firstRunSettings)
        {
            return new SharpMemoriesSettingsView();
        }
    }
}