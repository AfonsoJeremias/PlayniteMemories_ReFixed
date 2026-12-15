using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;

namespace SharpMemories
{
    public partial class SharpMemoriesSettingsView : System.Windows.Controls.UserControl
    {
        public SharpMemoriesSettingsView()
        {
            InitializeComponent();
        }

        private void RecordHotkey_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null) return;

                // Toggle recording state
                vm.IsRecordingHotkey = !vm.IsRecordingHotkey;

                if (vm.IsRecordingHotkey)
                {
                    // Start listening for key presses
                    this.PreviewKeyDown += OnRecordingKeyDown;
                    this.Focus();
                }
                else
                {
                    // Stop listening
                    this.PreviewKeyDown -= OnRecordingKeyDown;
                }
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        private void OnRecordingKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null || !vm.IsRecordingHotkey) return;

                // Get the actual key (not modifier keys)
                var key = e.Key == Key.System ? e.SystemKey : e.Key;

                // Ignore modifier keys by themselves
                if (key == Key.LeftCtrl || key == Key.RightCtrl ||
                    key == Key.LeftAlt || key == Key.RightAlt ||
                    key == Key.LeftShift || key == Key.RightShift ||
                    key == Key.LWin || key == Key.RWin)
                {
                    e.Handled = true;
                    return;
                }

                // Get modifier states
                bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
                bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

                // Update the hotkey
                vm.UpdateHotkey(key, ctrl, alt, shift);

                // Stop recording
                vm.IsRecordingHotkey = false;
                this.PreviewKeyDown -= OnRecordingKeyDown;

                e.Handled = true;
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        // ---- video recording hotkey (same capture mechanism as the screenshot hotkey) ----

        private void RecordVideoHotkey_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null) return;

                vm.IsRecordingVideoHotkey = !vm.IsRecordingVideoHotkey;

                if (vm.IsRecordingVideoHotkey)
                {
                    this.PreviewKeyDown += OnVideoRecordingKeyDown;
                    this.Focus();
                }
                else
                {
                    this.PreviewKeyDown -= OnVideoRecordingKeyDown;
                }
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        private void OnVideoRecordingKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null || !vm.IsRecordingVideoHotkey) return;

                var key = e.Key == Key.System ? e.SystemKey : e.Key;

                if (key == Key.LeftCtrl || key == Key.RightCtrl ||
                    key == Key.LeftAlt || key == Key.RightAlt ||
                    key == Key.LeftShift || key == Key.RightShift ||
                    key == Key.LWin || key == Key.RWin)
                {
                    e.Handled = true;
                    return;
                }

                bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
                bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

                vm.UpdateVideoHotkey(key, ctrl, alt, shift);

                vm.IsRecordingVideoHotkey = false;
                this.PreviewKeyDown -= OnVideoRecordingKeyDown;

                e.Handled = true;
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        private void PickRecordFlashColor_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                var button = sender as System.Windows.Controls.Button;
                if (vm == null || button == null) return;

                bool start = (button.Tag as string) == "start";
                string current = start ? vm.Settings.RecordFlashStartColor : vm.Settings.RecordFlashStopColor;

                using (var dlg = new ColorDialog { FullOpen = true, AnyColor = true })
                {
                    try { dlg.Color = System.Drawing.ColorTranslator.FromHtml(current); }
                    catch { dlg.Color = start ? System.Drawing.Color.Red : System.Drawing.Color.LimeGreen; }

                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        var hex = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
                        if (start) vm.Settings.RecordFlashStartColor = hex;
                        else vm.Settings.RecordFlashStopColor = hex;
                    }
                }
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        private void BrowseFfmpeg_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null) return;

                using (var dlg = new OpenFileDialog())
                {
                    dlg.Filter = "ffmpeg.exe|ffmpeg.exe|Executables (*.exe)|*.exe";
                    dlg.Title = "Select ffmpeg.exe";
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        vm.Settings.FfmpegPath = dlg.FileName;
                        vm.RefreshFfmpegStatus();
                    }
                }
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        private void BrowseRecordingFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null) return;

                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Select the folder for video recordings";
                    var current = PathVariables.Expand(vm.Settings.RecordingFolder);
                    if (!string.IsNullOrWhiteSpace(current))
                    {
                        try { dlg.SelectedPath = current; } catch { }
                    }

                    var result = dlg.ShowDialog();
                    if (result == DialogResult.OK || result == DialogResult.Yes)
                    {
                        vm.Settings.RecordingFolder = dlg.SelectedPath;
                    }
                }
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        private void PickFlashColor_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null) return;

                using (var dlg = new ColorDialog { FullOpen = true, AnyColor = true })
                {
                    try { dlg.Color = System.Drawing.ColorTranslator.FromHtml(vm.Settings.FeedbackFlashColor); }
                    catch { dlg.Color = System.Drawing.Color.White; }

                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        vm.Settings.FeedbackFlashColor = $"#{dlg.Color.R:X2}{dlg.Color.G:X2}{dlg.Color.B:X2}";
                    }
                }
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        private void BrowseFeedbackSound_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null) return;

                using (var dlg = new OpenFileDialog())
                {
                    dlg.Filter = "WAV audio (*.wav)|*.wav";
                    dlg.Title = "Select screenshot sound";
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        vm.Settings.FeedbackSoundPath = dlg.FileName;
                    }
                }
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        private void BrowseOutputFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null) return;

                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Select output folder for screenshots";
                    if (!string.IsNullOrWhiteSpace(vm.Settings.OutputFolder))
                    {
                        try { dlg.SelectedPath = vm.Settings.OutputFolder; } catch { }
                    }

                    var result = dlg.ShowDialog();
                    if (result == DialogResult.OK || result == DialogResult.Yes)
                    {
                        vm.Settings.OutputFolder = dlg.SelectedPath;
                    }
                }
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }

        private void BrowseMonitorFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = DataContext as SharpMemoriesSettingsViewModel;
                if (vm == null) return;

                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Select folder to monitor for screenshots";
                    if (!string.IsNullOrWhiteSpace(vm.Settings.MonitorFolder))
                    {
                        try { dlg.SelectedPath = vm.Settings.MonitorFolder; } catch { }
                    }

                    var result = dlg.ShowDialog();
                    if (result == DialogResult.OK || result == DialogResult.Yes)
                    {
                        vm.Settings.MonitorFolder = dlg.SelectedPath;
                    }
                }
            }
            catch (Exception)
            {
                // ignore UI errors
            }
        }
    }
}