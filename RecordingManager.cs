using Playnite.SDK;
using Playnite.SDK.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SharpMemories
{
    public enum RecordingState { Idle, Starting, Recording, Stopping }

    /// <summary>Feedback hooks the recorder needs (implemented by FeedbackManager).</summary>
    public interface IRecordingFeedback
    {
        /// <summary>start = true: "recording started" cue, false: "recording stopped" cue.</summary>
        void NotifyRecording(bool started, uint? padId, int processId);

        /// <summary>
        /// Milliseconds to wait before capture starts so the start flash cannot end up in the video
        /// (0 when the flash is excluded from screen capture by Windows, or disabled).
        /// </summary>
        int StartFlashGuardMs { get; }

        /// <summary>true when the stop flash must wait until the file is finalized (it could be captured otherwise).</summary>
        bool StopFeedbackAfterFinalize { get; }
    }

    /// <summary>
    /// Starts and stops screen recordings. All heavy work happens in SharpMemoriesRecorder.exe
    /// (FFmpeg + audio capture) at below-normal priority, never inside Playnite.
    /// </summary>
    public class RecordingManager : IDisposable
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private const string NotificationId = "SharpMemories_Recording";

        private readonly IPlayniteAPI api;
        private readonly SharpMemoriesSettingsViewModel settings;
        private readonly FfmpegManager ffmpeg;
        private readonly Action<Action> runOnUi;
        private readonly object gate = new object();

        private Process helper;
        private string currentFile;
        private int currentPid;
        private string currentTitle;
        private uint? currentPad;
        private bool stopFeedbackPending;
        private volatile bool stopRequestedByUser;

        public IRecordingFeedback Feedback { get; set; }

        public RecordingState State { get; private set; } = RecordingState.Idle;
        public bool IsBusyOrRecording => State != RecordingState.Idle;
        public string LastFile { get; private set; }
        public string LastError { get; private set; }

        public event Action StateChanged;

        public RecordingManager(IPlayniteAPI api, SharpMemoriesSettingsViewModel settings, FfmpegManager ffmpeg, Action<Action> runOnUi)
        {
            this.api = api;
            this.settings = settings;
            this.ffmpeg = ffmpeg;
            this.runOnUi = runOnUi ?? (a => a());
        }

        private void SetState(RecordingState s)
        {
            State = s;
            try { StateChanged?.Invoke(); } catch { }
        }

        #region Public API

        /// <summary>Hotkey / controller hold: start when idle, stop when recording; ignored while switching.</summary>
        public void Toggle(int processId, string title, uint? padId)
        {
            lock (gate)
            {
                if (State == RecordingState.Idle)
                {
                    BeginStart(processId, title, padId);
                }
                else if (State == RecordingState.Recording)
                {
                    BeginStop(padId, true);
                }
                else
                {
                    logger.Debug($"Recording toggle ignored while {State}");
                }
            }
        }

        /// <summary>Called when the game exits: finalize the file and wait for it.</summary>
        public void StopAndWait(int timeoutMs)
        {
            Process proc;
            lock (gate)
            {
                if (State == RecordingState.Idle) return;
                proc = helper;
                if (State == RecordingState.Recording || State == RecordingState.Starting)
                    BeginStop(currentPad, false);
            }

            try { proc?.WaitForExit(timeoutMs); } catch { }
        }

        /// <summary>Records a few seconds with the current settings so the user can check video and audio.</summary>
        public async Task<string> RunTestAsync(int seconds)
        {
            lock (gate)
            {
                if (State != RecordingState.Idle) return null;
                BeginStart(0, "Test recording", null);
            }

            var started = DateTime.UtcNow;
            while (State != RecordingState.Recording)
            {
                if (State == RecordingState.Idle || (DateTime.UtcNow - started).TotalSeconds > 40) return null;
                await Task.Delay(200);
            }

            await Task.Delay(seconds * 1000);
            lock (gate) { if (State == RecordingState.Recording) BeginStop(null, true); }

            started = DateTime.UtcNow;
            while (State != RecordingState.Idle)
            {
                if ((DateTime.UtcNow - started).TotalSeconds > 40) break;
                await Task.Delay(200);
            }
            return LastFile;
        }

        #endregion

        #region Start

        private void BeginStart(int processId, string title, uint? padId)
        {
            var s = settings.Settings;
            if (!s.EnableRecording) return;

            var ffPath = ffmpeg.Find(s.FfmpegPath);
            if (ffPath == null)
            {
                Fail("FFmpeg is not installed. Open the extension settings > Video Recording and click \"Download FFmpeg\".");
                return;
            }
            if (!File.Exists(ffmpeg.RecorderExe))
            {
                Fail("SharpMemoriesRecorder.exe is missing from the extension folder. Reinstall the extension.");
                return;
            }

            currentPid = processId;
            currentTitle = title;
            currentPad = padId;
            LastError = null;
            stopRequestedByUser = false;
            stopFeedbackPending = false;
            SetState(RecordingState.Starting);

            Task.Run(() => StartCore(ffPath, processId, title, padId));
        }

        private ProbeResult EnsureProbe(string ffPath)
        {
            var s = settings.Settings;
            var stamp = FfmpegManager.Stamp(ffPath);
            if (s.ProbeStamp == stamp && !string.IsNullOrEmpty(s.ProbeSummary))
                return ProbeResult.FromSummary(s.ProbeSummary);

            var result = ffmpeg.Probe(ffPath);
            if (result.Encoders.Count > 0)
            {
                s.ProbeStamp = stamp;
                s.ProbeSummary = result.ToSummary();
            }
            return result;
        }

        private void StartCore(string ffPath, int processId, string title, uint? padId)
        {
            try
            {
                var s = settings.Settings;
                var probe = EnsureProbe(ffPath);

                // ---- encoder ----
                string encoder = (s.RecordEncoder ?? "auto").ToLowerInvariant();
                if (encoder == "auto" || (probe.Encoders.Count > 0 && !probe.Works(encoder)))
                {
                    if (encoder != "auto") logger.Warn($"Encoder '{encoder}' does not work on this PC, using automatic selection");
                    encoder = probe.Encoders.Count > 0 ? probe.Best : "x264";
                }
                bool ddagrab = probe.Encoders.Count == 0 || probe.Ddagrab;

                // ---- geometry and quality ----
                var geo = CaptureGeometry.Compute(processId, s.RecordCaptureArea, s.RecordMonitorIndex);
                var profile = RecordingProfiles.Resolve(s.RecordPreset, s.RecordFps, s.RecordHeight, s.RecordBitrateKbps, geo.SrcW, geo.SrcH);

                // ---- output file ----
                var output = BuildOutputPath(title);
                try { Directory.CreateDirectory(Path.GetDirectoryName(ffmpeg.LogPath)); } catch { }

                // ---- start cue; wait so the start flash cannot appear in the video ----
                Feedback?.NotifyRecording(true, padId, processId);
                int guard = Feedback?.StartFlashGuardMs ?? 0;
                if (guard > 0) Thread.Sleep(guard);

                var cfg = new StringBuilder();
                Action<string, object> Put = (k, v) => cfg.Append(k).Append('=').Append(Convert.ToString(v, CultureInfo.InvariantCulture)).Append('\n');
                Put("mode", "record");
                Put("ffmpeg", ffPath);
                Put("output", output);
                Put("logpath", ffmpeg.LogPath);
                Put("parentpid", Process.GetCurrentProcess().Id);
                Put("fps", profile.Fps);
                Put("srcw", geo.SrcW); Put("srch", geo.SrcH);
                Put("outw", profile.OutW); Put("outh", profile.OutH);
                Put("outputidx", geo.OutputIdx);
                Put("capx", geo.CapX); Put("capy", geo.CapY); Put("capw", geo.CapW); Put("caph", geo.CapH);
                Put("absx", geo.AbsX); Put("absy", geo.AbsY);
                Put("useddagrab", ddagrab ? 1 : 0);
                Put("encoder", encoder);
                Put("bitratekbps", profile.BitrateKbps);
                Put("container", (s.RecordContainer ?? "mp4").ToLowerInvariant());
                Put("cursor", s.RecordCursor ? 1 : 0);
                Put("threads", Math.Max(2, Environment.ProcessorCount / 2));
                Put("audio", s.RecordAudio ? 1 : 0);
                Put("audiokbps", s.RecordAudioKbps);
                Put("audiooffsetms", s.RecordAudioOffsetMs);
                Put("lowpriority", s.RecordLowPriority ? 1 : 0);
                Put("maxminutes", s.RecordMaxMinutes);
                Put("minfreemb", s.RecordMinFreeMb);

                var cfgPath = Path.Combine(Path.GetTempPath(), "sm_rec_" + Guid.NewGuid().ToString("N") + ".cfg");
                File.WriteAllText(cfgPath, cfg.ToString(), new UTF8Encoding(false));

                var psi = new ProcessStartInfo(ffmpeg.RecorderExe, "\"" + cfgPath + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = new UTF8Encoding(false)
                };

                logger.Info($"Starting recording: {profile.OutW}x{profile.OutH}@{profile.Fps} {profile.BitrateKbps}k, encoder {encoder}, ddagrab={ddagrab}, audio={s.RecordAudio} -> {output}");

                var proc = Process.Start(psi);
                lock (gate)
                {
                    helper = proc;
                    currentFile = output;
                }

                var reader = new Thread(() => ReadEvents(proc, cfgPath)) { IsBackground = true, Name = "SharpMemories-RecorderReader" };
                reader.Start();
            }
            catch (Exception e)
            {
                logger.Error(e, "Could not start the recording");
                lock (gate) { Fail("Could not start the recording: " + e.Message); }
            }
        }

        private string BuildOutputPath(string title)
        {
            var s = settings.Settings;
            string folder = PathVariables.Expand(s.RecordingFolder);
            if (string.IsNullOrWhiteSpace(folder))
            {
                var root = PathVariables.Expand(s.OutputFolder);
                if (string.IsNullOrWhiteSpace(root))
                    root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Playnite");
                folder = s.SubfolderPerGame ? Path.Combine(root, FileHelpers.MakeSafeFilename(title ?? "game")) : root;
            }
            Directory.CreateDirectory(folder);

            string ext = string.Equals(s.RecordContainer, "mkv", StringComparison.OrdinalIgnoreCase) ? ".mkv" : ".mp4";
            string name = FileNaming.Build(s.FileNameTemplate, title, DateTime.Now);
            string path = Path.Combine(folder, name + ext);
            for (int n = 1; File.Exists(path) && n < 1000; n++)
                path = Path.Combine(folder, name + "_" + n + ext);
            return path;
        }

        #endregion

        #region Events from the helper

        private void ReadEvents(Process proc, string cfgPath)
        {
            string error = null;
            bool finished = false;
            try
            {
                string line;
                while ((line = proc.StandardOutput.ReadLine()) != null)
                {
                    if (line.StartsWith("STARTED "))
                    {
                        lock (gate)
                        {
                            if (State == RecordingState.Starting) SetState(RecordingState.Recording);
                        }
                        logger.Info("Recording started");
                    }
                    else if (line.StartsWith("STOPPED "))
                    {
                        finished = true;
                        var payload = line.Substring(8);
                        int bar = payload.LastIndexOf('|');
                        string file = bar > 0 ? payload.Substring(0, bar) : payload;
                        string reason = bar > 0 ? payload.Substring(bar + 1) : "user";
                        OnFinished(file, reason);
                    }
                    else if (line.StartsWith("ERR "))
                    {
                        error = line.Substring(4);
                        logger.Error($"Recorder error: {error}");
                    }
                    else if (line.StartsWith("INFO "))
                    {
                        logger.Warn($"Recorder: {line.Substring(5)}");
                    }
                }
            }
            catch (Exception e)
            {
                logger.Debug($"Recorder reader ended: {e.Message}");
            }

            try { proc.WaitForExit(3000); } catch { }
            try { File.Delete(cfgPath); } catch { }

            lock (gate)
            {
                if (!ReferenceEquals(helper, proc)) return;
                helper = null;

                if (!finished)
                {
                    Fail(error != null ? "Recording failed: " + error : "The recorder stopped unexpectedly (see recording.log in the extension data folder).");
                }
            }
        }

        private void OnFinished(string file, string reason)
        {
            bool feedbackNow;
            lock (gate)
            {
                LastFile = file;
                helper = null;
                feedbackNow = stopFeedbackPending;
                stopFeedbackPending = false;
                SetState(RecordingState.Idle);
            }

            if (feedbackNow || !stopRequestedByUser)
                Feedback?.NotifyRecording(false, currentPad, currentPid);

            string why = reason == "low-disk" ? " (stopped: low disk space)"
                       : reason == "max-length" ? " (stopped: maximum length reached)"
                       : "";
            logger.Info($"Recording saved: {file}{why}");

            if (settings.Settings.RecordNotify)
                Notify($"Recording saved{why}: {Path.GetFileName(file)}", false, () => OpenInExplorer(file));
        }

        #endregion

        #region Stop

        private void BeginStop(uint? padId, bool userInitiated)
        {
            // gate is held by the caller
            if (State != RecordingState.Recording && State != RecordingState.Starting) return;

            stopRequestedByUser = userInitiated;
            SetState(RecordingState.Stopping);

            bool afterFinalize = Feedback?.StopFeedbackAfterFinalize ?? false;
            if (userInitiated)
            {
                if (afterFinalize) stopFeedbackPending = true;          // flash once the file is closed
                else Feedback?.NotifyRecording(false, padId ?? currentPad, currentPid);
            }

            var proc = helper;
            if (proc == null)
            {
                SetState(RecordingState.Idle);
                return;
            }

            try
            {
                proc.StandardInput.WriteLine("STOP");
                proc.StandardInput.Flush();
            }
            catch { }

            // Safety net: the recorder itself waits up to 15 s for FFmpeg
            Task.Run(() =>
            {
                try
                {
                    if (!proc.WaitForExit(30000))
                    {
                        logger.Warn("Recorder did not exit in time, killing it");
                        proc.Kill();
                    }
                }
                catch { }
            });
        }

        #endregion

        #region Helpers

        private void Fail(string message)
        {
            // gate may or may not be held; this only touches simple state
            LastError = message;
            SetState(RecordingState.Idle);
            logger.Warn(message);
            Notify(message, true, null);
        }

        private void Notify(string text, bool error, Action onClick)
        {
            try
            {
                runOnUi(() =>
                {
                    try
                    {
                        api.Notifications.Add(new NotificationMessage(
                            NotificationId + (error ? "_error" : ""), "Playnite Memories: " + text,
                            error ? NotificationType.Error : NotificationType.Info, onClick));
                    }
                    catch (Exception e) { logger.Debug($"Notification failed: {e.Message}"); }
                });
            }
            catch { }
        }

        public static void OpenInExplorer(string file)
        {
            try
            {
                if (File.Exists(file)) Process.Start("explorer.exe", "/select,\"" + file + "\"");
                else if (Directory.Exists(Path.GetDirectoryName(file))) Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(file) + "\"");
            }
            catch { }
        }

        public void Dispose()
        {
            try { StopAndWait(20000); } catch { }
        }

        #endregion
    }
}
