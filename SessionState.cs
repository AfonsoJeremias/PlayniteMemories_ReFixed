using Microsoft.Win32;
using System;

namespace SharpMemories
{
    /// <summary>Tracks whether the Windows session is locked, so timed captures do not photograph the lock screen.</summary>
    public static class SessionState
    {
        private static bool initialized;

        public static volatile bool IsLocked;

        public static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            try
            {
                SystemEvents.SessionSwitch += (s, e) =>
                {
                    switch (e.Reason)
                    {
                        case SessionSwitchReason.SessionLock:
                        case SessionSwitchReason.ConsoleDisconnect:
                        case SessionSwitchReason.RemoteDisconnect:
                            IsLocked = true;
                            break;
                        case SessionSwitchReason.SessionUnlock:
                        case SessionSwitchReason.ConsoleConnect:
                        case SessionSwitchReason.RemoteConnect:
                            IsLocked = false;
                            break;
                    }
                };
            }
            catch { }
        }
    }
}
