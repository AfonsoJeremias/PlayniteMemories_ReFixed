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
    public class FeedbackManager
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
            var s = settings?.Settings;
            if (s == null) return;

            if (s.FeedbackSound) PlaySound(s.FeedbackSoundPath);
            if (s.FeedbackRumble && padId.HasValue) gamepad?.Rumble(padId.Value, 0x5000, 0x9000, 220);
            if (s.FeedbackFlash) Flash(processId, Math.Max(100, Math.Min(2000, s.FeedbackFlashMs)));
        }

        private static void PlaySound(string customPath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
                {
                    // SoundPlayer supports .wav only
                    new System.Media.SoundPlayer(customPath).Play();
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
                dispatcher.BeginInvoke(new Action(() => ShowFlashWindow(bounds, durationMs)));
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
            return System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        }

        private static void ShowFlashWindow(System.Drawing.Rectangle bounds, int durationMs)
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
                Width = 10,
                Height = 10,
                Content = border
            };

            win.SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(win).Handle;
                long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
                ex |= WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED;
                SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex));
                // Position in raw pixels so it is correct regardless of DPI scaling.
                SetWindowPos(hwnd, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                    SWP_NOACTIVATE | SWP_SHOWWINDOW);
            };

            win.Show();

            var anim = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            anim.Completed += (s, e) => { try { win.Close(); } catch { } };
            win.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        #region Win32

        private const int GWL_EXSTYLE = -20;
        private const long WS_EX_TRANSPARENT = 0x00000020L;
        private const long WS_EX_TOOLWINDOW = 0x00000080L;
        private const long WS_EX_LAYERED = 0x00080000L;
        private const long WS_EX_NOACTIVATE = 0x08000000L;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        #endregion
    }
}
