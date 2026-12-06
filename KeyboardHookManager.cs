using Playnite.SDK;
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Input;

namespace SharpMemories
{
    /// <summary>
    /// Global hotkey through a low-level keyboard hook that lives on its own thread with its own
    /// message loop (a LL hook only works if the installing thread pumps messages). The callback must
    /// return quickly: it is only used to enqueue a capture request.
    /// </summary>
    public class KeyboardHookManager : IDisposable
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const uint WM_QUIT = 0x0012;
        private const int VK_SHIFT = 0x10;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12;

        private readonly object threadLock = new object();
        private readonly ManualResetEventSlim ready = new ManualResetEventSlim(false);
        private LowLevelKeyboardProc _proc;
        private IntPtr _hookID = IntPtr.Zero;
        private Thread _thread;
        private uint _threadId;

        private Action _hotkeyCallback;
        private volatile int _targetVk;
        private volatile bool _requireCtrl;
        private volatile bool _requireAlt;
        private volatile bool _requireShift;
        private volatile bool _isEnabled;
        private volatile bool _suppressKey;
        private bool _keyHeld;
        private bool _suppressedDown;

        public KeyboardHookManager()
        {
            _proc = HookCallback;
        }

        public void RegisterHotkey(Key key, bool ctrl, bool alt, bool shift, bool suppressKey, Action callback)
        {
            logger.Info($"Registering hotkey: {(ctrl ? "Ctrl+" : "")}{(alt ? "Alt+" : "")}{(shift ? "Shift+" : "")}{key} (suppress: {suppressKey})");

            _targetVk = KeyInterop.VirtualKeyFromKey(key);
            _requireCtrl = ctrl;
            _requireAlt = alt;
            _requireShift = shift;
            _suppressKey = suppressKey;
            _hotkeyCallback = callback;
            _keyHeld = false;
            _suppressedDown = false;
            _isEnabled = true;

            EnsureThread();
        }

        public void UnregisterHotkey()
        {
            logger.Info("Unregistering hotkey");
            _isEnabled = false;
            _hotkeyCallback = null;
            StopThread();
        }

        private void EnsureThread()
        {
            lock (threadLock)
            {
                if (_thread != null && _thread.IsAlive) return;

                ready.Reset();
                _thread = new Thread(HookThread) { IsBackground = true, Name = "SharpMemories-KeyboardHook" };
                _thread.Start();
                if (!ready.Wait(3000))
                {
                    logger.Warn("Keyboard hook thread did not start in time");
                }
            }
        }

        private void StopThread()
        {
            Thread t;
            uint id;
            lock (threadLock)
            {
                t = _thread;
                id = _threadId;
                _thread = null;
            }

            if (t == null) return;
            try
            {
                if (id != 0) PostThreadMessage(id, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
                t.Join(1500);
            }
            catch (Exception e)
            {
                logger.Error(e, "Error stopping keyboard hook thread");
            }
        }

        private void HookThread()
        {
            try
            {
                _threadId = GetCurrentThreadId();
                _hookID = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
                if (_hookID == IntPtr.Zero)
                {
                    logger.Error($"SetWindowsHookEx failed (Win32 error {Marshal.GetLastWin32Error()})");
                    return;
                }

                logger.Debug($"Keyboard hook installed: {_hookID}");
                ready.Set();

                while (GetMessage(out MSG msg, IntPtr.Zero, 0, 0) > 0)
                {
                    TranslateMessage(ref msg);
                    DispatchMessage(ref msg);
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Keyboard hook thread failed");
            }
            finally
            {
                if (_hookID != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(_hookID);
                    _hookID = IntPtr.Zero;
                    logger.Debug("Keyboard hook removed");
                }
                ready.Set();
            }
        }

        private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && _isEnabled)
                {
                    int msg = (int)wParam;
                    int vk = Marshal.ReadInt32(lParam);

                    if (vk == _targetVk)
                    {
                        bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                        bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;

                        if (down)
                        {
                            if (_keyHeld)
                            {
                                // Auto-repeat while held: one press = one screenshot
                                if (_suppressedDown) return (IntPtr)1;
                            }
                            else if (IsDown(VK_CONTROL) == _requireCtrl &&
                                     IsDown(VK_MENU) == _requireAlt &&
                                     IsDown(VK_SHIFT) == _requireShift)
                            {
                                _keyHeld = true;
                                _suppressedDown = _suppressKey;

                                try { _hotkeyCallback?.Invoke(); }
                                catch (Exception e) { logger.Error(e, "Error in hotkey callback"); }

                                if (_suppressedDown) return (IntPtr)1;
                            }
                        }
                        else if (up && _keyHeld)
                        {
                            _keyHeld = false;
                            if (_suppressedDown)
                            {
                                _suppressedDown = false;
                                return (IntPtr)1;
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Error in keyboard hook");
            }

            return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            UnregisterHotkey();
        }

        #region Win32 API

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll")]
        private static extern IntPtr DispatchMessage(ref MSG lpMsg);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        #endregion
    }
}
