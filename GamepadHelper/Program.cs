using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SharpMemoriesGamepadHelper
{
    /// <summary>
    /// Out-of-process controller reader for the SharpMemories Playnite plugin.
    ///
    /// SDL3 must not run inside Playnite: it registers process-wide input state and tears it
    /// down on SDL_Quit, which left Playnite deaf to controllers after a game closed. Here a
    /// separate process owns SDL, and when it exits Windows cleans everything up.
    ///
    /// Protocol (UTF-8 lines).
    ///   helper -> plugin:  READY | ERR msg | ADD id type name | DEL id | BTN id mask
    ///   plugin -> helper:  RUMBLE id low high ms | QUIT   (stdin EOF also quits)
    /// "mask" is a bit field of SDL_GamepadButton values (bit n = button n pressed).
    /// </summary>
    internal static class Program
    {
        private class Pad
        {
            public uint Id;
            public IntPtr Handle;
            public uint LastMask = uint.MaxValue;
        }

        private static readonly object padLock = new object();
        private static readonly object outLock = new object();
        private static readonly Dictionary<uint, Pad> pads = new Dictionary<uint, Pad>();
        private static readonly HashSet<string> genericApplied = new HashSet<string>();
        private static TextWriter output;
        private static volatile bool running = true;

        private static int Main(string[] args)
        {
            int parentPid = 0;
            if (args.Length > 0) int.TryParse(args[0], out parentPid);
            string dir = args.Length > 1 ? args[1] : AppDomain.CurrentDomain.BaseDirectory;

            output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            IntPtr eventBuffer = IntPtr.Zero;
            bool sdlStarted = false;

            try
            {
                if (!Sdl3.Load(dir, out string error))
                {
                    Send("ERR " + error);
                    return 2;
                }

                Sdl3.SDL_SetHint(Sdl3.Utf8("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS"), Sdl3.Utf8("1"));
                sdlStarted = Sdl3.SDL_Init(Sdl3.INIT_GAMEPAD);
                if (!sdlStarted)
                {
                    Send("ERR SDL_Init failed: " + Sdl3.LastError());
                    return 3;
                }

                var dbPath = Path.Combine(dir, "gamecontrollerdb.txt");
                if (File.Exists(dbPath)) Sdl3.SDL_AddGamepadMappingsFromFile(Sdl3.Utf8(dbPath));

                eventBuffer = Marshal.AllocHGlobal(128); // sizeof(SDL_Event)

                var stdin = new Thread(ReadCommands) { IsBackground = true, Name = "stdin" };
                stdin.Start();

                Send("READY");
                SyncPads();
                var lastSync = DateTime.UtcNow;
                var lastParentCheck = DateTime.UtcNow;
                var lastRead = DateTime.UtcNow;

                while (running)
                {
                    bool needSync = false;
                    bool buttonEvent = false;
                    while (Sdl3.SDL_PollEvent(eventBuffer))
                    {
                        uint type = (uint)Marshal.ReadInt32(eventBuffer);
                        if (type == Sdl3.EVENT_GAMEPAD_ADDED || type == Sdl3.EVENT_GAMEPAD_REMOVED) needSync = true;
                        else if (type == Sdl3.EVENT_GAMEPAD_BUTTON_DOWN || type == Sdl3.EVENT_GAMEPAD_BUTTON_UP) buttonEvent = true;
                    }

                    var now = DateTime.UtcNow;
                    if (needSync || (now - lastSync).TotalSeconds > 3)
                    {
                        SyncPads();
                        lastSync = now;
                    }

                    if (parentPid > 0 && (now - lastParentCheck).TotalSeconds > 2)
                    {
                        lastParentCheck = now;
                        if (!ParentAlive(parentPid)) break; // Playnite is gone
                    }

                    // Read the button state only when SDL reported a change (plus a slow safety poll):
                    // an idle controller costs almost no CPU.
                    bool readNow = buttonEvent || needSync || (now - lastRead).TotalMilliseconds > 250;
                    if (readNow) lastRead = now;

                    Pad[] snapshot;
                    if (!readNow)
                    {
                        Thread.Sleep(8);
                        continue;
                    }
                    lock (padLock)
                    {
                        snapshot = new Pad[pads.Count];
                        pads.Values.CopyTo(snapshot, 0);

                        foreach (var pad in snapshot)
                        {
                            uint mask = 0;
                            for (int b = 0; b < Sdl3.BUTTON_COUNT; b++)
                            {
                                if (Sdl3.SDL_GetGamepadButton(pad.Handle, b)) mask |= 1u << b;
                            }
                            if (mask != pad.LastMask)
                            {
                                pad.LastMask = mask;
                                Send("BTN " + pad.Id.ToString(CultureInfo.InvariantCulture) + " " + mask.ToString(CultureInfo.InvariantCulture));
                            }
                        }
                    }

                    Thread.Sleep(8);
                }
            }
            catch (Exception e)
            {
                try { Send("ERR " + e.Message.Replace('\r', ' ').Replace('\n', ' ')); } catch { }
                return 1;
            }
            finally
            {
                lock (padLock)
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
                if (eventBuffer != IntPtr.Zero) Marshal.FreeHGlobal(eventBuffer);
            }

            return 0;
        }

        private static bool ParentAlive(int pid)
        {
            try
            {
                using (var p = Process.GetProcessById(pid)) return !p.HasExited;
            }
            catch
            {
                return false;
            }
        }

        private static void Send(string line)
        {
            lock (outLock)
            {
                output.WriteLine(line);
            }
        }

        private static void ReadCommands()
        {
            try
            {
                string line;
                while ((line = Console.In.ReadLine()) != null)
                {
                    var parts = line.Split(' ');
                    if (parts.Length == 0) continue;

                    if (parts[0] == "QUIT")
                    {
                        break;
                    }
                    if (parts[0] == "RUMBLE" && parts.Length >= 5 &&
                        uint.TryParse(parts[1], out uint id) &&
                        ushort.TryParse(parts[2], out ushort low) &&
                        ushort.TryParse(parts[3], out ushort high) &&
                        uint.TryParse(parts[4], out uint ms))
                    {
                        lock (padLock)
                        {
                            if (pads.TryGetValue(id, out var pad))
                                Sdl3.SDL_RumbleGamepad(pad.Handle, low, high, ms);
                        }
                    }
                }
            }
            catch
            {
                // fall through: quit
            }
            running = false; // QUIT or stdin closed (Playnite exited)
        }

        private static void SyncPads()
        {
            int count;
            IntPtr list = Sdl3.SDL_GetGamepads(out count);
            var present = new HashSet<uint>();
            if (list != IntPtr.Zero)
            {
                for (int i = 0; i < count; i++) present.Add((uint)Marshal.ReadInt32(list, i * 4));
                Sdl3.SDL_free(list);
            }

            lock (padLock)
            {
                var gone = new List<uint>();
                foreach (var id in pads.Keys) if (!present.Contains(id)) gone.Add(id);
                foreach (var id in gone)
                {
                    try { Sdl3.SDL_CloseGamepad(pads[id].Handle); } catch { }
                    pads.Remove(id);
                    Send("DEL " + id.ToString(CultureInfo.InvariantCulture));
                }

                foreach (var id in present)
                {
                    if (pads.ContainsKey(id)) continue;

                    int type = Sdl3.SDL_GetGamepadTypeForID(id);
                    if (type == Sdl3.GAMEPAD_TYPE_UNKNOWN) ApplyGenericMapping(id);

                    IntPtr handle = Sdl3.SDL_OpenGamepad(id);
                    if (handle == IntPtr.Zero) continue;

                    string name = Sdl3.PtrToUtf8(Sdl3.SDL_GetGamepadName(handle)) ?? "Gamepad";
                    name = name.Replace('\r', ' ').Replace('\n', ' ');

                    pads[id] = new Pad { Id = id, Handle = handle };
                    Send("ADD " + id.ToString(CultureInfo.InvariantCulture) + " " + type.ToString(CultureInfo.InvariantCulture) + " " + name);
                }
            }
        }

        /// <summary>
        /// Same fallback as Gamepad-Screenshot: controllers SDL cannot classify get a generic
        /// layout that also exposes Guide (b10) and Share (b11).
        /// </summary>
        private static void ApplyGenericMapping(uint id)
        {
            try
            {
                var buf = new byte[64];
                Sdl3.SDL_GUIDToString(Sdl3.SDL_GetJoystickGUIDForID(id), buf, buf.Length);
                int len = Array.IndexOf(buf, (byte)0);
                var guid = Encoding.ASCII.GetString(buf, 0, len < 0 ? buf.Length : len);
                if (string.IsNullOrEmpty(guid) || !genericApplied.Add(guid)) return;

                var mapping = guid + ",Generic Controller,platform:Windows," +
                    "a:b0,b:b1,x:b2,y:b3,back:b6,guide:b10,start:b7,leftstick:b8,rightstick:b9," +
                    "leftshoulder:b4,rightshoulder:b5,dpup:h0.1,dpdown:h0.4,dpleft:h0.8,dpright:h0.2," +
                    "leftx:a0,lefty:a1,rightx:a2,righty:a3,lefttrigger:a4,righttrigger:a5,misc1:b11,";
                Sdl3.SDL_AddGamepadMapping(Sdl3.Utf8(mapping));
            }
            catch
            {
                // best effort
            }
        }
    }
}
