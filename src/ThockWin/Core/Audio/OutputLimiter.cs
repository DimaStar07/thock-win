using System;

namespace ThockWin.Core.Audio
{
    /// <summary>Port of Thock's OutputLimiter.swift (soften loud peaks).</summary>
    public static class OutputLimiter
    {
        public const float Threshold = 0.7f;

        public static void Apply(float[] buffer, int sampleCount, bool softClippingEnabled)
        {
            float headroom = 1f - Threshold;
            for (int i = 0; i < sampleCount; i++)
            {
                float sample = buffer[i];
                if (float.IsNaN(sample) || float.IsInfinity(sample))
                {
                    buffer[i] = 0f;
                    continue;
                }
                if (!softClippingEnabled) continue;
                float magnitude = Math.Abs(sample);
                if (magnitude <= Threshold) continue;
                float excess = magnitude - Threshold;
                float limited = Threshold + headroom * (excess / (excess + headroom));
                buffer[i] = sample < 0 ? -limited : limited;
            }
        }
    }
}
