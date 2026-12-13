using Playnite.SDK;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace SharpMemories
{
    public class GamepadTrigger
    {
        public uint PadId { get; set; }
        public string PadName { get; set; }
        public string Combo { get; set; }
    }

    public class GamepadInfo
    {
        public uint Id { get; set; }
        public string Name { get; set; }
        public GamepadBrand Brand { get; set; }
    }

    public class RecordingInfo
    {
        public int[] Buttons { get; set; }
        public string PadName { get; set; }
        public GamepadBrand Brand { get; set; }
    }

    /// <summary>
    /// Receives controller input from SharpMemoriesGamepadHelper.exe, a separate process that owns
    /// SDL3. SDL3 deliberately does NOT run inside Playnite: loading and shutting it down in-process
    /// broke Playnite's own controller input after a game closed. If the helper dies or is killed,
    /// nothing in Playnite is affected.
    ///
    /// Combos fire as soon as the buttons go down (default) or when released. Start/stop is
    /// reference counted: the plugin holds a reference while a game runs and the settings page
    /// holds one while it is open.
    /// </summary>
    public class GamepadInputManager : IDisposable
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private const string HelperFileName = "SharpMemoriesGamepadHelper.exe";
        private const int MaxRestarts = 5;

        private class Pad
        {
            public uint Id;
            public string Name;
            public GamepadBrand Brand;
            public bool[] Down = new bool[GamepadButtons.ButtonCount];
            public HashSet<string> ActiveCombos = new HashSet<string>();
        }

        private readonly object stateLock = new object();
        private readonly object writeLock = new object();
        private readonly Dictionary<uint, Pad> pads = new Dictionary<uint, Pad>();

        private Process helper;
        private Thread reader;
        private int refCount;
        private volatile bool wanted;
        private int restarts;

        // Recording state (settings UI)
        private Action<RecordingInfo> recordComplete;
        private Action<RecordingInfo> recordProgress;
        private readonly List<int> recordedButtons = new List<int>();

        public static string PluginDirectory =>
            Path.GetDirectoryName(typeof(GamepadInputManager).Assembly.Location);

        /// <summary>Human readable reason why controller input is not available.</summary>
        public static string LoadError { get; private set; }

        /// <summary>Returns the combinations that should fire for a controller family.</summary>
        public Func<GamepadBrand, IEnumerable<int[]>> ComboProvider { get; set; }

        /// <summary>true = fire when the buttons go down (fastest); false = fire when released.</summary>
        public Func<bool> TriggerOnPress { get; set; }

        /// <summary>Invoked on the reader thread; must return quickly (it only enqueues a capture).</summary>
        public Action<GamepadTrigger> TriggerCallback { get; set; }

        /// <summary>Raised (on the reader thread) when a controller is connected or removed.</summary>
        public event Action PadsChanged;

        public bool IsAvailable
        {
            get
            {
                var dir = PluginDirectory;
                if (!File.Exists(Path.Combine(dir, HelperFileName)))
                {
                    LoadError = $"{HelperFileName} not found in the plugin folder ({dir})";
                    return false;
                }

                var sdl = Environment.Is64BitOperatingSystem
                    ? Path.Combine(dir, "SDL3.dll")
                    : Path.Combine(dir, "x86", "SDL3.dll");
                if (!File.Exists(sdl))
                {
                    LoadError = "SDL3.dll not found: " + sdl;
                    return false;
                }

                return true;
            }
        }

        public List<GamepadInfo> GetPads()
        {
            lock (pads)
            {
                return pads.Values
                    .Select(p => new GamepadInfo { Id = p.Id, Name = p.Name, Brand = p.Brand })
                    .ToList();
            }
        }

        #region Reference counting

        public void Acquire()
        {
            lock (stateLock)
            {
                refCount++;
                if (refCount == 1)
                {
                    wanted = true;
                    restarts = 0;
                    StartHelper();
                }
            }
        }

        public void Release()
        {
            lock (stateLock)
            {
                if (refCount == 0) return;
                refCount--;
                if (refCount == 0) StopHelper();
            }
        }

        public void ReleaseAll()
        {
            lock (stateLock)
            {
                refCount = 0;
                StopHelper();
            }
        }

        #endregion

        #region Recording

        public void StartRecording(Action<RecordingInfo> onComplete, Action<RecordingInfo> onProgress)
        {
            lock (stateLock)
            {
                recordedButtons.Clear();
                recordProgress = onProgress;
                recordComplete = onComplete;
            }
        }

        public void StopRecording()
        {
            lock (stateLock)
            {
                recordComplete = null;
                recordProgress = null;
                recordedButtons.Clear();
            }
        }

        #endregion

        #region Helper process

        private void StartHelper()
        {
            if (!IsAvailable) return;
            if (helper != null && !helper.HasExited) return;

            try
            {
                var psi = new ProcessStartInfo(
                    Path.Combine(PluginDirectory, HelperFileName),
                    Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + " \"" + PluginDirectory + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = new UTF8Encoding(false),
                    WorkingDirectory = PluginDirectory
                };

                var proc = Process.Start(psi);
                helper = proc;
                logger.Info($"Gamepad helper started (pid {proc.Id})");

                reader = new Thread(() => ReadLoop(proc)) { IsBackground = true, Name = "SharpMemories-GamepadReader" };
                reader.Start();
            }
            catch (Exception e)
            {
                LoadError = "Could not start the gamepad helper: " + e.Message;
                logger.Error(e, "Could not start the gamepad helper");
                helper = null;
            }
        }

        private void StopHelper()
        {
            wanted = false;
            var proc = helper;
            helper = null;
            if (proc == null) return;

            try
            {
                Send(proc, "QUIT");
                if (!proc.WaitForExit(1500))
                {
                    proc.Kill();
                }
            }
            catch (Exception e)
            {
                logger.Debug($"Error stopping gamepad helper: {e.Message}");
            }
            finally
            {
                try { proc.Dispose(); } catch { }
            }

            ClearPads();
            logger.Info("Gamepad helper stopped");
        }

        private void ClearPads()
        {
            bool had;
            lock (pads)
            {
                had = pads.Count > 0;
                pads.Clear();
            }
            if (had) RaisePadsChanged();
        }

        private void RaisePadsChanged()
        {
            try { PadsChanged?.Invoke(); }
            catch (Exception e) { logger.Error(e, "Error in PadsChanged handler"); }
        }

        private void Send(Process proc, string line)
        {
            try
            {
                lock (writeLock)
                {
                    if (proc == null || proc.HasExited) return;
                    proc.StandardInput.WriteLine(line);
                    proc.StandardInput.Flush();
                }
            }
            catch
            {
                // the helper is gone; ReadLoop handles the restart
            }
        }

        private void ReadLoop(Process proc)
        {
            try
            {
                string line;
                while ((line = proc.StandardOutput.ReadLine()) != null)
                {
                    try { HandleLine(line); }
                    catch (Exception e) { logger.Error(e, $"Error handling helper line '{line}'"); }
                }
            }
            catch (Exception e)
            {
                logger.Debug($"Gamepad reader ended: {e.Message}");
            }

            // Output closed: the helper exited
            ClearPads();
            if (!wanted || !ReferenceEquals(helper, proc)) return;

            if (restarts >= MaxRestarts)
            {
                LoadError = "The gamepad helper keeps stopping (see the Playnite log).";
                logger.Warn(LoadError);
                return;
            }

            restarts++;
            logger.Warn($"Gamepad helper exited unexpectedly; restarting ({restarts}/{MaxRestarts})");
            Thread.Sleep(1500);
            lock (stateLock)
            {
                if (wanted && refCount > 0 && ReferenceEquals(helper, proc))
                {
                    helper = null;
                    StartHelper();
                }
            }
        }

        private void HandleLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;

            if (line == "READY")
            {
                logger.Info("Gamepad helper ready");
                return;
            }

            if (line.StartsWith("ERR ", StringComparison.Ordinal))
            {
                LoadError = line.Substring(4);
                logger.Warn($"Gamepad helper error: {LoadError}");
                return;
            }

            var parts = line.Split(new[] { ' ' }, 4);

            if (parts[0] == "ADD" && parts.Length >= 3 &&
                uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint addId) &&
                int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int type))
            {
                var pad = new Pad
                {
                    Id = addId,
                    Name = parts.Length >= 4 ? parts[3] : "Gamepad",
                    Brand = GamepadButtons.BrandFromType(type)
                };
                lock (pads) pads[addId] = pad;
                logger.Info($"Gamepad connected: {pad.Name} (family: {pad.Brand})");
                RaisePadsChanged();
            }
            else if (parts[0] == "DEL" && parts.Length >= 2 &&
                     uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint delId))
            {
                string name = null;
                lock (pads)
                {
                    if (pads.TryGetValue(delId, out var p)) name = p.Name;
                    pads.Remove(delId);
                }
                logger.Info($"Gamepad disconnected: {name}");
                RaisePadsChanged();
            }
            else if (parts[0] == "BTN" && parts.Length >= 3 &&
                     uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint btnId) &&
                     uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint mask))
            {
                Pad pad;
                lock (pads) pads.TryGetValue(btnId, out pad);
                if (pad == null) return;

                for (int b = 0; b < GamepadButtons.ButtonCount; b++)
                    pad.Down[b] = (mask & (1u << b)) != 0;

                UpdatePad(pad);
            }
        }

        #endregion

        #region Combo detection

        private void UpdatePad(Pad pad)
        {
            Action<RecordingInfo> recComplete;
            Action<RecordingInfo> recProgress;
            int[] recordedSnapshot = null;
            bool completeRecording = false;

            lock (stateLock)
            {
                recComplete = recordComplete;
                recProgress = recordProgress;

                if (recComplete != null)
                {
                    bool anyDown = false;
                    bool added = false;
                    for (int b = 0; b < GamepadButtons.ButtonCount; b++)
                    {
                        if (!pad.Down[b]) continue;
                        anyDown = true;
                        if (!recordedButtons.Contains(b) && recordedButtons.Count < GamepadButtons.MaxComboButtons)
                        {
                            recordedButtons.Add(b);
                            added = true;
                        }
                    }

                    if (added) recordedSnapshot = recordedButtons.ToArray();
                    if (!anyDown && recordedButtons.Count > 0)
                    {
                        completeRecording = true;
                        recordedSnapshot = recordedButtons.ToArray();
                        recordedButtons.Clear();
                        recordComplete = null;
                        recordProgress = null;
                    }
                }
            }

            if (recComplete != null)
            {
                // While recording, never fire screenshots.
                pad.ActiveCombos.Clear();
                try
                {
                    var info = recordedSnapshot == null ? null : new RecordingInfo
                    {
                        Buttons = recordedSnapshot,
                        PadName = pad.Name,
                        Brand = pad.Brand
                    };
                    if (completeRecording) recComplete(info);
                    else if (info != null) recProgress?.Invoke(info);
                }
                catch (Exception e) { logger.Error(e, "Error in gamepad recording callback"); }
                return;
            }

            var combos = ComboProvider?.Invoke(pad.Brand)?.Where(c => c != null && c.Length > 0).ToList();
            if (combos == null || combos.Count == 0)
            {
                pad.ActiveCombos.Clear();
                return;
            }

            bool onPress = TriggerOnPress?.Invoke() ?? true;
            var fire = new List<int[]>();
            var activeBefore = new List<int[]>();

            foreach (var combo in combos)
            {
                string key = GamepadButtons.ComboToString(combo);
                bool allDown = combo.All(b => pad.Down[b]);
                bool wasActive = pad.ActiveCombos.Contains(key);

                if (wasActive) activeBefore.Add(combo);

                if (allDown && !wasActive)
                {
                    pad.ActiveCombos.Add(key);
                    activeBefore.Add(combo);
                    if (onPress) fire.Add(combo);
                }
                else if (!allDown && wasActive)
                {
                    pad.ActiveCombos.Remove(key);
                    if (!onPress) fire.Add(combo);
                }
            }

            foreach (var combo in fire)
            {
                // Pressing e.g. Guide+Share must not also fire a plain "Share" shortcut.
                bool coveredByLargerCombo = activeBefore.Any(other =>
                    other.Length > combo.Length && combo.All(b => other.Contains(b)));
                if (coveredByLargerCombo) continue;

                var trigger = new GamepadTrigger
                {
                    PadId = pad.Id,
                    PadName = pad.Name,
                    Combo = GamepadButtons.ComboToDisplay(combo, pad.Brand)
                };
                logger.Debug($"Gamepad shortcut '{trigger.Combo}' triggered on {pad.Name}");
                try { TriggerCallback?.Invoke(trigger); }
                catch (Exception e) { logger.Error(e, "Error in gamepad trigger callback"); }
            }
        }

        #endregion

        #region Rumble

        public void Rumble(uint padId, ushort low, ushort high, uint durationMs)
        {
            Send(helper, $"RUMBLE {padId} {low} {high} {durationMs}");
        }

        public int RumbleAll(ushort low, ushort high, uint durationMs)
        {
            var list = GetPads();
            foreach (var p in list) Rumble(p.Id, low, high, durationMs);
            return list.Count;
        }

        #endregion

        public void Dispose()
        {
            ReleaseAll();
        }
    }
}
