using System;

namespace ThockWin.Core
{
    /// <summary>
    /// Maps Windows virtual-key codes to the key names used by Thock soundpack
    /// config.json files (same names as Thock's KeyMapper.swift on macOS).
    /// </summary>
    public static class KeyMapper
    {
        public const string DefaultKey = "default";

        // Virtual-key codes (WinUser.h)
        public const int VK_BACK = 0x08, VK_TAB = 0x09, VK_CLEAR = 0x0C, VK_RETURN = 0x0D;
        public const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_PAUSE = 0x13, VK_CAPITAL = 0x14;
        public const int VK_ESCAPE = 0x1B, VK_SPACE = 0x20, VK_PRIOR = 0x21, VK_NEXT = 0x22, VK_END = 0x23, VK_HOME = 0x24;
        public const int VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28;
        public const int VK_INSERT = 0x2D, VK_DELETE = 0x2E, VK_LWIN = 0x5B, VK_RWIN = 0x5C;
        public const int VK_APPS = 0x5D, VK_SLEEP = 0x5F;
        public const int VK_NUMPAD0 = 0x60, VK_NUMPAD9 = 0x69, VK_MULTIPLY = 0x6A, VK_ADD = 0x6B;
        public const int VK_SEPARATOR = 0x6C, VK_SUBTRACT = 0x6D, VK_DECIMAL = 0x6E, VK_DIVIDE = 0x6F;
        public const int VK_F1 = 0x70, VK_F12 = 0x7B, VK_NUMLOCK = 0x90, VK_SCROLL = 0x91;
        public const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
        public const int VK_LMENU = 0xA4, VK_RMENU = 0xA5;
        public const int VK_OEM_1 = 0xBA, VK_OEM_PLUS = 0xBB, VK_OEM_COMMA = 0xBC, VK_OEM_MINUS = 0xBD;
        public const int VK_OEM_PERIOD = 0xBE, VK_OEM_2 = 0xBF, VK_OEM_3 = 0xC0, VK_OEM_4 = 0xDB;
        public const int VK_OEM_5 = 0xDC, VK_OEM_6 = 0xDD, VK_OEM_7 = 0xDE, VK_OEM_8 = 0xDF;
        public const int VK_OEM_102 = 0xE2;

