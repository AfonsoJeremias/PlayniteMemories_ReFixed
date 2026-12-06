using Playnite.SDK;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;

namespace SharpMemories
{
    /// <summary>
    /// Confirms a successful on-demand screenshot: sound, a brief screen flash and
    /// controller rumble. Each part can be toggled in the settings.
    /// </summary>
    public class FeedbackManager : IDisposable
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private readonly SharpMemoriesSettingsViewModel settings;
        private readonly GamepadInputManager gamepad;

        public FeedbackManager(SharpMemoriesSettingsViewModel settings, GamepadInputManager gamepad)
        {
            this.settings = settings;
            this.gamepad = gamepad;
        }

        /// <param name="padId">Controller that triggered the capture (rumble target), or null for keyboard.</param>
        /// <param name="processId">Game process, used to flash on the monitor the game is on.</param>
        public void Notify(uint? padId, int processId)
        {
            try
            {
                var s = settings?.Settings;
                if (s == null) return;

                if (s.FeedbackSound) PlaySound(PathVariables.Expand(s.FeedbackSoundPath));
                if (s.FeedbackRumble && padId.HasValue) gamepad?.Rumble(padId.Value, 0x5000, 0x9000, 220);
                if (s.FeedbackFlash) Flash(processId, Math.Max(100, Math.Min(2000, s.FeedbackFlashMs)));
            }
            catch (Exception e)
            {
                logger.Error(e, "Error giving screenshot feedback");
            }
        }

        private System.Media.SoundPlayer cachedPlayer;
        private string cachedPlayerPath;

        private void PlaySound(string customPath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
                {
                    // SoundPlayer supports .wav only; loaded once so repeated shots have no disk/decoder delay
                    if (cachedPlayer == null || cachedPlayerPath != customPath)
                    {
                        cachedPlayer = new System.Media.SoundPlayer(customPath);
                        cachedPlayer.Load();
                        cachedPlayerPath = customPath;
                    }
                    cachedPlayer.Play();
                }
                else
                {
                    System.Media.SystemSounds.Asterisk.Play();
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Error playing screenshot sound");
            }
        }

        private void Flash(int processId, int durationMs)
        {
            try
            {
                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher == null) return;

                var bounds = GetTargetScreenBounds(processId);
                dispatcher.BeginInvoke(new Action(() =>
                {
                    // An exception escaping a dispatcher callback would crash Playnite
                    try { ShowFlashWindow(bounds, durationMs); }
                    catch (Exception ex) { logger.Error(ex, "Error showing screenshot flash window"); }
                }));
            }
            catch (Exception e)
            {
                logger.Error(e, "Error showing screenshot flash");
            }
        }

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

        // One reusable overlay: creating a WPF window per shot is slow and stalls the UI on rapid presses.
        private Window flashWindow;
        private int flashVersion;

        private void CreateFlashWindow()
        {
            var border = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(255, 255, 255)),
                BorderThickness = new Thickness(10),
                Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)),
                IsHitTestVisible = false
            };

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
                Content = border
            };

            var hwnd = new WindowInteropHelper(win).EnsureHandle();

            // GWL_EXSTYLE is a 32-bit value: GetWindowLong/SetWindowLong work in 32 and 64-bit
            // processes (the *Ptr variants do not exist in 32-bit user32.dll).
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            ex |= WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED;
            SetWindowLong(hwnd, GWL_EXSTYLE, ex);

            // Keep the flash out of screenshots (Windows 10 2004+), so the next rapid shot is clean.
            try { SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE); } catch { }

            flashWindow = win;
        }

        private void ShowFlashWindow(System.Drawing.Rectangle bounds, int durationMs)
        {
            if (flashWindow == null) CreateFlashWindow();
            var win = flashWindow;
            var hwnd = new WindowInteropHelper(win).Handle;

            if (!win.IsVisible) win.Show();
            // Position in raw pixels so it is correct regardless of DPI scaling.
            SetWindowPos(hwnd, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW);

            int version = ++flashVersion;
            win.Opacity = 1;
            var anim = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            anim.Completed += (s, e) =>
            {
                // A newer flash may have restarted the animation
                if (version == flashVersion)
                {
                    try { win.Hide(); } catch { }
                }
            };
            win.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        public void Dispose()
        {
            try
            {
                var dispatcher = Application.Current?.Dispatcher;
                var win = flashWindow;
                flashWindow = null;
                if (win != null && dispatcher != null)
                {
                    dispatcher.BeginInvoke(new Action(() => { try { win.Close(); } catch { } }));
                }
                cachedPlayer?.Dispose();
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
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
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

        #endregion
    }
}
