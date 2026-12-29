using System;

namespace ThockWin.Core.Audio
{
    /// <summary>
    /// Cubic (Catmull-Rom) interpolation playback, port of Thock's Resampler.swift.
    /// Keeps fractional phase between calls so a voice can span render buffers.
    /// </summary>
    public static class Resampler
    {
        private static float Interpolate(float before, float from, float to, float after, float fraction)
        {
            float c1 = 0.5f * (to - before);
            float c2 = before - 2.5f * from + 2f * to - 0.5f * after;
            float c3 = 0.5f * (after - before) + 1.5f * (from - to);
            return ((c3 * fraction + c2) * fraction + c1) * fraction + from;
        }

        /// <summary>
        /// Mixes a stereo source into a stereo output at `rate` source frames per output frame.
        /// Returns number of output frames written; advances `position`.
        /// </summary>
        public static int Mix(PcmSound sound, ref double position, double rate,
            float[] outData, int outFrames, float gainLeft, float gainRight)
        {
            float[] src = sound.Data;
            int frameCount = sound.FrameCount;
            if (frameCount <= 0 || position >= frameCount) return 0;

            // Unity rate on a whole frame: plain scaled copy (matches original fast path)
            if (rate == 1.0 && position == Math.Floor(position))
            {
                int start = (int)position;
                int count = Math.Min(outFrames, frameCount - start);
                int s = start * 2;
                for (int i = 0; i < count; i++)
                {
                    outData[i * 2] += src[s] * gainLeft;
                    outData[i * 2 + 1] += src[s + 1] * gainRight;
                    s += 2;
                }
                position += count;
                return count;
            }

            int last = frameCount - 1;
            double pos = position;
            int written = 0;
            while (written < outFrames)
            {
                int frame = (int)pos;
                if (frame >= frameCount) break;
                float fraction = frame == last ? 0f : (float)(pos - frame);
                int before = Math.Max(frame - 1, 0) * 2;
                int a = frame * 2;
                int b = Math.Min(frame + 1, last) * 2;
                int after = Math.Min(frame + 2, last) * 2;

                float l = Interpolate(src[before], src[a], src[b], src[after], fraction);
                float r = Interpolate(src[before + 1], src[a + 1], src[b + 1], src[after + 1], fraction);
                outData[written * 2] += l * gainLeft;
                outData[written * 2 + 1] += r * gainRight;
                pos += rate;
                written++;
            }
            position = pos;
            return written;
        }
    }
}
