using System;
using System.IO;

namespace ThockWin.Core.Audio
{
    /// <summary>
    /// Minimal RIFF/WAVE decoder producing interleaved stereo float32.
    /// Supports PCM 8/16/24/32, IEEE float 32/64, WAVE_FORMAT_EXTENSIBLE, mono and stereo.
    /// </summary>
    public static class WavDecoder
    {
        public static PcmSound Decode(string path)
        {
            try
            {
                byte[] b = File.ReadAllBytes(path);
                if (b.Length < 12 ||
                    System.Text.Encoding.ASCII.GetString(b, 0, 4) != "RIFF" ||
                    System.Text.Encoding.ASCII.GetString(b, 8, 4) != "WAVE")
                    return null;

                int p = 12;
                int fmtTag = 0, channels = 0, bits = 0, blockAlign = 0;
                double sampleRate = 0;
                int dataOffset = -1, dataLength = 0;

                while (p + 8 <= b.Length)
                {
                    string id = System.Text.Encoding.ASCII.GetString(b, p, 4);
                    int size = (int)BitConverter.ToUInt32(b, p + 4);
                    int body = p + 8;
                    if (id == "fmt ")
                    {
                        fmtTag = BitConverter.ToUInt16(b, body);
                        channels = BitConverter.ToUInt16(b, body + 2);
                        sampleRate = BitConverter.ToUInt32(b, body + 4);
                        blockAlign = BitConverter.ToUInt16(b, body + 12);
                        bits = BitConverter.ToUInt16(b, body + 14);
                        if (fmtTag == 0xFFFE && size >= 40)
                        {
                            // subformat GUID first 2 bytes are the actual format tag
                            fmtTag = BitConverter.ToUInt16(b, body + 24);
                        }
                    }
                    else if (id == "data")
                    {
                        dataOffset = body;
                        dataLength = Math.Min(size, b.Length - body);
                    }
                    p = body + size + (size & 1);
                }

                if (dataOffset < 0 || fmtTag == 0 || channels < 1 || bits <= 0) return null;

                int bytesPerSample = bits / 8;
                if (bytesPerSample < 1) return null;
                int frameBytes = blockAlign > 0 ? blockAlign : bytesPerSample * channels;
                if (frameBytes < bytesPerSample) return null;
                int frames = dataLength / frameBytes;
                var data = new float[frames * 2];

                for (int i = 0; i < frames; i++)
                {
                    int off = dataOffset + i * frameBytes;
                    float l = ReadSample(b, off, fmtTag, bits);
                    float r = channels >= 2 ? ReadSample(b, off + bytesPerSample, fmtTag, bits) : l;
                    data[i * 2] = l;
                    data[i * 2 + 1] = r;
                }
                return new PcmSound(data, frames, sampleRate, Path.GetFileName(path));
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static float ReadSample(byte[] b, int off, int fmtTag, int bits)
        {
            if (fmtTag == 3)
            {
                if (bits == 32) return BitConverter.ToSingle(b, off);
                if (bits == 64) return (float)BitConverter.ToDouble(b, off);
                return 0f;
            }
            // PCM integer
            switch (bits)
            {
                case 8: return (b[off] - 128) / 128f;
                case 16: return BitConverter.ToInt16(b, off) / 32768f;
                case 24:
                    {
                        int v = b[off] | (b[off + 1] << 8) | (b[off + 2] << 16);
                        if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
                        return v / 8388608f;
                    }
                case 32: return BitConverter.ToInt32(b, off) / 2147483648f;
                default: return 0f;
            }
        }
    }
}
