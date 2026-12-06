using Playnite.SDK;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SharpMemories
{
    /// <summary>
    /// Minimal P/Invoke layer over SDL3 (gamepad subsystem only).
    /// SDL3.dll and gamecontrollerdb.txt are shipped next to the plugin DLL.
    /// </summary>
    internal static class Sdl3
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private const string Lib = "SDL3";

        public const uint INIT_GAMEPAD = 0x00002000u;
        public const uint EVENT_GAMEPAD_ADDED = 0x653;
        public const uint EVENT_GAMEPAD_REMOVED = 0x654;
        public const int BUTTON_COUNT = 26;
        public const int GAMEPAD_TYPE_UNKNOWN = 0;

        [StructLayout(LayoutKind.Sequential)]
        public struct SdlGuid
        {
            public ulong A;
            public ulong B;
        }

        private static bool loadAttempted;
        private static bool loaded;

        /// <summary>Human readable reason why SDL3 could not be loaded (shown in the settings).</summary>
        public static string LoadError { get; private set; }

        public static string PluginDirectory =>
            Path.GetDirectoryName(typeof(Sdl3).Assembly.Location);

        /// <summary>
        /// Loads the SDL3.dll matching Playnite's bitness from the plugin folder
        /// (64-bit: SDL3.dll, 32-bit: x86\SDL3.dll). It is not on the default DLL search path.
        /// </summary>
        public static bool EnsureLoaded()
        {
            if (loadAttempted) return loaded;
            loadAttempted = true;

            try
            {
                bool is64 = Environment.Is64BitProcess;
                var path = is64
                    ? Path.Combine(PluginDirectory, "SDL3.dll")
                    : Path.Combine(PluginDirectory, "x86", "SDL3.dll");

                if (!File.Exists(path))
                {
                    LoadError = $"SDL3.dll not found for {(is64 ? "64" : "32")}-bit Playnite: {path}";
                    logger.Warn(LoadError);
                    return false;
                }

                // Make sure SDL3's own dependencies are resolved from its folder too
                SetDllDirectory(Path.GetDirectoryName(path));
                loaded = LoadLibrary(path) != IntPtr.Zero;
                if (!loaded)
                {
                    LoadError = $"Failed to load {path} (Win32 error {Marshal.GetLastWin32Error()}). Is the Visual C++ runtime installed?";
                    logger.Warn(LoadError);
                }
            }
            catch (Exception e)
            {
                LoadError = "Error loading SDL3.dll: " + e.Message;
                logger.Error(e, "Error loading SDL3.dll");
                loaded = false;
            }

            return loaded;
        }

        public static byte[] Utf8(string s)
        {
            var bytes = Encoding.UTF8.GetBytes(s ?? string.Empty);
            var result = new byte[bytes.Length + 1];
            Buffer.BlockCopy(bytes, 0, result, 0, bytes.Length);
            return result;
        }

        public static string PtrToUtf8(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return null;
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            var buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string path);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string path);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool SDL_Init(uint flags);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_Quit();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool SDL_SetHint(byte[] name, byte[] value);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SDL_GetError();

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SDL_AddGamepadMappingsFromFile(byte[] file);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SDL_AddGamepadMapping(byte[] mapping);

        /// <summary>Takes an SDL_Event* (128 bytes). Used only to pump/drain the event queue.</summary>
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool SDL_PollEvent(IntPtr sdlEvent);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SDL_GetGamepads(out int count);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_free(IntPtr mem);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SDL_GetGamepadTypeForID(uint instanceId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern SdlGuid SDL_GetJoystickGUIDForID(uint instanceId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_GUIDToString(SdlGuid guid, byte[] buffer, int size);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SDL_OpenGamepad(uint instanceId);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_CloseGamepad(IntPtr gamepad);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SDL_GetGamepadName(IntPtr gamepad);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool SDL_GetGamepadButton(IntPtr gamepad, int button);

        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool SDL_RumbleGamepad(IntPtr gamepad, ushort low, ushort high, uint durationMs);

        public static string LastError() => PtrToUtf8(SDL_GetError());
    }
}
