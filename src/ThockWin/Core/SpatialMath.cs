using System;

namespace ThockWin.Core
{
    /// <summary>
    /// Port of Thock's SpatialMath.panGains + KeyLayout positions (Windows VK edition).
    /// Gives each key a gentle stereo position based on where it sits on the keyboard,
    /// and mouse clicks a position based on the cursor across the desktop.
    /// </summary>
    public static class SpatialMath
    {
        public const float SpeakerWidth = 0.6f;
        public const float DefaultWidth = 40f;
        public const float KeyboardWidthUnits = 15f;

        /// <summary>Balance law from SpatialMath.swift: centre = (1,1), far side only attenuated.</summary>
        public static void PanGains(float azimuth, out float left, out float right)
        {
            if (float.IsNaN(azimuth)) azimuth = 0f;
            float pan = SpeakerWidth * Math.Clamp(azimuth / 60f, -1f, 1f);
            if (pan == 0f) { left = 1f; right = 1f; return; }
            double theta = (pan + 1.0) * Math.PI / 4.0;
            double root2 = Math.Sqrt(2.0);
            left = (float)Math.Min(1.0, root2 * Math.Cos(theta));
            right = (float)Math.Min(1.0, root2 * Math.Sin(theta));
        }

        /// <summary>Azimuth for a horizontal position in key units (0 = Esc left edge, 15 = right edge).</summary>
        public static float KeyAzimuth(float xUnits, float spread = DefaultWidth)
        {
            float x = Math.Clamp(xUnits, 0f, KeyboardWidthUnits);
            return (x / KeyboardWidthUnits - 0.5f) * 2f * spread;
        }

        /// <summary>Approximate key-centre positions (same grid as Thock's KeyLayout, values in key units).</summary>
        public static float KeyXForVk(int vk)
        {
            switch (vk)
            {
                // F-row
                case 0x1B: return 0.5f;   // esc
                case 0x70: return 2.5f; case 0x71: return 3.5f; case 0x72: return 4.5f; case 0x73: return 5.5f;
                case 0x74: return 7.0f; case 0x75: return 8.0f; case 0x76: return 9.0f; case 0x77: return 10.0f;
                case 0x78: return 11.5f; case 0x79: return 12.5f; case 0x7A: return 13.5f; case 0x7B: return 14.5f;
                // number row
                case 0xC0: return 0.5f; case 0x31: return 1.5f; case 0x32: return 2.5f; case 0x33: return 3.5f;
                case 0x34: return 4.5f; case 0x35: return 5.5f; case 0x36: return 6.5f; case 0x37: return 7.5f;
                case 0x38: return 8.5f; case 0x39: return 9.5f; case 0x30: return 10.5f; case 0xBD: return 11.5f;
                case 0xBB: return 12.5f; case 0x08: return 14.0f;
                // tab row
                case 0x09: return 0.75f; case 0x51: return 2.0f; case 0x57: return 3.0f; case 0x45: return 4.0f;
                case 0x52: return 5.0f; case 0x54: return 6.0f; case 0x59: return 7.0f; case 0x55: return 8.0f;
                case 0x49: return 9.0f; case 0x4F: return 10.0f; case 0x50: return 11.0f; case 0xDB: return 12.0f;
                case 0xDD: return 13.0f; case 0xDC: return 14.25f;
                // caps row
                case 0x14: return 0.875f; case 0x41: return 2.25f; case 0x53: return 3.25f; case 0x44: return 4.25f;
                case 0x46: return 5.25f; case 0x47: return 6.25f; case 0x48: return 7.25f; case 0x4A: return 8.25f;
                case 0x4B: return 9.25f; case 0x4C: return 10.25f; case 0xBA: return 11.25f; case 0xDE: return 12.25f;
                case 0x0D: return 13.875f;
                // shift row
                case 0xA0: case 0x10: return 1.125f; case 0x5A: return 2.75f; case 0x58: return 3.75f; case 0x43: return 4.75f;
                case 0x56: return 5.75f; case 0x42: return 6.75f; case 0x4E: return 7.75f; case 0x4D: return 8.75f;
                case 0xBC: return 9.75f; case 0xBE: return 10.75f; case 0xBF: return 11.75f; case 0xA1: return 13.875f;
                // bottom row
                case 0xA2: case 0x11: return 0.5f; case 0x5B: return 1.5f; case 0xA4: case 0x12: return 2.5f;
                case 0x20: return 7.5f; case 0xA5: return 9.75f; case 0x5C: return 10.25f; case 0x5D: return 11.25f;
                case 0xA3: return 12.5f; case 0x25: return 12.5f; case 0x28: return 13.5f; case 0x26: return 13.5f;
                case 0x27: return 14.5f;
                // nav cluster / numpad sit right of the main block
                case 0x2D: case 0x24: case 0x21: case 0x90: return 15f;
                case 0x2E: case 0x23: case 0x22: return 15f;
                case 0x60: case 0x61: case 0x62: case 0x63: case 0x64: case 0x65: case 0x66: case 0x67:
                case 0x68: case 0x69: case 0x6A: case 0x6B: case 0x6C: case 0x6D: case 0x6E: case 0x6F:
                    return 15f;
                default: return 7.5f;
            }
        }

        public static float AzimuthForVk(int vk) => KeyAzimuth(KeyXForVk(vk));

        /// <summary>Azimuth for a mouse click at a screen point, relative to the virtual desktop.</summary>
        public static float AzimuthForPoint(int x, int y, int desktopLeft, int desktopTop, int desktopWidth, int desktopHeight, float spread = DefaultWidth)
        {
            if (desktopWidth <= 0 || desktopHeight <= 0) return 0f;
            float nx = Math.Clamp((x - desktopLeft) / (float)desktopWidth, 0f, 1f);
            return (nx - 0.5f) * 2f * spread;
        }
    }
}
