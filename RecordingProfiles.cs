using System;

namespace SharpMemories
{
    public class RecordingProfile
    {
        public int Fps { get; set; }
        public int OutW { get; set; }
        public int OutH { get; set; }
        public int BitrateKbps { get; set; }
    }

    /// <summary>
    /// Quality presets modelled on what streaming/recording software uses by default
    /// (YouTube / OBS recommendations for H.264):
    ///   Low      - 30 fps,  6 Mbps  @1080p  (smallest files, lightest on the machine)
    ///   Standard - 60 fps, 12 Mbps  @1080p  (YouTube 1080p60 recommendation)  [default]
    ///   High     - 60 fps, 20 Mbps  @1080p  (very clean, big files)
    /// Bitrate scales with the number of pixels, so 1440p / 4K get proportionally more.
    /// The resolution is the monitor's own unless a target height is chosen: not scaling keeps
    /// the whole pipeline on the GPU, which is the cheapest option for the game.
    /// </summary>
    public static class RecordingProfiles
    {
        public static RecordingProfile Resolve(string preset, int customFps, int targetHeight, int customBitrateKbps, int srcW, int srcH)
        {
            int fps, baseKbps;
            switch ((preset ?? "standard").ToLowerInvariant())
            {
                case "low": fps = 30; baseKbps = 6000; break;
                case "high": fps = 60; baseKbps = 20000; break;
                case "custom": fps = customFps; baseKbps = 12000; break;
                default: fps = 60; baseKbps = 12000; break;
            }
            fps = Math.Max(10, Math.Min(144, fps));

            if (srcW < 2) srcW = 1920;
            if (srcH < 2) srcH = 1080;

            int outH = srcH, outW = srcW;
            if (targetHeight > 0 && targetHeight < srcH)
            {
                outH = targetHeight;
                outW = (int)Math.Round(srcW * (double)targetHeight / srcH);
            }
            outW = Even(outW);
            outH = Even(outH);

            int bitrate;
            if (string.Equals(preset, "custom", StringComparison.OrdinalIgnoreCase) && customBitrateKbps > 0)
            {
                bitrate = customBitrateKbps;
            }
            else
            {
                double scale = (outW * (double)outH) / (1920.0 * 1080.0);
                bitrate = (int)Math.Round(baseKbps * scale);
            }
            bitrate = Math.Max(1500, Math.Min(80000, bitrate));

            return new RecordingProfile { Fps = fps, OutW = outW, OutH = outH, BitrateKbps = bitrate };
        }

        public static int Even(int v) => Math.Max(2, v & ~1);
    }
}
