using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace SharpMemoriesRecorder
{
    /// <summary>
    /// Settings handed over by the plugin as a small key=value file (first command line argument).
    /// </summary>
    internal class RecorderConfig
    {
        public string Mode = "record";            // record | probe
        public string Ffmpeg = "ffmpeg.exe";
        public string Output = "";
        public string LogPath = "";
        public int ParentPid;

        // video
        public int Fps = 60;
        public int SrcW, SrcH;                    // size of the captured area (monitor or region)
        public int OutW, OutH;                    // output size (even numbers)
        public int OutputIdx;                     // DXGI output index (ddagrab)
        public int CapX, CapY, CapW, CapH;        // capture region relative to the monitor (CapW/H = 0: whole monitor)
        public int AbsX, AbsY;                    // same region in desktop coordinates (gdigrab fallback)
        public bool UseDdagrab = true;
        public string Encoder = "x264";           // nvenc | amf | qsv | x264
        public int BitrateKbps = 12000;
        public string Container = "mp4";          // mp4 | mkv
        public bool Cursor;
        public int Threads;                       // x264 only, 0 = auto

        // audio (rate/channels/format are filled in once the loopback device is opened)
        public bool Audio = true;
        public int AudioKbps = 160;
        public int AudioOffsetMs;
        public int AudioRate = 48000;
        public int AudioChannels = 2;
        public string AudioFormat = "f32le";      // f32le | s16le
        public string PipeName = "";

        // safety / performance
        public bool LowPriority = true;
        public int MaxMinutes;                    // 0 = unlimited
        public int MinFreeMb = 1000;
        public long T0Micros;                     // common clock origin (unix epoch, microseconds)

        public static RecorderConfig Load(string path)
        {
            var c = new RecorderConfig();
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                c.Set(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
            }
            return c;
        }

        private static int I(string v) { int r; return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out r) ? r : 0; }
        private static bool B(string v) { return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); }

        public void Set(string key, string v)
        {
            switch (key.ToLowerInvariant())
            {
                case "mode": Mode = v; break;
                case "ffmpeg": Ffmpeg = v; break;
                case "output": Output = v; break;
                case "logpath": LogPath = v; break;
                case "parentpid": ParentPid = I(v); break;
                case "fps": Fps = Math.Max(1, I(v)); break;
                case "srcw": SrcW = I(v); break;
                case "srch": SrcH = I(v); break;
                case "outw": OutW = I(v); break;
                case "outh": OutH = I(v); break;
                case "outputidx": OutputIdx = Math.Max(0, I(v)); break;
                case "capx": CapX = I(v); break;
                case "capy": CapY = I(v); break;
                case "capw": CapW = I(v); break;
                case "caph": CapH = I(v); break;
                case "absx": AbsX = I(v); break;
                case "absy": AbsY = I(v); break;
                case "useddagrab": UseDdagrab = B(v); break;
                case "encoder": Encoder = v.ToLowerInvariant(); break;
                case "bitratekbps": BitrateKbps = Math.Max(500, I(v)); break;
                case "container": Container = v.ToLowerInvariant(); break;
                case "cursor": Cursor = B(v); break;
                case "threads": Threads = Math.Max(0, I(v)); break;
                case "audio": Audio = B(v); break;
                case "audiokbps": AudioKbps = Math.Max(32, I(v)); break;
                case "audiooffsetms": AudioOffsetMs = I(v); break;
                case "lowpriority": LowPriority = B(v); break;
                case "maxminutes": MaxMinutes = Math.Max(0, I(v)); break;
                case "minfreemb": MinFreeMb = Math.Max(0, I(v)); break;
            }
        }
    }
}
