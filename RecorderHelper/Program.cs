using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SharpMemoriesRecorder
{
    /// <summary>
    /// Out-of-process screen recorder for the SharpMemories Playnite plugin.
    /// It runs FFmpeg (GPU capture + hardware encoder) and feeds it the system audio, so nothing heavy
    /// ever runs inside Playnite.
    ///
    /// Argument: path of a key=value config file (see RecorderConfig).
    /// Events on stdout (one line each):
    ///   READY | STARTED path | STOPPED path|reason | ERR message | INFO message | PROBE key=value ... | PROBE_DONE
    /// Commands on stdin: STOP   (stdin closing also stops and finalizes the file)
    /// </summary>
    internal static class Program
    {
        private static readonly object outLock = new object();
        private static TextWriter output;
        private static volatile bool stopRequested;

        private static void Send(string line)
        {
            lock (outLock)
            {
                output.WriteLine(line.Replace('\r', ' ').Replace('\n', ' '));
            }
        }

        private static int Main(string[] args)
        {
            output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            try
            {
                if (args.Length < 1 || !File.Exists(args[0]))
                {
                    Send("ERR config file missing");
                    return 2;
                }

                var cfg = RecorderConfig.Load(args[0]);
                return cfg.Mode == "probe" ? RunProbe(cfg) : RunRecord(cfg);
            }
            catch (Exception e)
            {
                Send("ERR " + e.Message);
                return 1;
            }
        }

        #region Probe

        private static bool RunFfmpeg(string exe, string arguments, int timeoutMs, out string stderr)
        {
            stderr = "";
            var psi = new ProcessStartInfo(exe, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            };
            using (var p = Process.Start(psi))
            {
                var sb = new StringBuilder();
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
                p.OutputDataReceived += (s, e) => { };
                p.BeginErrorReadLine();
                p.BeginOutputReadLine();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    stderr = "timeout";
                    return false;
                }
                p.WaitForExit();
                stderr = sb.ToString();
                return p.ExitCode == 0;
            }
        }

        private static int RunProbe(RecorderConfig cfg)
        {
            string err;
            RunFfmpeg(cfg.Ffmpeg, "-hide_banner -version", 10000, out err);

            string filters;
            bool ddagrab = false;
            {
                var psi = new ProcessStartInfo(cfg.Ffmpeg, "-hide_banner -filters")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var p = Process.Start(psi))
                {
                    filters = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(10000);
                }
                ddagrab = filters.Contains(" ddagrab ");
            }
            Send("PROBE ddagrab=" + (ddagrab ? 1 : 0));

            foreach (var enc in new[] { "nvenc", "amf", "qsv", "x264" })
            {
                bool ok = RunFfmpeg(cfg.Ffmpeg, FfmpegCommand.ProbeArgs(enc, ddagrab), 25000, out err);
                Send("PROBE enc=" + enc + " ok=" + (ok ? 1 : 0));
            }
            Send("PROBE_DONE");
            return 0;
        }

        #endregion

        #region Recording

        [DllImport("kernel32.dll")]
        private static extern void GetSystemTimePreciseAsFileTime(out long fileTime);

        private static long NowUnixMicros()
        {
            try
            {
                long ft;
                GetSystemTimePreciseAsFileTime(out ft);
                return (ft - 116444736000000000L) / 10;
            }
            catch
            {
                return (DateTime.UtcNow.Ticks - 621355968000000000L) / 10;
            }
        }

        private static bool ParentAlive(int pid)
        {
            if (pid <= 0) return true;
            try { using (var p = Process.GetProcessById(pid)) return !p.HasExited; }
            catch { return false; }
        }

        private static int RunRecord(RecorderConfig cfg)
        {
            if (!File.Exists(cfg.Ffmpeg)) { Send("ERR FFmpeg not found: " + cfg.Ffmpeg); return 2; }
            Directory.CreateDirectory(Path.GetDirectoryName(cfg.Output));

            Send("READY");

            // stdin: STOP command, or EOF when the plugin went away
            var stdinThread = new Thread(() =>
            {
                try
                {
                    string line;
                    while ((line = Console.In.ReadLine()) != null)
                    {
                        if (line.Trim() == "STOP") break;
                    }
                }
                catch { }
                stopRequested = true;
            }) { IsBackground = true, Name = "stdin" };
            stdinThread.Start();

            // ---- audio device ----
            WasapiLoopback loop = null;
            NamedPipeServerStream pipe = null;
            if (cfg.Audio)
            {
                try
                {
                    loop = new WasapiLoopback();
                    loop.Open();
                    cfg.AudioRate = loop.SampleRate;
                    cfg.AudioChannels = loop.Channels;
                    cfg.AudioFormat = loop.IsFloat ? "f32le" : "s16le";
                    cfg.PipeName = "sm_audio_" + Guid.NewGuid().ToString("N");
                    pipe = new NamedPipeServerStream(cfg.PipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 65536);
                }
                catch (Exception e)
                {
                    Send("INFO audio unavailable, recording video only: " + e.Message);
                    try { loop?.Dispose(); } catch { }
                    loop = null;
                    cfg.Audio = false;
                    cfg.PipeName = "";
                }
            }

            // ---- shared clock: video frames and audio samples both count from here ----
            var clock = Stopwatch.StartNew();
            cfg.T0Micros = NowUnixMicros();

            var arguments = FfmpegCommand.Build(cfg);
            if (!string.IsNullOrEmpty(cfg.LogPath))
            {
                try { File.WriteAllText(cfg.LogPath, "ffmpeg " + arguments + Environment.NewLine + Environment.NewLine); } catch { }
            }

            var tail = new Queue<string>();
            Process ff;
            try
            {
                var psi = new ProcessStartInfo(cfg.Ffmpeg, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardError = true,
                    StandardErrorEncoding = Encoding.UTF8
                };
                ff = Process.Start(psi);
            }
            catch (Exception e)
            {
                Send("ERR Could not start FFmpeg: " + e.Message);
                return 3;
            }

            ff.ErrorDataReceived += (s, e) =>
            {
                if (e.Data == null) return;
                lock (tail)
                {
                    tail.Enqueue(e.Data);
                    while (tail.Count > 25) tail.Dequeue();
                }
                if (!string.IsNullOrEmpty(cfg.LogPath))
                {
                    try { File.AppendAllText(cfg.LogPath, e.Data + Environment.NewLine); } catch { }
                }
            };
            ff.BeginErrorReadLine();

            if (cfg.LowPriority)
            {
                try { ff.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
            }

            // ---- audio feeder ----
            bool pipeConnected = false;
            volatile_bool stopAudio = new volatile_bool();
            Thread audioThread = null;
            if (cfg.Audio && loop != null && pipe != null)
            {
                var l = loop;
                var pp = pipe;
                audioThread = new Thread(() =>
                {
                    try
                    {
                        pp.WaitForConnection(); // FFmpeg opens the pipe as its first input
                        pipeConnected = true;
                        l.Start();

                        int bpf = l.BytesPerFrame;
                        int rate = l.SampleRate;
                        long written = 0;
                        var zeros = new byte[rate / 10 * bpf];

                        while (!stopAudio.Value)
                        {
                            int frames;
                            byte[] data = l.ReadAll(out frames);

                            long target = (long)(clock.Elapsed.TotalSeconds * rate);
                            long deficit = target - written - frames;

                            if (deficit > rate / 50)
                            {
                                // nothing is playing (or the pipe was busy): keep the timeline continuous with silence
                                while (deficit > 0 && !stopAudio.Value)
                                {
                                    int chunk = (int)Math.Min(deficit, rate / 10);
                                    pp.Write(zeros, 0, chunk * bpf);
                                    written += chunk;
                                    deficit -= chunk;
                                }
                            }
                            else if (deficit < -rate / 5)
                            {
                                data = null; // audio clock ran ahead of the wall clock: drop to re-sync
                                frames = 0;
                            }

                            if (data != null)
                            {
                                pp.Write(data, 0, frames * bpf);
                                written += frames;
                            }

                            Thread.Sleep(5);
                        }
                    }
                    catch (Exception)
                    {
                        // FFmpeg closed the pipe (finished or crashed): handled by the main loop
                    }
                }) { IsBackground = true, Name = "audio" };
                audioThread.Start();
            }

            // ---- supervise ----
            bool started = false;
            string reason = "user";
            var lastParent = DateTime.UtcNow;
            var lastDisk = DateTime.UtcNow;

            while (true)
            {
                if (stopRequested) break;

                if (ff.HasExited)
                {
                    reason = "exited";
                    break;
                }

                if (!started && clock.Elapsed.TotalSeconds > 1.5 && (!cfg.Audio || pipeConnected))
                {
                    long len = 0;
                    try { len = new FileInfo(cfg.Output).Length; } catch { }
                    if (len > 0)
                    {
                        started = true;
                        Send("STARTED " + cfg.Output);
                    }
                }

                var now = DateTime.UtcNow;
                if ((now - lastParent).TotalSeconds >= 2)
                {
                    lastParent = now;
                    if (!ParentAlive(cfg.ParentPid)) { reason = "playnite-closed"; break; }
                }

                if ((now - lastDisk).TotalSeconds >= 5)
                {
                    lastDisk = now;
                    try
                    {
                        var root = Path.GetPathRoot(Path.GetFullPath(cfg.Output));
                        var drive = new DriveInfo(root);
                        if (cfg.MinFreeMb > 0 && drive.AvailableFreeSpace < (long)cfg.MinFreeMb * 1024 * 1024)
                        {
                            Send("INFO Low disk space, stopping the recording");
                            reason = "low-disk";
                            break;
                        }
                    }
                    catch { }
                }

                if (cfg.MaxMinutes > 0 && clock.Elapsed.TotalMinutes >= cfg.MaxMinutes)
                {
                    reason = "max-length";
                    break;
                }

                Thread.Sleep(200);
            }

            // ---- finish: ask FFmpeg to finalize the file ----
            bool crashed = ff.HasExited && reason == "exited";
            if (!ff.HasExited)
            {
                try
                {
                    ff.StandardInput.WriteLine("q");
                    ff.StandardInput.Flush();
                }
                catch { }
                if (!ff.WaitForExit(15000))
                {
                    try { ff.Kill(); } catch { }
                }
            }
            ff.WaitForExit(2000);

            stopAudio.Value = true;
            try { pipe?.Dispose(); } catch { }
            try { audioThread?.Join(1500); } catch { }
            try { loop?.Dispose(); } catch { }

            long size = 0;
            try { size = new FileInfo(cfg.Output).Length; } catch { }

            if (crashed && !started)
            {
                string msg;
                lock (tail) msg = string.Join(" | ", tail.ToArray());
                Send("ERR FFmpeg stopped unexpectedly: " + (string.IsNullOrEmpty(msg) ? "exit code " + ff.ExitCode : msg));
                return 4;
            }

            if (size > 0) Send("STOPPED " + cfg.Output + "|" + reason);
            else Send("ERR No video was written");
            return 0;
        }

        private class volatile_bool
        {
            private volatile bool v;
            public bool Value { get { return v; } set { v = value; } }
        }

        #endregion
    }
}
