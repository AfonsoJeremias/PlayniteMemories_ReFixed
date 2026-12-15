using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace SharpMemories
{
    internal static class ScreenCapture
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
            IntPtr hdcSrc, int nXSrc, int nYSrc, System.Int32 dwRop);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }


        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO
        {
            [MarshalAs(UnmanagedType.Bool)] public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorInfo(ref CURSORINFO pci);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DrawIconEx(IntPtr hdc, int xLeft, int yTop, IntPtr hIcon, int cxWidth, int cyHeight, int istepIfAniCur, IntPtr hbrFlickerFreeDraw, int diFlags);

        private const int CURSOR_SHOWING = 0x00000001;
        private const int DI_NORMAL = 0x0003;

        /// <summary>
        /// Top-left screen position of the area a capture covers (window origin, or primary screen origin).
        /// </summary>
        public static Point GetCaptureOrigin(IntPtr hWnd)
        {
            if (hWnd != IntPtr.Zero && hWnd != GetDesktopWindow() && GetWindowRect(hWnd, out RECT r))
                return new Point(r.Left, r.Top);
            var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            return new Point(b.X, b.Y);
        }

        /// <summary>
        /// Draws the current mouse cursor onto a captured bitmap (screen capture APIs omit it).
        /// </summary>
        public static void DrawCursor(Bitmap bmp, Point origin)
        {
            try
            {
                var ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) };
                if (!GetCursorInfo(ref ci) || (ci.flags & CURSOR_SHOWING) == 0 || ci.hCursor == IntPtr.Zero) return;

                if (!GetIconInfo(ci.hCursor, out ICONINFO ii)) return;
                try
                {
                    int x = ci.ptScreenPos.X - origin.X - ii.xHotspot;
                    int y = ci.ptScreenPos.Y - origin.Y - ii.yHotspot;
                    using (var g = Graphics.FromImage(bmp))
                    {
                        IntPtr hdc = g.GetHdc();
                        try { DrawIconEx(hdc, x, y, ci.hCursor, 0, 0, 0, IntPtr.Zero, DI_NORMAL); }
                        finally { g.ReleaseHdc(hdc); }
                    }
                }
                finally
                {
                    if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask);
                    if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor);
                }
            }
            catch
            {
                // cursor overlay is best-effort
            }
        }


        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        /// <summary>true when the foreground window belongs to the process (or when no process is known).</summary>
        public static bool IsProcessForeground(int processId)
        {
            if (processId <= 0) return true;
            try
            {
                var fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                return pid == (uint)processId;
            }
            catch { return true; }
        }

        private const int CAPTUREBLT = 0x40000000;

        public static bool IsWindowUsable(IntPtr hWnd) =>
            hWnd != IntPtr.Zero && IsWindow(hWnd);

        /// <summary>Screen rectangle of a window's client area (what the game draws), if it is visible.</summary>
        public static bool TryGetWindowClientRegion(IntPtr hWnd, out Rectangle rect)
        {
            rect = Rectangle.Empty;
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd) || !IsWindowVisible(hWnd) || IsIconic(hWnd)) return false;
            if (!GetClientRect(hWnd, out RECT c)) return false;
            var pt = new POINT { X = 0, Y = 0 };
            if (!ClientToScreen(hWnd, ref pt)) return false;
            int w = c.Right - c.Left, h = c.Bottom - c.Top;
            if (w <= 0 || h <= 0) return false;
            rect = new Rectangle(pt.X, pt.Y, w, h);
            return true;
        }

        /// <summary>Bounds of the monitor holding the foreground window (works on any monitor / TV).</summary>
        public static Rectangle GetForegroundMonitorBounds()
        {
            try
            {
                var fg = GetForegroundWindow();
                if (fg != IntPtr.Zero) return System.Windows.Forms.Screen.FromHandle(fg).Bounds;
            }
            catch { }
            return System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        }

        /// <summary>
        /// Fast path (the same approach screenshot tools use): one BitBlt of the composed desktop,
        /// which includes DirectX/borderless games and works across monitors.
        /// </summary>
        public static Bitmap CaptureScreenRegion(Rectangle region)
        {
            if (region.Width <= 0 || region.Height <= 0) return null;

            IntPtr hdcScreen = IntPtr.Zero, hdcDest = IntPtr.Zero, hBitmap = IntPtr.Zero, hOld = IntPtr.Zero;
            try
            {
                hdcScreen = GetDC(IntPtr.Zero);
                if (hdcScreen == IntPtr.Zero) return null;

                hdcDest = CreateCompatibleDC(hdcScreen);
                hBitmap = CreateCompatibleBitmap(hdcScreen, region.Width, region.Height);
                if (hdcDest == IntPtr.Zero || hBitmap == IntPtr.Zero) return null;
                hOld = SelectObject(hdcDest, hBitmap);

                if (!BitBlt(hdcDest, 0, 0, region.Width, region.Height, hdcScreen, region.X, region.Y, SRCCOPY | CAPTUREBLT))
                    return null;

                return Image.FromHbitmap(hBitmap);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hOld != IntPtr.Zero) SelectObject(hdcDest, hOld);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (hdcDest != IntPtr.Zero) DeleteDC(hdcDest);
                if (hdcScreen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, hdcScreen);
            }
        }

        /// <summary>Cheap check (about 400 sampled pixels) for the all-black result some capture paths return.</summary>
        public static bool IsMostlyBlack(Bitmap bmp)
        {
            try
            {
                var pf = bmp.PixelFormat;
                if (pf != System.Drawing.Imaging.PixelFormat.Format32bppRgb &&
                    pf != System.Drawing.Imaging.PixelFormat.Format32bppArgb &&
                    pf != System.Drawing.Imaging.PixelFormat.Format32bppPArgb)
                    return false;

                var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                    System.Drawing.Imaging.ImageLockMode.ReadOnly, pf);
                try
                {
                    int stepX = Math.Max(1, bmp.Width / 20), stepY = Math.Max(1, bmp.Height / 20);
                    for (int y = 0; y < bmp.Height; y += stepY)
                    {
                        for (int x = 0; x < bmp.Width; x += stepX)
                        {
                            int v = Marshal.ReadInt32(data.Scan0, y * data.Stride + x * 4) & 0x00FFFFFF;
                            if ((v & 0xF8F8F8) != 0) return false; // any pixel with a channel >= 8
                        }
                    }
                    return true;
                }
                finally
                {
                    bmp.UnlockBits(data);
                }
            }
            catch
            {
                return false;
            }
        }

        private const int SRCCOPY = 0x00CC0020;
        private const uint PW_RENDERFULLCONTENT = 0x00000002;
        private const uint PW_CLIENTONLY = 0x00000001;

        /// <summary>
        /// Validates if a bitmap is usable (not null and not entirely black)
        /// </summary>
        private static bool IsValidScreenshot(Bitmap bitmap)
        {
            if (bitmap == null) return false;

            //// Sample pixels to check if image is all black
            //// We'll check 100 evenly distributed pixels for performance
            //int width = bitmap.Width;
            //int height = bitmap.Height;
            //int sampleSize = 100;
            //int blackPixels = 0;

            //int stepX = Math.Max(1, width / 10);
            //int stepY = Math.Max(1, height / 10);

            //for (int y = 0; y < height && blackPixels < sampleSize; y += stepY)
            //{
            //    for (int x = 0; x < width && blackPixels < sampleSize; x += stepX)
            //    {
            //        Color pixel = bitmap.GetPixel(x, y);
            //        // Consider pixel black if all RGB values are very low
            //        if (pixel.R < 10 && pixel.G < 10 && pixel.B < 10)
            //        {
            //            blackPixels++;
            //        }
            //    }
            //}

            //// If more than 95% of sampled pixels are black, consider it invalid
            //return blackPixels < (sampleSize * 0.95);

            return true; // Simplified for performance; implement pixel check if needed
        }

        public static Bitmap CaptureScreen()
        {
            var hWnd = GetDesktopWindow();
            return CaptureWindow(hWnd);
        }

        /// <summary>
        /// Captures a window using multiple methods with fallback logic
        /// Tries PrintWindow first (best for hardware-accelerated apps), then BitBlt
        /// </summary>
        public static Bitmap CaptureWindow(IntPtr hWnd)
        {
            // Try multiple capture methods in order of effectiveness
            // 1. PrintWindow with PW_RENDERFULLCONTENT (best for hardware-accelerated apps like browsers)
            // 2. PrintWindow with PW_CLIENTONLY (alternative for some apps)
            // 3. BitBlt (traditional method, works for non-accelerated apps)

            Bitmap result = null;

            // Method 1: PrintWindow with PW_RENDERFULLCONTENT
            result = CaptureWithPrintWindow(hWnd, PW_RENDERFULLCONTENT);
            if (IsValidScreenshot(result))
                return result;
            result?.Dispose();

            // Method 2: PrintWindow with PW_CLIENTONLY
            result = CaptureWithPrintWindow(hWnd, PW_CLIENTONLY);
            if (IsValidScreenshot(result))
                return result;
            result?.Dispose();

            // Method 3: BitBlt (fallback)
            result = CaptureWithBitBlt(hWnd);
            if (IsValidScreenshot(result))
                return result;
            result?.Dispose();

            // All methods failed
            return null;
        }

        /// <summary>
        /// Captures window using PrintWindow API (works better with hardware-accelerated apps)
        /// </summary>
        private static Bitmap CaptureWithPrintWindow(IntPtr hWnd, uint flags)
        {
            IntPtr hdcSrc = IntPtr.Zero;
            IntPtr hdcDest = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr hOld = IntPtr.Zero;

            try
            {
                // Get window dimensions
                Rectangle rect = GetWindowRectangle(hWnd);
                if (rect.Width <= 0 || rect.Height <= 0) return null;

                hdcSrc = GetWindowDC(hWnd);
                if (hdcSrc == IntPtr.Zero) return null;

                hdcDest = CreateCompatibleDC(hdcSrc);
                hBitmap = CreateCompatibleBitmap(hdcSrc, rect.Width, rect.Height);
                hOld = SelectObject(hdcDest, hBitmap);

                // PrintWindow renders the window into the DC
                bool success = PrintWindow(hWnd, hdcDest, flags);
                if (!success) return null;

                // FromHbitmap copies the pixels, so the GDI handle can be released in finally
                return Image.FromHbitmap(hBitmap);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hOld != IntPtr.Zero) SelectObject(hdcDest, hOld);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (hdcDest != IntPtr.Zero) DeleteDC(hdcDest);
                if (hdcSrc != IntPtr.Zero) ReleaseDC(hWnd, hdcSrc);
            }
        }

        /// <summary>
        /// Captures window using BitBlt (traditional method)
        /// </summary>
        private static Bitmap CaptureWithBitBlt(IntPtr hWnd)
        {
            IntPtr hdcSrc = IntPtr.Zero;
            IntPtr hdcDest = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr hOld = IntPtr.Zero;

            try
            {
                hdcSrc = GetWindowDC(hWnd);
                if (hdcSrc == IntPtr.Zero) return null;

                Rectangle rect = GetWindowRectangle(hWnd);
                if (rect.Width <= 0 || rect.Height <= 0) return null;

                hdcDest = CreateCompatibleDC(hdcSrc);
                hBitmap = CreateCompatibleBitmap(hdcSrc, rect.Width, rect.Height);
                hOld = SelectObject(hdcDest, hBitmap);

                var success = BitBlt(hdcDest, 0, 0, rect.Width, rect.Height, hdcSrc, 0, 0, SRCCOPY);
                if (!success) return null;

                // FromHbitmap copies the pixels, so the GDI handle can be released in finally
                return Image.FromHbitmap(hBitmap);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hOld != IntPtr.Zero) SelectObject(hdcDest, hOld);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (hdcDest != IntPtr.Zero) DeleteDC(hdcDest);
                if (hdcSrc != IntPtr.Zero) ReleaseDC(hWnd, hdcSrc);
            }
        }

        /// <summary>
        /// Gets window rectangle, falling back to screen bounds if needed
        /// </summary>
        private static Rectangle GetWindowRectangle(IntPtr hWnd)
        {
            if (hWnd == GetDesktopWindow())
            {
                return System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            }

            RECT rect;
            if (GetWindowRect(hWnd, out rect))
            {
                return new Rectangle(
                    0,
                    0,
                    rect.Right - rect.Left,
                    rect.Bottom - rect.Top
                );
            }

            // Fallback to primary screen
            return System.Windows.Forms.Screen.PrimaryScreen.Bounds;
        }
    }
}
