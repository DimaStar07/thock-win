using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ThockWin.Core
{
    /// <summary>
    /// Registers a system-wide hot key (RegisterHotKey/UnregisterHotKey). The window receives
    /// WM_HOTKEY with WParam equal to the registered id when the combo is pressed.
    /// </summary>
    public sealed class GlobalHotkey : IDisposable
    {
        public const uint MOD_ALT = 1;
        public const uint MOD_CONTROL = 2;
        public const uint MOD_SHIFT = 4;
        public const uint MOD_WIN = 8;
        public const uint MOD_NOREPEAT = 0x4000;

        public const int WM_HOTKEY = 0x0312;

        // Ctrl+Alt+M — "Клавиатура чистится" (pause), same idea as the macOS KeyboardShortcuts.toggleCleaningMode.
        public const uint DefaultModifiers = MOD_CONTROL | MOD_ALT;
        public const uint DefaultVk = 0x4D; // 'M'

        private const int HotkeyId = 0x7A31;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private IntPtr _hwnd;
        private bool _registered;

        public bool Register(IntPtr hwnd, uint modifiers, uint vk)
        {
            if (_registered) Unregister();
            _hwnd = hwnd;
            _registered = RegisterHotKey(hwnd, HotkeyId, modifiers | MOD_NOREPEAT, vk);
            return _registered;
        }

        public void Unregister()
        {
            if (!_registered) return;
            try { UnregisterHotKey(_hwnd, HotkeyId); }
            catch (Exception) { }
            _registered = false;
        }

        public bool IsHotkeyMessage(ref Message m)
        {
            return _registered && m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId;
        }

        public void Dispose()
        {
            Unregister();
        }
    }
}