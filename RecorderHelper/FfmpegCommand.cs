using System;
using System.Globalization;
using System.Text;

namespace SharpMemoriesRecorder
{
    /// <summary>
    /// Builds the FFmpeg command line. Pure string logic (no Windows APIs) so it can be unit tested.
    ///
    /// Design notes
    ///  - Video: "ddagrab" (Desktop Duplication, frames stay on the GPU) feeding a hardware H.264
    ///    encoder (NVENC / AMF / QSV): almost no CPU, small GPU cost. x264 is the CPU fallback.
    ///    "gdigrab" is only a fallback for FFmpeg builds without ddagrab.
    ///  - Audio: raw PCM arrives through a named pipe. Its timeline is locked to the wall clock
    ///    starting at T0 and video frames are stamped with the same clock (setpts=RTCTIME-T0), so
    ///    both streams share one time base and stay in sync.
    ///  - Constant frame rate, keyframe every 2 s, fragmented MP4 (a crash or kill leaves a playable file).
    /// </summary>
    internal static class FfmpegCommand
    {
        private static string Inv(int v) => v.ToString(CultureInfo.InvariantCulture);
        private static string Q(string s) => "\"" + s.Replace("\"", "\\\"") + "\"";

        public static string PipePath(string name) => @"\\.\pipe\" + name;

        public static string ClockFilter(long t0) =>
            "setpts=(RTCTIME-" + t0.ToString(CultureInfo.InvariantCulture) + ")/(TB*1000000)";