        /// <summary>Maps a Virtual-Key code to Thock key name.</summary>
        public static string FromVk(int vk, int scanCode = 0, bool extended = false)
        {
            // Make left/right modifier distinction explicit.
            vk = NormalizeModifier(vk, scanCode, extended);

            switch (vk)
            {
                case VK_SHIFT: case VK_LSHIFT: return "shiftLeft";
                case VK_RSHIFT: return "shiftRight";
                case VK_CAPITAL: return "capsLock";
                case VK_CONTROL: case VK_LCONTROL: return "ctrlLeft";
                case VK_MENU: case VK_LMENU: return "optionLeft";
                case VK_LWIN: case VK_RWIN: return "command";
            }

            switch (vk)
            {
                // Numbers row
                case 0x31: return "1";
                case 0x32: return "2";
                case 0x33: return "3";
                case 0x34: return "4";
                case 0x35: return "5";
                case 0x36: return "6";
                case 0x37: return "7";
                case 0x38: return "8";
                case 0x39: return "9";
                case 0x30: return "0";

                // Numpad digits
                case VK_NUMPAD0: return "0";
                case VK_NUMPAD0 + 1: return "1";
                case VK_NUMPAD0 + 2: return "2";
                case VK_NUMPAD0 + 3: return "3";
                case VK_NUMPAD0 + 4: return "4";
                case VK_NUMPAD0 + 5: return "5";
                case VK_NUMPAD0 + 6: return "6";
                case VK_NUMPAD0 + 7: return "7";
                case VK_NUMPAD0 + 8: return "8";
                case VK_NUMPAD0 + 9: return "9";
                case VK_MULTIPLY: return "*";
                case VK_DIVIDE: return "/";
                case VK_ADD: return "+";
                case VK_SUBTRACT: return "-";
                case VK_DECIMAL: return ".";
                case VK_CLEAR: return "clear";

                // Letters (VK codes are the uppercase ASCII letters)
                case 0x51: return "q"; case 0x57: return "w"; case 0x45: return "e"; case 0x52: return "r";
                case 0x54: return "t"; case 0x59: return "y"; case 0x55: return "u"; case 0x49: return "i";
                case 0x4F: return "o"; case 0x50: return "p"; case 0x41: return "a"; case 0x53: return "s";
                case 0x44: return "d"; case 0x46: return "f"; case 0x47: return "g"; case 0x48: return "h";
                case 0x4A: return "j"; case 0x4B: return "k"; case 0x4C: return "l"; case 0x5A: return "z";
                case 0x58: return "x"; case 0x43: return "c"; case 0x56: return "v"; case 0x42: return "b";
                case 0x4E: return "n"; case 0x4D: return "m";

                // Symbols
                case VK_OEM_PLUS: return "=";
                case VK_OEM_MINUS: return "-";
                case VK_OEM_4: return "[";
                case VK_OEM_6: return "]";
                case VK_OEM_1: return ";";
                case VK_OEM_7: return "'";
                case VK_OEM_COMMA: return ",";
                case VK_OEM_PERIOD: return ".";
                case VK_OEM_2: return "/";
                case VK_OEM_5: return "\\";
                case VK_OEM_102: return "\\";
                case VK_OEM_3: return "`";

                // Control keys
                case VK_TAB: return "tab";
                case VK_SPACE: return "space";
                case VK_BACK: return "del";
                case VK_DELETE: return "del";
                case VK_ESCAPE: return "esc";
                case VK_RETURN: return "enter";
                case VK_APPS: return "command";

                // Navigation
                case VK_LEFT: return "arrLeft";
                case VK_RIGHT: return "arrRight";
                case VK_DOWN: return "arrDown";
                case VK_UP: return "arrUp";
                case VK_HOME: return "home";
                case VK_END: return "end";
                case VK_PRIOR: return "pgUp";
                case VK_NEXT: return "pgDn";

                // Function keys
                case VK_F1 + 0: return "f1";
                case VK_F1 + 1: return "f2";
                case VK_F1 + 2: return "f3";
                case VK_F1 + 3: return "f4";
                case VK_F1 + 4: return "f5";
                case VK_F1 + 5: return "f6";
                case VK_F1 + 6: return "f7";
                case VK_F1 + 7: return "f8";
                case VK_F1 + 8: return "f9";
                case VK_F1 + 9: return "f10";
                case VK_F1 + 10: return "f11";
                case VK_F1 + 11: return "f12";

                default: return DefaultKey;
            }
        }

        /// <summary>
        /// Low-level keyboard hooks report generic VK_SHIFT/VK_CONTROL/VK_MENU for
        /// modifiers. Use the scan code to resolve the left/right variant.
        /// </summary>
        public static int NormalizeModifier(int vk, int scanCode, bool extended)
        {
            if (vk == VK_SHIFT || vk == VK_LSHIFT || vk == VK_RSHIFT)
            {
                // VK_LSHIFT scan 0x2A, VK_RSHIFT scan 0x36
                if (vk == VK_RSHIFT || scanCode == 0x36) return VK_RSHIFT;
                return VK_LSHIFT;
            }
            if (vk == VK_CONTROL || vk == VK_LCONTROL || vk == VK_RCONTROL)
            {
                if (vk == VK_RCONTROL || extended && scanCode == 0x1D) return VK_RCONTROL;
                return VK_LCONTROL;
            }
            if (vk == VK_MENU || vk == VK_LMENU || vk == VK_RMENU)
            {
                if (vk == VK_RMENU || extended && scanCode == 0x38) return VK_RMENU;
                return VK_LMENU;
            }
            return vk;
        }

