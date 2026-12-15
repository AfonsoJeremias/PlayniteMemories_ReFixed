using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SharpMemories
{
    /// <summary>
    /// Which monitor (and, optionally, which part of it) a recording captures, in physical pixels.
    /// </summary>
    public class CaptureGeometry
    {
        public int OutputIdx { get; set; }
        public int SrcW { get; set; }
        public int SrcH { get; set; }
        public int CapX { get; set; }
        public int CapY { get; set; }
        public int CapW { get; set; }   // 0 = whole monitor
        public int CapH { get; set; }
        public int AbsX { get; set; }
        public int AbsY { get; set; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields;
            public int dmPositionX, dmPositionY;
            public int dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private const int ENUM_CURRENT_SETTINGS = -1;

        /// <param name="area">"monitor" or "game"</param>
        /// <param name="monitorOverride">-1 = automatic, otherwise the output index to use</param>
        public static CaptureGeometry Compute(int processId, string area, int monitorOverride)
        {
            IntPtr hwnd = IntPtr.Zero;
            if (processId > 0)
            {
                try { using (var p = Process.GetProcessById(processId)) hwnd = p.MainWindowHandle; }
                catch { }
            }

            Rectangle client;
            bool haveClient = ScreenCapture.TryGetWindowClientRegion(hwnd, out client);

            Screen screen = null;
            try
            {
                if (haveClient) screen = Screen.FromRectangle(client);
                else
                {
                    var fg = GetForegroundWindow();
                    screen = fg != IntPtr.Zero ? Screen.FromHandle(fg) : Screen.PrimaryScreen;
                }
            }
            catch { screen = Screen.PrimaryScreen; }

            var all = Screen.AllScreens;
            int index = Array.FindIndex(all, s => s.DeviceName == screen.DeviceName);
            if (index < 0) index = 0;
            if (monitorOverride >= 0) index = Math.Min(monitorOverride, Math.Max(0, all.Length - 1));

            // Physical size/position of the monitor (Screen.Bounds can be DPI-scaled)
            int w = screen.Bounds.Width, h = screen.Bounds.Height, px = screen.Bounds.X, py = screen.Bounds.Y;
            try
            {
                var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)) };
                if (EnumDisplaySettings(screen.DeviceName, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmPelsWidth > 0)
                {
                    w = dm.dmPelsWidth;
                    h = dm.dmPelsHeight;
                    px = dm.dmPositionX;
                    py = dm.dmPositionY;
                }
            }
            catch { }

            var g = new CaptureGeometry { OutputIdx = index, SrcW = w, SrcH = h, AbsX = px, AbsY = py };

            if (string.Equals(area, "game", StringComparison.OrdinalIgnoreCase) && haveClient)
            {
                int x = Math.Max(0, client.X - px);
                int y = Math.Max(0, client.Y - py);
                int cw = Math.Min(client.Width, w - x) & ~1;
                int ch = Math.Min(client.Height, h - y) & ~1;
                x &= ~1;
                y &= ~1;
                // a window that fills the monitor needs no crop
                if (cw > 0 && ch > 0 && !(x == 0 && y == 0 && cw >= w - 1 && ch >= h - 1))
                {
                    g.CapX = x; g.CapY = y; g.CapW = cw; g.CapH = ch;
                    g.AbsX = px + x; g.AbsY = py + y;
                    g.SrcW = cw; g.SrcH = ch;
                }
            }

            g.SrcW &= ~1;
            g.SrcH &= ~1;
            return g;
        }
    }
}
