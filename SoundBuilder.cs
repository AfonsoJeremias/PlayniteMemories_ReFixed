using System;
using System.IO;

namespace SharpMemories
{
    /// <summary>
    /// Builds in-memory WAV data so the screenshot sound can have an adjustable volume
    /// (System.Media.SoundPlayer has no volume control) and plays with no disk access.
    /// </summary>
    public static class SoundBuilder
    {
        private const int SampleRate = 44100;

        /// <summary>A short synthesized camera-shutter click (16-bit mono PCM).</summary>
        public static byte[] BuildShutter(int volumePercent)
        {
            double gain = Math.Max(0, Math.Min(100, volumePercent)) / 100.0 * 0.85;
            int total = (int)(SampleRate * 0.17);
            var samples = new short[total];
            var rnd = new Random(1234); // fixed seed: identical sound every time

            for (int i = 0; i < total; i++)
            {
                double t = i / (double)SampleRate;
                double v = 0;

                // first click (shutter opening)
                v += (rnd.NextDouble() * 2 - 1) * Math.Exp(-t * 95) * 0.8;
                v += Math.Sin(2 * Math.PI * 2100 * t) * Math.Exp(-t * 70) * 0.45;

                // second click (shutter closing), softer and lower
                double t2 = t - 0.065;
                if (t2 >= 0)
                {
                    v += (rnd.NextDouble() * 2 - 1) * Math.Exp(-t2 * 80) * 0.55;
                    v += Math.Sin(2 * Math.PI * 1400 * t2) * Math.Exp(-t2 * 60) * 0.4;
                }

                v = Math.Max(-1, Math.Min(1, v)) * gain;
                samples[i] = (short)(v * short.MaxValue);
            }

            return WrapPcm16(samples, SampleRate, 1);
        }

        /// <summary>
        /// Returns the WAV scaled to the requested volume. Only 16-bit PCM WAV can be scaled;
        /// returns false for anything else (the caller then plays the file through MediaPlayer).
        /// </summary>
        public static bool TryScaleWav(byte[] wav, int volumePercent, out byte[] scaled)
        {
            scaled = null;
            try
            {
                if (wav == null || wav.Length < 44) return false;
                if (!Tag(wav, 0, "RIFF") || !Tag(wav, 8, "WAVE")) return false;

                int pos = 12;
                int dataPos = -1, dataLen = 0;
                int format = 0, bits = 0;
                while (pos + 8 <= wav.Length)
                {
                    int size = BitConverter.ToInt32(wav, pos + 4);
                    if (size < 0) return false;
                    if (Tag(wav, pos, "fmt ") && pos + 8 + 16 <= wav.Length)
                    {
                        format = BitConverter.ToInt16(wav, pos + 8);
                        bits = BitConverter.ToInt16(wav, pos + 8 + 14);
                    }
                    else if (Tag(wav, pos, "data"))
                    {
                        dataPos = pos + 8;
                        dataLen = Math.Min(size, wav.Length - dataPos);
                        break;
                    }
                    pos += 8 + size + (size & 1);
                }

                if (dataPos < 0 || format != 1 || bits != 16) return false;

                scaled = (byte[])wav.Clone();
                double gain = Math.Max(0, Math.Min(100, volumePercent)) / 100.0;
                if (Math.Abs(gain - 1.0) < 0.001) return true;

                for (int i = dataPos; i + 1 < dataPos + dataLen; i += 2)
                {
                    int s = (short)(scaled[i] | (scaled[i + 1] << 8));
                    s = (int)Math.Round(s * gain);
                    scaled[i] = (byte)(s & 0xFF);
                    scaled[i + 1] = (byte)((s >> 8) & 0xFF);
                }
                return true;
            }
            catch
            {
                scaled = null;
                return false;
            }
        }

        private static bool Tag(byte[] b, int offset, string tag)
        {
            if (offset + 4 > b.Length) return false;
            for (int i = 0; i < 4; i++)
                if (b[offset + i] != (byte)tag[i]) return false;
            return true;
        }

        private static byte[] WrapPcm16(short[] samples, int sampleRate, short channels)
        {
            int dataLen = samples.Length * 2;
            using (var ms = new MemoryStream(44 + dataLen))
            using (var w = new BinaryWriter(ms))
            {
                w.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' });
                w.Write(36 + dataLen);
                w.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' });
                w.Write(new[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write(channels);
                w.Write(sampleRate);
                w.Write(sampleRate * channels * 2);
                w.Write((short)(channels * 2));
                w.Write((short)16);
                w.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' });
                w.Write(dataLen);
                foreach (var s in samples) w.Write(s);
                w.Flush();
                return ms.ToArray();
            }
        }
    }
}
