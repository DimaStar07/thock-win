using System;
using System.IO;
using NAudio.Wave;

namespace ThockWin.Core.Audio
{
    /// <summary>
    /// Decoded stereo PCM in float32. Mirrors Thock's SoundManager.PCMSound:
    /// interleaved stereo data plus the sample rate it was recorded at.
    /// </summary>
    public sealed class PcmSound
    {
        public float[] Data { get; }       // interleaved L,R
        public int FrameCount { get; }
        public double SampleRate { get; }
        public string Name { get; }

        public PcmSound(float[] data, int frameCount, double sampleRate, string name = null)
        {
            Data = data;
            FrameCount = frameCount;
            SampleRate = sampleRate;
            Name = name;
        }

        /// <summary>Decodes a wav/mp3/other file to interleaved stereo float32.</summary>
        public static PcmSound Load(string path)
        {
            // WAV files: decode directly (fast, no MediaFoundation, handles all pack formats).
            if (string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase))
            {
                var wav = WavDecoder.Decode(path);
                if (wav != null) return wav;
            }
            try
            {
                // AudioFileReader decodes wav/mp3/aiff/flac and converts to IEEE float stereo.
                using (var reader = new AudioFileReader(path))
                {
                    int channels = reader.WaveFormat.Channels;
                    double sr = reader.WaveFormat.SampleRate;
                    var buf = new float[4096];
                    var list = new System.Collections.Generic.List<float>();
                    int read;
                    while ((read = reader.Read(buf, 0, buf.Length)) > 0)
                    {
                        list.AddRange(new ArraySegment<float>(buf, 0, read));
                    }
                    int frames = channels > 0 ? list.Count / channels : 0;
                    var data = new float[frames * 2];
                    if (channels == 1)
                    {
                        for (int i = 0; i < frames; i++)
                        {
                            data[i * 2] = list[i];
                            data[i * 2 + 1] = list[i];
                        }
                    }
                    else if (channels >= 2)
                    {
                        for (int i = 0; i < frames; i++)
                        {
                            data[i * 2] = list[i * channels];
                            data[i * 2 + 1] = list[i * channels + 1];
                        }
                    }
                    return new PcmSound(data, frames, sr, Path.GetFileName(path));
                }
            }
            catch (Exception)
            {
                // Fall back to raw WAV parser (handles odd headers AudioFileReader rejects)
                return WavDecoder.Decode(path);
            }
        }
    }
}