        public static bool IsModifierVk(int vk)
        {
            switch (vk)
            {
                case VK_SHIFT: case VK_LSHIFT: case VK_RSHIFT:
                case VK_CONTROL: case VK_LCONTROL: case VK_RCONTROL:
                case VK_MENU: case VK_LMENU: case VK_RMENU:
                case VK_LWIN: case VK_RWIN: case VK_CAPITAL:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Returns the key name used for the right-side modifier if the pack defines it, else the left name used by Thock.</summary>
        public static string FromEventVk(int vk, int scanCode, bool extended, Func<string, bool> hasKey = null)
        {
            vk = NormalizeModifier(vk, scanCode, extended);
            if (vk == VK_RSHIFT) return "shiftRight";
            if (vk == VK_RCONTROL) return PickKey(hasKey, "ctrlRight", "ctrlLeft");
            if (vk == VK_RMENU) return "optionRight";
            if (vk == VK_SHIFT) return "shiftLeft";
            if (vk == VK_CONTROL) return "ctrlLeft";
            if (vk == VK_MENU) return "optionLeft";
            return FromVk(vk, scanCode, extended);
        }

        private static string PickKey(Func<string, bool> hasKey, string preferred, string fallback)
        {
            if (hasKey != null && hasKey(preferred)) return preferred;
            return fallback;
        }

        /// <summary>Horizontal key position in key units (0 = left edge of main block) for spatial panning.</summary>
        public static float KeyXForKeyName(string name)
        {
            if (string.IsNullOrEmpty(name)) return 7.5f;
            switch (name)
            {
                case "default": return 7.5f;
                case "esc": return 0.5f;
                case "f1": return 2.5f; case "f2": return 3.5f; case "f3": return 4.5f; case "f4": return 5.5f;
                case "f5": return 7.0f; case "f6": return 8.0f; case "f7": return 9.0f; case "f8": return 10.0f;
                case "f9": return 11.5f; case "f10": return 12.5f; case "f11": return 13.5f; case "f12": return 14.5f;
                case "`": return 0.5f; case "1": return 1.5f; case "2": return 2.5f; case "3": return 3.5f;
                case "4": return 4.5f; case "5": return 5.5f; case "6": return 6.5f; case "7": return 7.5f;
                case "8": return 8.5f; case "9": return 9.5f; case "0": return 10.5f; case "-": return 11.5f;
                case "=": return 12.5f; case "del": return 14.0f;
                case "tab": return 0.75f; case "q": return 2.0f; case "w": return 3.0f; case "e": return 4.0f;
                case "r": return 5.0f; case "t": return 6.0f; case "y": return 7.0f; case "u": return 8.0f;
                case "i": return 9.0f; case "o": return 10.0f; case "p": return 11.0f; case "[": return 12.0f;
                case "]": return 13.0f; case "\\": return 14.25f;
                case "capsLock": return 0.875f; case "a": return 2.25f; case "s": return 3.25f; case "d": return 4.25f;
                case "f": return 5.25f; case "g": return 6.25f; case "h": return 7.25f; case "j": return 8.25f;
                case "k": return 9.25f; case "l": return 10.25f; case ";": return 11.25f; case "'": return 12.25f;
                case "enter": return 13.875f;
                case "shiftLeft": return 1.125f; case "z": return 2.75f; case "x": return 3.75f; case "c": return 4.75f;
                case "v": return 5.75f; case "b": return 6.75f; case "n": return 7.75f; case "m": return 8.75f;
                case ",": return 9.75f; case ".": return 10.75f; case "/": return 11.75f; case "shiftRight": return 13.875f;
                case "ctrlLeft": return 0.5f; case "command": return 1.5f; case "optionLeft": return 2.5f;
                case "space": return 7.5f; case "optionRight": return 9.75f; case "ctrlRight": return 12.5f;
                case "arrLeft": return 12.5f; case "arrDown": return 13.5f; case "arrUp": return 13.5f; case "arrRight": return 14.5f;
                case "home": case "end": case "pgUp": case "pgDn": case "clear": return 15f;
                case "*": case "+": case "fn": return 15f;
                default: return 7.5f;
            }
        }

        public static float AzimuthForKey(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0f;
            return SpatialMath.KeyAzimuth(KeyXForKeyName(name));
        }
    }
}
