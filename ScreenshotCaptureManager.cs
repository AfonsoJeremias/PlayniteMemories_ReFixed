using Playnite.SDK;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SharpMemories
{
    public class ScreenshotCaptureManager : IDisposable
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        private readonly SharpMemoriesSettingsViewModel settings;
        private CancellationTokenSource captureCts;
        private Task captureTask;
        private int currentGameProcessId = 0;
        private string currentGameTitle = null;
        private readonly object captureLock = new object();

        // ---- On-demand pipeline -------------------------------------------------------------
        // Hotkey / gamepad only enqueue a request (instant, never blocks the input thread).
        // One worker grabs the pixels (fast BitBlt, ~10-30 ms) and gives feedback immediately;
        // PNG/JPEG encoding and disk writes then run in parallel so rapid presses are never lost.
        private class CaptureRequest
        {
            public int ProcessId;
            public string Title;
            public uint? PadId;
            public DateTime Time;
        }

        private const int MaxPendingSaves = 4; // bounds memory (a 4K frame is ~33 MB)
        private readonly BlockingCollection<CaptureRequest> requests = new BlockingCollection<CaptureRequest>();
        private readonly SemaphoreSlim pendingSaves = new SemaphoreSlim(MaxPendingSaves, MaxPendingSaves);
        private readonly object workerLock = new object();
        private Thread worker;
        private int cachedPid;
        private IntPtr cachedWindow = IntPtr.Zero;

        /// <summary>Optional confirmation (sound / flash / rumble) after on-demand captures.</summary>
        public FeedbackManager Feedback { get; set; }

        /// <summary>Used for the optional "screenshot saved" notification.</summary>
        public IPlayniteAPI Api { get; set; }
        public Action<Action> RunOnUi { get; set; }

        /// <summary>Lets timed captures pause while a video is being recorded.</summary>
        public Func<bool> IsRecording { get; set; }

        public ScreenshotCaptureManager(SharpMemoriesSettingsViewModel settings)
        {
            this.settings = settings;
        }

        public void StartCaptureForProcess(int processId, string gameTitle)
        {
            lock (captureLock)
            {
                // stop any existing capture
                if (captureCts != null)
                {
                    logger.Debug("Stopping existing capture before starting new one");
                }
                StopCapture();

                logger.Debug($"Initializing capture for process {processId}, game: {gameTitle}");
                currentGameProcessId = processId;
                currentGameTitle = gameTitle;
                captureCts = new CancellationTokenSource();
                captureTask = Task.Run(() => CaptureLoop(processId, gameTitle, captureCts.Token));
            }
        }

        public void StopCapture()
        {
            lock (captureLock)
            {
                try
                {
                    if (captureCts != null)
                    {
                        logger.Info($"Stopping capture loop for game: {currentGameTitle ?? "Unknown"}");
                        captureCts.Cancel();
                        try { captureTask?.Wait(2000); } catch { }
                        captureCts.Dispose();
                        captureCts = null;
                        logger.Debug("Capture task cancelled and disposed");
                    }
                    else
                    {
                        logger.Debug("No active capture to stop");
                    }
                }
                finally
                {
                    captureTask = null;
                    currentGameProcessId = 0;
                    currentGameTitle = null;
                }
            }
        }

        /// <summary>
        /// Queues an on-demand screenshot and returns immediately.
        /// </summary>
        public void CaptureOnDemand(int processId, string gameTitle, uint? padId = null)
        {
            EnsureWorker();
            try
            {
                requests.Add(new CaptureRequest
                {
                    ProcessId = processId,
                    Title = gameTitle,
                    PadId = padId,
                    Time = DateTime.Now
                });
            }
            catch (InvalidOperationException)
            {
                // already disposed
            }
        }

        private void EnsureWorker()
        {
            lock (workerLock)
            {
                if (worker != null && worker.IsAlive) return;
                worker = new Thread(WorkerLoop) { IsBackground = true, Name = "SharpMemories-Capture" };
                worker.Start();
            }
        }

        private void WorkerLoop()
        {
            try
            {
                foreach (var req in requests.GetConsumingEnumerable())
                {
                    bool acquired = false;
                    Bitmap bmp = null;
                    bool handedOff = false;
                    try
                    {
                        // Backpressure instead of dropping presses when the disk is slow
                        pendingSaves.Wait();
                        acquired = true;

                        bool wantCursor = req.PadId.HasValue ? settings?.Settings?.CursorInGamepad == true
                                                             : settings?.Settings?.CursorInHotkey == true;
                        bmp = GrabOnDemand(req.ProcessId, wantCursor);
                        if (bmp == null)
                        {
                            logger.Warn("On-demand capture returned no image");
                            continue;
                        }

                        // Instant confirmation (the flash window is excluded from captures)
                        Feedback?.Notify(req.PadId, req.ProcessId);

                        var image = bmp;
                        bmp = null;
                        handedOff = true;
                        Task.Run(() =>
                        {
                            try { SaveAndLog(image, req.Title, req.Time); }
                            finally { image.Dispose(); pendingSaves.Release(); }
                        });
                    }
                    catch (Exception e)
                    {
                        logger.Error(e, "Error processing on-demand capture");
                    }
                    finally
                    {
                        bmp?.Dispose();
                        if (acquired && !handedOff) pendingSaves.Release();
                    }
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Capture worker crashed");
            }
        }

        private IntPtr ResolveGameWindow(int processId)
        {
            if (processId <= 0) return IntPtr.Zero;

            if (processId == cachedPid && ScreenCapture.IsWindowUsable(cachedWindow))
                return cachedWindow;

            try
            {
                using (var proc = Process.GetProcessById(processId))
                {
                    cachedPid = processId;
                    cachedWindow = proc.MainWindowHandle;
                }
            }
            catch
            {
                cachedPid = 0;
                cachedWindow = IntPtr.Zero;
            }
            return cachedWindow;
        }

        private Bitmap GrabOnDemand(int processId, bool drawCursor)
        {
            var hwnd = ResolveGameWindow(processId);

            Rectangle region;
            bool wholeMonitor = string.Equals(settings?.Settings?.CaptureArea, "monitor", StringComparison.OrdinalIgnoreCase);
            if (wholeMonitor)
            {
                // Whole monitor the game is on (or the focused one)
                try
                {
                    region = hwnd != IntPtr.Zero && ScreenCapture.IsWindowUsable(hwnd)
                        ? System.Windows.Forms.Screen.FromHandle(hwnd).Bounds
                        : ScreenCapture.GetForegroundMonitorBounds();
                }
                catch { region = ScreenCapture.GetForegroundMonitorBounds(); }
            }
            else if (!ScreenCapture.TryGetWindowClientRegion(hwnd, out region))
            {
                // The game's visible area, or else the monitor that has focus
                region = ScreenCapture.GetForegroundMonitorBounds();
            }

            var origin = region.Location;
            Feedback?.PrepareForCapture();
            var bmp = ScreenCapture.CaptureScreenRegion(region);

            // Rare: some paths return black; try the per-window methods instead
            if ((bmp == null || ScreenCapture.IsMostlyBlack(bmp)) && hwnd != IntPtr.Zero)
            {
                var alt = ScreenCapture.CaptureWindow(hwnd);
                if (alt != null)
                {
                    bmp?.Dispose();
                    bmp = alt;
                    origin = ScreenCapture.GetCaptureOrigin(hwnd);
                }
            }

            if (bmp == null) bmp = ScreenCapture.CaptureScreen();
            if (bmp == null) return null;

            if (drawCursor) ScreenCapture.DrawCursor(bmp, origin);

            return bmp;
        }

        private async Task CaptureLoop(int processId, string gameTitle, CancellationToken token)
        {
            try
            {
                var intervalMinutes = settings?.Settings?.IntervalMinutes ?? 30;
                if (intervalMinutes <= 0) intervalMinutes = 30;
                bool testMode = settings?.Settings?.TimedTestMode == true;
                var interval = testMode ? TimeSpan.FromSeconds(10) : TimeSpan.FromMinutes(intervalMinutes);

                logger.Info($"Capture loop started for '{gameTitle}' with interval: {intervalMinutes} minutes");

                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        logger.Debug($"Waiting {intervalMinutes} minutes before next capture");
                        await Task.Delay(interval, token);
                    }
                    catch (TaskCanceledException)
                    {
                        logger.Debug("Capture loop cancelled during delay");
                        break;
                    }

                    if (token.IsCancellationRequested) break;

                    await Task.Run(() => CaptureOnce(processId, gameTitle));
                }

                logger.Info($"Capture loop ended for '{gameTitle}'");
            }
            catch (Exception e)
            {
                logger.Error(e, "Error in CaptureLoop");
            }
        }

        /// <summary>Timed capture (window based, works even if the game is in the background).</summary>
        private void CaptureOnce(int processId, string gameTitle)
        {
            try
            {
                var cfg = settings?.Settings;

                if (SessionState.IsLocked)
                {
                    logger.Debug("Timed capture skipped: the PC is locked");
                    return;
                }
                if (cfg?.TimedPauseWhileRecording == true && IsRecording?.Invoke() == true)
                {
                    logger.Debug("Timed capture skipped: a video is being recorded");
                    return;
                }

                bool foreground = ScreenCapture.IsProcessForeground(processId);
                if (!foreground && cfg?.TimedOnlyWhenForeground == true)
                {
                    logger.Debug("Timed capture skipped: the game is not in the foreground");
                    return;
                }

                logger.Debug($"Starting screenshot capture for '{gameTitle}' (PID: {processId})");
                Bitmap bmp = null;

                if (foreground)
                {
                    // Same fast, GPU-friendly path as the on-demand captures
                    bmp = GrabOnDemand(processId, cfg?.CursorInTimed == true);
                }
                else
                {
                    // The game is in the background: ask the window itself (slower)
                    IntPtr window = IntPtr.Zero;
                    if (processId > 0)
                    {
                        try
                        {
                            using (var proc = Process.GetProcessById(processId))
                            {
                                var h = proc.MainWindowHandle;
                                if (h != IntPtr.Zero)
                                {
                                    bmp = ScreenCapture.CaptureWindow(h);
                                    if (bmp != null) window = h;
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            logger.Debug($"Failed to capture window: {ex.Message}");
                        }
                    }

                    if (bmp == null) bmp = ScreenCapture.CaptureScreen();
                    if (bmp != null && cfg?.CursorInTimed == true)
                        ScreenCapture.DrawCursor(bmp, ScreenCapture.GetCaptureOrigin(window));
                }

                if (bmp == null)
                {
                    logger.Warn("Capture returned null bitmap");
                    return;
                }

                using (bmp)
                {
                    SaveAndLog(bmp, gameTitle, DateTime.Now);
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Error taking screenshot");
            }
        }

        private void SaveAndLog(Bitmap bmp, string gameTitle, DateTime time)
        {
            try
            {
                var path = SaveBitmap(bmp, gameTitle, time);
                logger.Info($"Saved screenshot: {path}");

                if (settings?.Settings?.NotifyOnScreenshot == true && Api != null)
                {
                    var text = "Playnite Memories: screenshot saved: " + Path.GetFileName(path);
                    var file = path;
                    (RunOnUi ?? (a => a()))(() =>
                    {
                        try
                        {
                            // one fixed id: a new screenshot replaces the previous message instead of piling up
                            Api.Notifications.Add(new NotificationMessage("SharpMemories_Screenshot", text,
                                NotificationType.Info, () => RecordingManager.OpenInExplorer(file)));
                        }
                        catch { }
                    });
                }
            }
            catch (Exception e)
            {
                logger.Error(e, "Error saving screenshot");
            }
        }

        /// <summary>
        /// Saves as PNG (lossless, default) or JPEG with the configured quality. The file name has
        /// millisecond resolution and is claimed atomically, so two captures never overwrite each other.
        /// </summary>
        private string SaveBitmap(Bitmap bmp, string gameTitle, DateTime time)
        {
            var outFolder = PathVariables.Expand(settings?.Settings?.OutputFolder);
            if (string.IsNullOrWhiteSpace(outFolder))
            {
                outFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Playnite", "Plugins", "SharpMemories", "Screenshots");
            }

            var safeTitle = FileHelpers.MakeSafeFilename(gameTitle ?? "game");
            var baseName = FileNaming.Build(settings?.Settings?.FileNameTemplate, gameTitle, time);
            var folder = (settings?.Settings?.SubfolderPerGame ?? true) ? Path.Combine(outFolder, safeTitle) : outFolder;
            Directory.CreateDirectory(folder);

            var format = (settings?.Settings?.ImageFormat ?? "png").Trim().ToLowerInvariant();
            bool jpeg = format == "jpg" || format == "jpeg";
            var codec = jpeg ? ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid) : null;
            if (jpeg && codec == null) jpeg = false;
            var ext = jpeg ? ".jpg" : ".png";

            FileStream fs = null;
            string path = null;
            for (int n = 0; n < 1000 && fs == null; n++)
            {
                path = Path.Combine(folder, $"{baseName}{(n == 0 ? "" : "_" + n)}{ext}");
                try
                {
                    fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                }
                catch (IOException)
                {
                    if (!File.Exists(path)) throw; // a real I/O error, not a name clash
                }
            }
            if (fs == null) throw new IOException("Could not find a free screenshot file name");

            using (fs)
            {
                if (jpeg)
                {
                    int quality = Math.Max(1, Math.Min(100, settings?.Settings?.JpegQuality ?? 85));
                    using (var parameters = new EncoderParameters(1))
                    {
                        parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
                        bmp.Save(fs, codec, parameters);
                    }
                }
                else
                {
                    bmp.Save(fs, ImageFormat.Png);
                }
            }

            return path;
        }

        public void Dispose()
        {
            try { requests.CompleteAdding(); } catch { }
            StopCapture();
        }
    }
}