        public static string Build(RecorderConfig c)
        {
            var sb = new StringBuilder();
            sb.Append("-hide_banner -nostats -loglevel warning -y ");

            bool audio = c.Audio && !string.IsNullOrEmpty(c.PipeName);
            if (audio)
            {
                if (c.AudioOffsetMs != 0)
                    sb.Append("-itsoffset ").Append((c.AudioOffsetMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture)).Append(' ');
                sb.Append("-thread_queue_size 4096 -f ").Append(c.AudioFormat)
                  .Append(" -ar ").Append(Inv(c.AudioRate))
                  .Append(" -ac ").Append(Inv(c.AudioChannels))
                  .Append(" -i ").Append(Q(PipePath(c.PipeName))).Append(' ');
            }

            bool cropped = c.CapW > 0 && c.CapH > 0;
            int srcW = cropped ? c.CapW : c.SrcW;
            int srcH = cropped ? c.CapH : c.SrcH;
            bool scale = c.OutW > 0 && c.OutH > 0 && (c.OutW != srcW || c.OutH != srcH);
            string cursor = c.Cursor ? "1" : "0";

            // ---- video input ----
            if (c.UseDdagrab)
            {
                var opts = new StringBuilder("ddagrab=output_idx=" + Inv(c.OutputIdx) + ":framerate=" + Inv(c.Fps) + ":draw_mouse=" + cursor);
                if (cropped)
                    opts.Append(":offset_x=").Append(Inv(c.CapX)).Append(":offset_y=").Append(Inv(c.CapY))
                        .Append(":video_size=").Append(Inv(c.CapW)).Append('x').Append(Inv(c.CapH));
                opts.Append(',').Append(ClockFilter(c.T0Micros));
                sb.Append("-f lavfi -i ").Append(Q(opts.ToString())).Append(' ');
            }
            else
            {
                sb.Append("-f gdigrab -framerate ").Append(Inv(c.Fps)).Append(" -draw_mouse ").Append(cursor).Append(' ');
                if (cropped)
                    sb.Append("-offset_x ").Append(Inv(c.AbsX)).Append(" -offset_y ").Append(Inv(c.AbsY))
                      .Append(" -video_size ").Append(Inv(c.CapW)).Append('x').Append(Inv(c.CapH)).Append(' ');
                sb.Append("-i desktop ");
            }

            // ---- video filters ----
            string pix = c.Encoder == "x264" ? "yuv420p" : "nv12";
            string vf;
            if (c.UseDdagrab)
            {
                if (!scale && (c.Encoder == "nvenc" || c.Encoder == "amf"))
                    vf = null; // frames go from the GPU straight into the encoder
                else if (!scale && c.Encoder == "qsv")
                    vf = "hwmap=derive_device=qsv,format=qsv";
                else
                    vf = "hwdownload,format=bgra" + (scale ? ",scale=" + Inv(c.OutW) + ":" + Inv(c.OutH) + ":flags=bilinear" : "") + ",format=" + pix;
            }
            else
            {
                vf = ClockFilter(c.T0Micros) + (scale ? ",scale=" + Inv(c.OutW) + ":" + Inv(c.OutH) + ":flags=bilinear" : "") + ",format=" + pix;
            }
            if (vf != null) sb.Append("-vf ").Append(Q(vf)).Append(' ');

            // ---- mapping ----
            if (audio) sb.Append("-map 1:v:0 -map 0:a:0 ");
            else sb.Append("-map 0:v:0 ");

            // ---- video encoder ----
            int gop = Math.Max(1, c.Fps * 2);
            int rate = Math.Max(500, c.BitrateKbps);
            int max = (int)(rate * 1.3);
            int buf = rate * 2;
            switch (c.Encoder)
            {
                case "nvenc":
                    sb.Append("-c:v h264_nvenc -preset p4 -rc vbr -b:v ").Append(Inv(rate)).Append("k -maxrate ").Append(Inv(max))
                      .Append("k -bufsize ").Append(Inv(buf)).Append("k -g ").Append(Inv(gop)).Append(' ');
                    break;
                case "amf":
                    sb.Append("-c:v h264_amf -quality balanced -rc vbr_peak -b:v ").Append(Inv(rate)).Append("k -maxrate ").Append(Inv(max))
                      .Append("k -g ").Append(Inv(gop)).Append(' ');
                    break;
                case "qsv":
                    sb.Append("-c:v h264_qsv -preset medium -b:v ").Append(Inv(rate)).Append("k -maxrate ").Append(Inv(max))
                      .Append("k -g ").Append(Inv(gop)).Append(' ');
                    break;
                default:
                    sb.Append("-c:v libx264 -preset veryfast -b:v ").Append(Inv(rate)).Append("k -maxrate ").Append(Inv(max))
                      .Append("k -bufsize ").Append(Inv(buf)).Append("k -g ").Append(Inv(gop)).Append(" -pix_fmt yuv420p ");
                    if (c.Threads > 0) sb.Append("-threads ").Append(Inv(c.Threads)).Append(' ');
                    break;
            }
            sb.Append("-fps_mode cfr -r ").Append(Inv(c.Fps)).Append(' ');

            // ---- audio encoder ----
            if (audio)
                sb.Append("-c:a aac -b:a ").Append(Inv(c.AudioKbps)).Append("k -ar 48000 -ac 2 ");

            // ---- container ----
            if (c.Container != "mkv")
                sb.Append("-movflags +frag_keyframe+empty_moov+default_base_moof ");

            sb.Append(Q(c.Output));
            return sb.ToString();
        }

        /// <summary>Quick real encode used by the probe: proves that this GPU/driver/encoder really works.</summary>
        public static string ProbeArgs(string encoder, bool ddagrab)
        {
            string src = ddagrab ? "-f lavfi -i ddagrab=framerate=30 " : "-f lavfi -i color=c=black:s=640x360:r=30 ";
            string vf, enc;
            switch (encoder)
            {
                case "nvenc":
                    vf = ddagrab ? "" : "-vf format=nv12 ";
                    enc = "-c:v h264_nvenc";
                    break;
                case "amf":
                    vf = ddagrab ? "" : "-vf format=nv12 ";
                    enc = "-c:v h264_amf";
                    break;
                case "qsv":
                    vf = ddagrab ? "-vf hwmap=derive_device=qsv,format=qsv " : "-vf format=nv12 ";
                    enc = "-c:v h264_qsv";
                    break;
                default:
                    vf = ddagrab ? "-vf hwdownload,format=bgra,format=yuv420p " : "-vf format=yuv420p ";
                    enc = "-c:v libx264 -preset ultrafast";
                    break;
            }
            return "-hide_banner -loglevel error " + src + vf + "-frames:v 8 " + enc + " -f null -";
        }
    }
}
