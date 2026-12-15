using Playnite.SDK;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SharpMemories
{
    public class ProbeResult
    {
        public bool Ddagrab { get; set; }
        public Dictionary<string, bool> Encoders { get; } = new Dictionary<string, bool>();

        /// <summary>Hardware first (lowest impact on the game), CPU last.</summary>
        public string Best
        {
            get
            {
                foreach (var e in new[] { "nvenc", "amf", "qsv", "x264" })
                    if (Encoders.TryGetValue(e, out bool ok) && ok) return e;
                return "x264";
            }
        }

        public bool Works(string encoder) => Encoders.TryGetValue(encoder, out bool ok) && ok;

        public string ToSummary() =>
            "ddagrab=" + (Ddagrab ? 1 : 0) + ";" + string.Join(";", Encoders.Select(kv => kv.Key + "=" + (kv.Value ? 1 : 0)));

        public static ProbeResult FromSummary(string summary)
        {
            var r = new ProbeResult();
            if (string.IsNullOrWhiteSpace(summary)) return r;
            foreach (var part in summary.Split(';'))
            {
                var kv = part.Split('=');
                if (kv.Length != 2) continue;
                bool v = kv[1] == "1";
                if (kv[0] == "ddagrab") r.Ddagrab = v;
                else r.Encoders[kv[0]] = v;
            }
            return r;
        }

        public string ToDisplay()
        {
            if (Encoders.Count == 0) return "Not detected yet.";
            var ok = Encoders.Where(kv => kv.Value).Select(kv => EncoderName(kv.Key)).ToList();
            return "Usable encoders: " + (ok.Count > 0 ? string.Join(", ", ok) : "none") +
                   ".  GPU capture (ddagrab): " + (Ddagrab ? "yes" : "no (slower fallback)") + ".  Auto picks: " + EncoderName(Best) + ".";
        }

        public static string EncoderName(string e) =>
            e == "nvenc" ? "NVIDIA NVENC" : e == "amf" ? "AMD AMF" : e == "qsv" ? "Intel Quick Sync" : "CPU (x264)";
    }

    /// <summary>
    /// Finds, downloads and probes FFmpeg. FFmpeg is not bundled (about 90 MB): it is downloaded once,
    /// on request, from a pinned release and verified with SHA-256.
    /// </summary>
    public class FfmpegManager
    {
        private static readonly ILogger logger = LogManager.GetLogger();

        // Gyan.dev "essentials" build 7.1.1: has ddagrab, NVENC, AMF, QSV and x264.
        public const string DownloadUrl = "https://github.com/GyanD/codexffmpeg/releases/download/7.1.1/ffmpeg-7.1.1-essentials_build.zip";
        public const string DownloadSha256 = "04861d3339c5ebe38b56c19a15cf2c0cc97f5de4fa8910e4d47e5e6404e4a2d4";

        private readonly string dataDir;

        public FfmpegManager(string pluginDataDir)
        {
            dataDir = pluginDataDir;
        }

        public string BundledPath => Path.Combine(dataDir, "ffmpeg", "ffmpeg.exe");

        public string RecorderExe => Path.Combine(GamepadInputManager.PluginDirectory, "SharpMemoriesRecorder.exe");

        public string LogPath => Path.Combine(dataDir, "recording.log");

        /// <summary>Custom path from the settings, then the downloaded copy, then PATH.</summary>
        public string Find(string customPath)
        {
            try
            {
                var custom = PathVariables.Expand(customPath);
                if (!string.IsNullOrWhiteSpace(custom) && File.Exists(custom)) return custom;
                if (File.Exists(BundledPath)) return BundledPath;

                foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    try
                    {
                        var candidate = Path.Combine(dir.Trim().Trim('"'), "ffmpeg.exe");
                        if (File.Exists(candidate)) return candidate;
                    }
                    catch { }
                }
            }
            catch (Exception e)
            {
                logger.Debug($"FFmpeg lookup failed: {e.Message}");
            }
            return null;
        }

        public static string Stamp(string ffmpegPath)
        {
            try
            {
                var fi = new FileInfo(ffmpegPath);
                return ffmpegPath + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
            }
            catch { return ffmpegPath; }
        }

        public async Task<string> DownloadAsync(Action<string> progress, CancellationToken ct)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
            Directory.CreateDirectory(Path.GetDirectoryName(BundledPath));
            var zipPath = Path.Combine(dataDir, "ffmpeg_download.zip");

            try
            {
                var req = (HttpWebRequest)WebRequest.Create(DownloadUrl);
                req.UserAgent = "PlayniteMemories-ReFixed";
                req.AllowAutoRedirect = true;

                string hash;
                using (var resp = await req.GetResponseAsync())
                using (var input = resp.GetResponseStream())
                using (var file = File.Create(zipPath))
                using (var sha = SHA256.Create())
                {
                    long total = resp.ContentLength;
                    long done = 0;
                    int lastPct = -1;
                    var buf = new byte[81920];
                    int n;
                    while ((n = await input.ReadAsync(buf, 0, buf.Length, ct)) > 0)
                    {
                        file.Write(buf, 0, n);
                        sha.TransformBlock(buf, 0, n, null, 0);
                        done += n;
                        int pct = total > 0 ? (int)(done * 100 / total) : 0;
                        if (pct != lastPct)
                        {
                            lastPct = pct;
                            progress?.Invoke($"Downloading FFmpeg... {pct}%  ({done / 1048576} / {Math.Max(total, 1) / 1048576} MB)");
                        }
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    hash = string.Concat(sha.Hash.Select(b => b.ToString("x2")));
                }

                if (!string.Equals(hash, DownloadSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The downloaded file is corrupted or was changed (SHA-256 mismatch).");

                progress?.Invoke("Extracting FFmpeg...");
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase));
                    if (entry == null) throw new FileNotFoundException("ffmpeg.exe was not found inside the download.");
                    entry.ExtractToFile(BundledPath, true);
                }

                logger.Info($"FFmpeg installed at {BundledPath}");
                return BundledPath;
            }
            finally
            {
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            }
        }

        public void DeleteBundled()
        {
            try
            {
                var dir = Path.GetDirectoryName(BundledPath);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch (Exception e) { logger.Warn($"Could not remove FFmpeg: {e.Message}"); }
        }

        /// <summary>
        /// Runs real test encodes (in the recorder helper) to learn which encoders work on this PC.
        /// Takes a few seconds; call it in the background.
        /// </summary>
        public ProbeResult Probe(string ffmpegPath)
        {
            var result = new ProbeResult();
            var cfg = Path.Combine(Path.GetTempPath(), "sm_probe_" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                File.WriteAllText(cfg, "mode=probe\nffmpeg=" + ffmpegPath + "\n", new UTF8Encoding(false));
                var psi = new ProcessStartInfo(RecorderExe, "\"" + cfg + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = new UTF8Encoding(false)
                };

                using (var p = Process.Start(psi))
                {
                    var killer = Task.Run(() => { if (!p.WaitForExit(180000)) { try { p.Kill(); } catch { } } });
                    string line;
                    while ((line = p.StandardOutput.ReadLine()) != null)
                    {
                        if (line.StartsWith("PROBE ddagrab=")) result.Ddagrab = line.EndsWith("=1");
                        else if (line.StartsWith("PROBE enc="))
                        {
                            var parts = line.Substring("PROBE enc=".Length).Split(' ');
                            if (parts.Length == 2) result.Encoders[parts[0]] = parts[1] == "ok=1";
                        }
                        else if (line == "PROBE_DONE") break;
                    }
                    p.WaitForExit(5000);
                }
                logger.Info("FFmpeg probe: " + result.ToSummary());
            }
            catch (Exception e)
            {
                logger.Error(e, "FFmpeg probe failed");
            }
            finally
            {
                try { File.Delete(cfg); } catch { }
            }
            return result;
        }
    }
}
