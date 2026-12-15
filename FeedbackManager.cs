using Playnite.SDK;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SharpMemories
{
    /// <summary>
    /// Confirms an on-demand screenshot: sound (with volume), screen flash (colour, intensity,
    /// style, duration) and controller rumble (strength, duration). Everything is optional.
    /// </summary>
    public class FeedbackManager : IDisposable, IRecordingFeedback
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private readonly SharpMemoriesSettingsViewModel settings;
        private readonly GamepadInputManager gamepad;

        public FeedbackManager(SharpMemoriesSettingsViewModel settings, GamepadInputManager gamepad)
        {
            this.settings = settings;
            this.gamepad = gamepad;
        }

        private static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(max, v));

        #region Public API

        /// <summary>Called by the capture worker right before grabbing pixels.</summary>
        public void PrepareForCapture()
        {
            // Normally the flash window is excluded from captures by Windows. If that is not
            // supported (older Windows 10), hide it for the instant of the grab.
            if (flashShown && !affinityOk && flashHwnd != IntPtr.Zero)
            {
                try
                {
                    ShowWindowAsync(flashHwnd, SW_HIDE);
                    flashShown = false;
                    Thread.Sleep(25); // let DWM drop the overlay from the composed frame
                }
                catch { }
            }
        }

        /// <param name="padId">Controller that triggered the capture (rumble target), or null for keyboard.</param>
        /// <param name="processId">Game process, used to flash on the monitor the game is on.</param>
        public void Notify(uint? padId, int processId)
        {
            NotifyCore(padId, processId, null);
        }

        /// <summary>Recording cue: start flash colour (default red) or stop flash colour (default green).</summary>
        public void NotifyRecording(bool started, uint? padId, int processId)
        {
            var s = settings?.Settings;
            if (s == null) return;
            NotifyCore(padId, processId, started ? s.RecordFlashStartColor : s.RecordFlashStopColor);
        }

        public void TestRecordingCue(bool started)
        {
            var s = settings?.Settings;
            if (s == null) return;
            Safe(() => Flash(s, ScreenCapture.GetForegroundMonitorBounds(), started ? s.RecordFlashStartColor : s.RecordFlashStopColor));
        }

        /// <summary>true when Windows keeps the flash window out of screen captures (Windows 10 2004+).</summary>
        public bool FlashExcludedFromCapture => flashWindow != null && affinityOk;

        public int StartFlashGuardMs
        {
            get
            {
                var s = settings?.Settings;
                if (s == null || !s.FeedbackEnabled || !s.FeedbackFlash || FlashExcludedFromCapture) return 0;
                return Clamp(s.FeedbackFlashMs, 100, 2000) + 150;
            }
        }

        public bool StopFeedbackAfterFinalize
        {
            get
            {
                var s = settings?.Settings;
                return s != null && s.FeedbackEnabled && s.FeedbackFlash && !FlashExcludedFromCapture;
            }
        }

        /// <summary>Creates the (hidden) flash window ahead of time so its capture exclusion is known.</summary>
        public void Warmup()
        {
            try
            {
                var dispatcher = Application.Current?.Dispatcher;
                dispatcher?.BeginInvoke(new Action(() =>
                {
                    try { if (flashWindow == null) CreateFlashWindow(); }
                    catch (Exception e) { logger.Error(e, "Could not prepare the flash window"); }
                }), DispatcherPriority.Background);
            }
            catch { }
        }

        private void NotifyCore(uint? padId, int processId, string flashColorOverride)
        {
            try
            {
                var s = settings?.Settings;
                if (s == null || !s.FeedbackEnabled) return;

                if (s.FeedbackSound) Safe(() => PlaySound(s));
                if (s.FeedbackRumble && padId.HasValue) Safe(() => Rumble(padId.Value, s));
                if (s.FeedbackFlash) Safe(() => Flash(s, GetTargetScreenBounds(processId), flashColorOverride));
            }
            catch (Exception e)
            {
                logger.Error(e, "Error giving screenshot feedback");
            }
        }

        // Test buttons in the settings page: ignore the on/off toggles, use the current values.
        public void TestSound() => Safe(() => PlaySound(settings.Settings));
        public void TestFlash() => Safe(() => Flash(settings.Settings, ScreenCapture.GetForegroundMonitorBounds(), null));

        /// <returns>Number of controllers that rumbled.</returns>
        public int TestRumble()
        {
            try
            {
                var s = settings.Settings;
                ushort amp = Amplitude(s.FeedbackRumbleStrength);
                return gamepad?.RumbleAll(amp, amp, (uint)Clamp(s.FeedbackRumbleMs, 50, 2000)) ?? 0;
            }
            catch { return 0; }
        }

        private static void Safe(Action a)
        {
            try { a(); }
            catch (Exception e) { logger.Error(e, "Feedback error"); }
        }

        #endregion

        #region Rumble

        private static ushort Amplitude(int strengthPercent) =>
            (ushort)(Clamp(strengthPercent, 0, 100) * 65535 / 100);

        private void Rumble(uint padId, SharpMemoriesSettings s)
        {
            if (s.FeedbackRumbleStrength <= 0) return;
            ushort amp = Amplitude(s.FeedbackRumbleStrength);
            gamepad?.Rumble(padId, amp, amp, (uint)Clamp(s.FeedbackRumbleMs, 50, 2000));
        }

        #endregion

        #region Sound

        private System.Media.SoundPlayer cachedPlayer;
        private string cachedKey;
        private MediaPlayer mediaPlayer;

        private void PlaySound(SharpMemoriesSettings s)
        {
            var source = (s.FeedbackSoundSource ?? "builtin").Trim().ToLowerInvariant();
            int volume = Clamp(s.FeedbackSoundVolume, 0, 100);

            if (source == "system")
            {
                System.Media.SystemSounds.Asterisk.Play(); // Windows decides the volume
                return;
            }
            if (volume == 0) return;

            if (source == "custom")
            {
                var path = PathVariables.Expand(s.FeedbackSoundPath);
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    PlayCustom(path, volume);
                    return;
                }
                logger.Warn($"Custom screenshot sound not found: '{path}'. Using the built-in sound.");
            }

            PlayCached("builtin|" + volume, () => SoundBuilder.BuildShutter(volume));
        }

        private void PlayCustom(string path, int volume)
        {
            // Key includes the file's timestamp so editing the file is picked up
            var key = "file|" + path + "|" + volume + "|" + File.GetLastWriteTimeUtc(path).Ticks;
            if (key == cachedKey && cachedPlayer != null)
            {
                cachedPlayer.Play();
                return;
            }

            byte[] scaled = null;
            if (path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) &&
                SoundBuilder.TryScaleWav(File.ReadAllBytes(path), volume, out scaled))
            {
                PlayCached(key, () => scaled);
                return;
            }

            // mp3 / wma / non-16-bit wav: MediaPlayer supports volume and more formats
            var dispatcher = Application.Current?.Dispatcher;
            dispatcher?.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (mediaPlayer == null) mediaPlayer = new MediaPlayer();
                    mediaPlayer.Stop();
                    mediaPlayer.Open(new Uri(path));
                    mediaPlayer.Volume = volume / 100.0;
                    mediaPlayer.Play();
                }
                catch (Exception e) { logger.Error(e, "Error playing custom sound"); }
            }), DispatcherPriority.Send);
        }

        private void PlayCached(string key, Func<byte[]> build)
        {
            if (key != cachedKey || cachedPlayer == null)
            {
                var old = cachedPlayer;
                var player = new System.Media.SoundPlayer(new MemoryStream(build()));
                player.Load();
                cachedPlayer = player;
                cachedKey = key;
                old?.Dispose();
            }
            cachedPlayer.Play(); // asynchronous; a new shot restarts the sound
        }

        #endregion

        #region Flash

        private Window flashWindow;
        private Border flashBorder;
        private IntPtr flashHwnd = IntPtr.Zero;
        private volatile bool flashShown;
        private volatile bool affinityOk;
        private int flashVersion;
        private DispatcherTimer idleTimer;

        private static System.Drawing.Rectangle GetTargetScreenBounds(int processId)
        {
            try
            {
                if (processId > 0)
                {
                    using (var proc = Process.GetProcessById(processId))
                    {
                        var h = proc.MainWindowHandle;
                        if (h != IntPtr.Zero)
                            return System.Windows.Forms.Screen.FromHandle(h).Bounds;
                    }
                }
            }
            catch { }
            return ScreenCapture.GetForegroundMonitorBounds();
        }

        private void Flash(SharpMemoriesSettings s, System.Drawing.Rectangle bounds, string colorOverride)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return;

            // Snapshot the values now; the UI thread applies them
            string colorText = colorOverride ?? s.FeedbackFlashColor;
            string style = (s.FeedbackFlashStyle ?? "both").ToLowerInvariant();
            double peak = Clamp(s.FeedbackFlashIntensity, 5, 100) / 100.0;
            int durationMs = Clamp(s.FeedbackFlashMs, 100, 2000);

            // Send priority: don't wait behind other UI work, so rapid shots still flash
            dispatcher.BeginInvoke(new Action(() =>
            {
                try { ShowFlashWindow(bounds, colorText, style, peak, durationMs); }
                catch (Exception ex) { logger.Error(ex, "Error showing screenshot flash window"); }
            }), DispatcherPriority.Send);
        }

        private static Color ParseColor(string text)
        {
            try { return (Color)ColorConverter.ConvertFromString(text); }
            catch { return Colors.White; }
        }

        private void CreateFlashWindow()
        {
            flashBorder = new Border { IsHitTestVisible = false };

            var win = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
                ResizeMode = ResizeMode.NoResize,
                Focusable = false,
                Opacity = 0,
                Width = 10,
                Height = 10,
                Content = flashBorder
            };

            flashHwnd = new WindowInteropHelper(win).EnsureHandle();

            // GWL_EXSTYLE is a 32-bit value: GetWindowLong/SetWindowLong work in 32 and 64-bit
            // processes (the *Ptr variants do not exist in 32-bit user32.dll).
            int ex = GetWindowLong(flashHwnd, GWL_EXSTYLE);
            ex |= WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED;
            SetWindowLong(flashHwnd, GWL_EXSTYLE, ex);

            // Keep the flash out of screenshots (Windows 10 2004+)
            try { affinityOk = SetWindowDisplayAffinity(flashHwnd, WDA_EXCLUDEFROMCAPTURE); }
            catch { affinityOk = false; }
            logger.Debug($"Flash window created (excluded from capture: {affinityOk})");

            flashWindow = win;
            win.Show();

            // Keep it hidden until a flash is needed: a window parked over a fullscreen game is not free
            SetWindowPos(flashHwnd, IntPtr.Zero, 0, 0, 0, 0,
                SWP_HIDEWINDOW | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            flashShown = false;
        }

        private void ShowFlashWindow(System.Drawing.Rectangle bounds, string colorText, string style, double peak, int durationMs)
        {
            if (flashWindow == null) CreateFlashWindow();
            var win = flashWindow;

            var color = ParseColor(colorText);
            bool border = style == "border" || style == "both";
            bool fill = style == "fill" || style == "both";
            flashBorder.BorderBrush = border ? new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B)) : Brushes.Transparent;
            flashBorder.BorderThickness = new Thickness(border ? 12 : 0);
            byte fillAlpha = (byte)(style == "fill" ? 150 : 55);
            flashBorder.Background = fill ? new SolidColorBrush(Color.FromArgb(fillAlpha, color.R, color.G, color.B)) : Brushes.Transparent;

            // (Re)position in raw pixels (DPI independent) and (re)assert topmost + visible.
            // Native show/hide only: WPF's own Show/Hide cycle was unreliable for rapid shots.
            SetWindowPos(flashHwnd, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW);
            flashShown = true;

            int version = ++flashVersion;
            win.BeginAnimation(UIElement.OpacityProperty, null); // clear a held value from the previous flash
            win.Opacity = peak;

            var anim = new DoubleAnimation(peak, 0.0, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            win.BeginAnimation(UIElement.OpacityProperty, anim);

            // Hide shortly after the last flash: a window parked over a fullscreen game can cost
            // performance (it forces composition), so it should not stay around.
            if (idleTimer == null)
            {
                idleTimer = new DispatcherTimer();
                idleTimer.Tick += (s, e) =>
                {
                    idleTimer.Stop();
                    try
                    {
                        SetWindowPos(flashHwnd, IntPtr.Zero, 0, 0, 0, 0,
                            SWP_HIDEWINDOW | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                        flashShown = false;
                    }
                    catch { }
                };
            }
            idleTimer.Stop();
            idleTimer.Interval = TimeSpan.FromMilliseconds(durationMs + 600);
            idleTimer.Start();
        }

        #endregion

        public void Dispose()
        {
            try
            {
                cachedPlayer?.Dispose();
                var dispatcher = Application.Current?.Dispatcher;
                var win = flashWindow;
                var mp = mediaPlayer;
                flashWindow = null;
                if (dispatcher != null)
                {
                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        try { idleTimer?.Stop(); } catch { }
                        try { mp?.Close(); } catch { }
                        try { win?.Close(); } catch { }
                    }));
                }
            }
            catch { }
        }

        #region Win32

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_HIDEWINDOW = 0x0080;
        private const int SW_HIDE = 0;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        #endregion
    }
}
