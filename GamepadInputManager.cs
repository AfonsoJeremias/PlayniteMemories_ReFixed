using Playnite.SDK;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
    /// Polls every connected controller through SDL3 on a dedicated thread and raises
    /// <see cref="TriggerCallback"/> when a configured button/combination is pressed and
    /// released (same "fire on release" behaviour as Gamepad-Screenshot, so a combo does
    /// not fire repeatedly while it is held).
    /// Start/stop is reference counted: the plugin holds a reference while a game runs and
    /// the settings page holds one while recording a combination.
    /// </summary>
    public class GamepadInputManager : IDisposable
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private class Pad
        {
            public uint Id;
            public IntPtr Handle;
            public string Name;
            public GamepadBrand Brand;
            public bool[] Down = new bool[Sdl3.BUTTON_COUNT];
            public HashSet<string> ActiveCombos = new HashSet<string>();
        }

        private readonly object stateLock = new object();
        private readonly Dictionary<uint, Pad> pads = new Dictionary<uint, Pad>();
        private readonly HashSet<string> genericMappingApplied = new HashSet<string>();
        private Thread thread;
        private volatile bool running;
        private int refCount;

        // Recording state (settings UI)
        private Action<RecordingInfo> recordComplete;
        private Action<RecordingInfo> recordProgress;
        private readonly List<int> recordedButtons = new List<int>();

        /// <summary>Returns the combinations that should fire for a controller family.</summary>
        public Func<GamepadBrand, IEnumerable<int[]>> ComboProvider { get; set; }

        /// <summary>true = fire when the buttons go down (fastest); false = fire when released.</summary>
        public Func<bool> TriggerOnPress { get; set; }

        /// <summary>Invoked on the polling thread; must return quickly (it only enqueues a capture).</summary>
        public Action<GamepadTrigger> TriggerCallback { get; set; }

        public bool IsAvailable => Sdl3.EnsureLoaded();

        /// <summary>Raised (on the polling thread) when a controller is connected or removed.</summary>
        public event Action PadsChanged;

        public List<GamepadInfo> GetPads()
        {
            lock (pads)
            {
                return pads.Values
                    .Select(p => new GamepadInfo { Id = p.Id, Name = p.Name, Brand = p.Brand })
                    .ToList();
            }
        }

        public void Acquire()
        {
            lock (stateLock)
            {
                refCount++;
                if (refCount == 1) StartThread();
            }
        }

        public void Release()
        {
            lock (stateLock)
            {
                if (refCount == 0) return;
                refCount--;
                if (refCount == 0) StopThread();
            }
        }

        public void ReleaseAll()
        {
            lock (stateLock)
            {
                refCount = 0;
                StopThread();
            }
        }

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

        private void StartThread()
        {
            if (!IsAvailable) return;
            if (thread != null && thread.IsAlive) return;

            running = true;
            thread = new Thread(PollLoop) { IsBackground = true, Name = "SharpMemories-Gamepad" };
            thread.Start();
        }

        private void StopThread()
        {
            running = false;
            var t = thread;
            thread = null;
            try { t?.Join(2000); } catch { }
        }

        private void PollLoop()
        {
            var eventBuffer = Marshal.AllocHGlobal(128); // sizeof(SDL_Event)
            bool sdlStarted = false;
            try
            {
                Sdl3.SDL_SetHint(Sdl3.Utf8("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS"), Sdl3.Utf8("1"));
                sdlStarted = Sdl3.SDL_Init(Sdl3.INIT_GAMEPAD);
                if (!sdlStarted)
                {
                    logger.Error($"SDL_Init failed: {Sdl3.LastError()}");
                    return;
                }

                var dbPath = Path.Combine(Sdl3.PluginDirectory, "gamecontrollerdb.txt");
                if (File.Exists(dbPath))
                {
                    int count = Sdl3.SDL_AddGamepadMappingsFromFile(Sdl3.Utf8(dbPath));
                    logger.Info($"Loaded {count} controller mappings from gamecontrollerdb.txt");
                }

                logger.Info("Gamepad listener started");
                SyncPads();
                var lastSync = DateTime.UtcNow;

                while (running)
                {
                    bool needSync = false;
                    while (Sdl3.SDL_PollEvent(eventBuffer))
                    {
                        uint type = (uint)Marshal.ReadInt32(eventBuffer);
                        if (type == Sdl3.EVENT_GAMEPAD_ADDED || type == Sdl3.EVENT_GAMEPAD_REMOVED)
                            needSync = true;
                    }

                    if (needSync || (DateTime.UtcNow - lastSync).TotalSeconds > 3)
                    {
                        SyncPads();
                        lastSync = DateTime.UtcNow;
                    }

                    Pad[] snapshot;
                    lock (pads) snapshot = pads.Values.ToArray();
                    foreach (var pad in snapshot)
                    {
                        try { UpdatePad(pad); }
                        catch (Exception e) { logger.Error(e, "Error updating gamepad state"); }
                    }

                    Thread.Sleep(4);
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Gamepad polling loop failed");
            }
            finally
            {
                lock (pads)
                {
                    foreach (var pad in pads.Values)
                    {
                        try { Sdl3.SDL_CloseGamepad(pad.Handle); } catch { }
                    }
                    pads.Clear();
                }
                if (sdlStarted)
                {
                    try { Sdl3.SDL_Quit(); } catch { }
                }
                Marshal.FreeHGlobal(eventBuffer);
                logger.Info("Gamepad listener stopped");
            }
        }

        private void SyncPads()
        {
            IntPtr list = Sdl3.SDL_GetGamepads(out int count);
            var present = new HashSet<uint>();
            if (list != IntPtr.Zero)
            {
                for (int i = 0; i < count; i++)
                    present.Add((uint)Marshal.ReadInt32(list, i * 4));
                Sdl3.SDL_free(list);
            }

            bool changed = false;
            lock (pads)
            {
                foreach (var id in pads.Keys.ToList())
                {
                    if (!present.Contains(id))
                    {
                        changed = true;
                        logger.Info($"Gamepad disconnected: {pads[id].Name}");
                        try { Sdl3.SDL_CloseGamepad(pads[id].Handle); } catch { }
                        pads.Remove(id);
                    }
                }

                foreach (var id in present)
                {
                    if (pads.ContainsKey(id)) continue;

                    int type = Sdl3.SDL_GetGamepadTypeForID(id);
                    if (type == Sdl3.GAMEPAD_TYPE_UNKNOWN)
                    {
                        ApplyGenericMapping(id);
                    }

                    IntPtr handle = Sdl3.SDL_OpenGamepad(id);
                    if (handle == IntPtr.Zero)
                    {
                        logger.Warn($"Could not open gamepad {id}: {Sdl3.LastError()}");
                        continue;
                    }

                    var pad = new Pad
                    {
                        Id = id,
                        Handle = handle,
                        Name = Sdl3.PtrToUtf8(Sdl3.SDL_GetGamepadName(handle)) ?? "Gamepad",
                        Brand = GamepadButtons.BrandFromType(type)
                    };
                    pads[id] = pad;
                    changed = true;
                    logger.Info($"Gamepad connected: {pad.Name} (family: {pad.Brand})");
                }
            }

            if (changed)
            {
                try { PadsChanged?.Invoke(); }
                catch (Exception e) { logger.Error(e, "Error in PadsChanged handler"); }
            }
        }

        /// <summary>
        /// Same fallback as Gamepad-Screenshot: controllers SDL cannot classify get a generic
        /// layout that also exposes Guide (b10) and Share (b11).
        /// </summary>
        private void ApplyGenericMapping(uint id)
        {
            try
            {
                var buf = new byte[64];
                Sdl3.SDL_GUIDToString(Sdl3.SDL_GetJoystickGUIDForID(id), buf, buf.Length);
                int len = Array.IndexOf(buf, (byte)0);
                var guid = System.Text.Encoding.ASCII.GetString(buf, 0, len < 0 ? buf.Length : len);
                if (string.IsNullOrEmpty(guid) || !genericMappingApplied.Add(guid)) return;

                var mapping = guid + ",Generic Controller,platform:Windows," +
                    "a:b0,b:b1,x:b2,y:b3,back:b6,guide:b10,start:b7,leftstick:b8,rightstick:b9," +
                    "leftshoulder:b4,rightshoulder:b5,dpup:h0.1,dpdown:h0.4,dpleft:h0.8,dpright:h0.2," +
                    "leftx:a0,lefty:a1,rightx:a2,righty:a3,lefttrigger:a4,righttrigger:a5,misc1:b11,";
                Sdl3.SDL_AddGamepadMapping(Sdl3.Utf8(mapping));
                logger.Info($"Applied generic mapping for unknown controller {guid}");
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to apply generic controller mapping");
            }
        }

        private void UpdatePad(Pad pad)
        {
            for (int b = 0; b < Sdl3.BUTTON_COUNT; b++)
                pad.Down[b] = Sdl3.SDL_GetGamepadButton(pad.Handle, b);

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
                    for (int b = 0; b < Sdl3.BUTTON_COUNT; b++)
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

        public void Rumble(uint padId, ushort low, ushort high, uint durationMs)
        {
            try
            {
                lock (pads)
                {
                    if (pads.TryGetValue(padId, out var pad))
                        Sdl3.SDL_RumbleGamepad(pad.Handle, low, high, durationMs);
                }
            }
            catch (Exception e)
            {
                logger.Debug($"Rumble failed: {e.Message}");
            }
        }

        public int RumbleAll(ushort low, ushort high, uint durationMs)
        {
            int count = 0;
            try
            {
                lock (pads)
                {
                    foreach (var pad in pads.Values)
                    {
                        if (Sdl3.SDL_RumbleGamepad(pad.Handle, low, high, durationMs)) count++;
                    }
                }
            }
            catch (Exception e)
            {
                logger.Debug($"Rumble failed: {e.Message}");
            }
            return count;
        }

        public void Dispose()
        {
            ReleaseAll();
        }
    }
}
