using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ThockWin.Core.Audio;

namespace ThockWin.Core
{
    /// <summary>
    /// Low-level keyboard and mouse hooks (observe-only: always call CallNextHookEx,
    /// never swallow input). Mirrors KeyboardEventTracker / MouseEventTracker on macOS.
    /// </summary>
    public sealed class InputHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WH_MOUSE_LL = 14;
        private const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
        private const int WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205;
        private const int WM_QUIT = 0x0012;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT { public int x; public int y; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
        [DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref MSG lpMsg);
        [DllImport("user32.dll")]
        private static extern IntPtr DispatchMessage(ref MSG lpMsg);
        [DllImport("user32.dll")]
        private static extern bool PostThreadMessage(uint idThread, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public POINT pt; }

        private HookProc _keyboardProc;
        private HookProc _mouseProc;
        private IntPtr _keyboardHook, _mouseHook;
        private Thread _hookThread;
        private uint _hookThreadId;
        private volatile bool _running;

        // Held-key state (only touched on the hook thread)
        private readonly HashSet<int> _pressedKeys = new HashSet<int>();
        private readonly HashSet<int> _rapidKeys = new HashSet<int>();
        private double _lastEventMs;
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

        // Result of last handled event (for diagnostics / tests)
        public int EventsHandled;
        public string LastEvent = "";
        public string LastError = "";
        public bool HookInstalled => _keyboardHook != IntPtr.Zero;
        public bool HookThreadAlive => _hookThread != null && _hookThread.IsAlive;

        // Callbacks are invoked on the hook thread; keep them fast and exception-safe.
        public Func<int, int, bool, bool, string> KeyNameResolver; // (vk, scan, extended, hasKeyUp?) -> key name
        public Action<string, bool> OnKey;
        public Action<MouseButtonEvent, float> OnMouse; // event, azimuth from cursor position
        public Func<bool> MouseEnabled;
        public Func<bool> ModifierSoundsDisabled;
        public Func<bool> IgnoreRapid;
        public Func<bool> Paused;

        public bool Install()
        {
            if (_running) return true;
            _running = true;
            using var ready = new ManualResetEventSlim(false);
            _hookThread = new Thread(() => HookThread(ready)) { IsBackground = true, Name = "ThockWin input hook" };
            _hookThread.Start();
            if (!ready.Wait(5000)) return false;
            return _keyboardHook != IntPtr.Zero;
        }

        private void HookThread(ManualResetEventSlim ready)
        {
            _hookThreadId = GetCurrentThreadId();
            IntPtr hMod = GetModuleHandle(null);
            _keyboardProc = KeyboardProc;
            _mouseProc = MouseProc;
            _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, hMod, 0);
            _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, hMod, 0);
            ready.Set();

            // Message loop keeps the hooks alive
            while (_running)
            {
                int r = GetMessage(out MSG msg, IntPtr.Zero, 0, 0);
                if (r == 0 || r == -1) break;
                if (msg.message == WM_QUIT) break;
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }

            if (_keyboardHook != IntPtr.Zero) { UnhookWindowsHookEx(_keyboardHook); _keyboardHook = IntPtr.Zero; }
            if (_mouseHook != IntPtr.Zero) { UnhookWindowsHookEx(_mouseHook); _mouseHook = IntPtr.Zero; }
        }

        private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                    bool isDown = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                    bool isUp = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                    if (isDown || isUp)
                    {
                        bool extended = (data.flags & 0x01) != 0;
                        int vk = (int)data.vkCode;
                        int scan = (int)data.scanCode;
                        bool paused = Paused != null && Paused();
                        if (!paused)
                        {
                            int norm = KeyMapper.NormalizeModifier(vk, scan, extended);
                            if (isDown)
                            {
                                if (_pressedKeys.Contains(norm)) { /* key repeat: ignore, like macOS pressedKeys guard */ }
                                else
                                {
                                    _pressedKeys.Add(norm);
                                    HandleKey(vk, scan, extended, true);
                                }
                            }
                            else
                            {
                                _pressedKeys.Remove(norm);
                                HandleKey(vk, scan, extended, false);
                            }
                        }
                        else if (!isDown)
                        {
                            // Paused: drop held state so releasing after resume doesn't desync
                            _pressedKeys.Remove(KeyMapper.NormalizeModifier(vk, scan, extended));
                        }
                    }
                }
                catch (Exception ex) { LastError = "kbd: " + ex; }
            }
            return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
        }

        private void HandleKey(int vk, int scan, bool extended, bool isDown)
        {
            int norm = KeyMapper.NormalizeModifier(vk, scan, extended);
            if (isDown && ModifierSoundsDisabled != null && ModifierSoundsDisabled() && KeyMapper.IsModifierVk(vk))
                return;

            string name = KeyNameResolver != null
                ? KeyNameResolver(norm, scan, extended, false)
                : KeyMapper.FromVk(norm, scan, extended);
            if (string.IsNullOrEmpty(name)) return;

            // Rapid filter: press within 10 ms of previous press is muted (Thock isRapid)
            double now = _clock.Elapsed.TotalMilliseconds;
            if (IgnoreRapid != null && IgnoreRapid())
            {
                if (isDown)
                {
                    bool rapid;
                    lock (_rapidKeys)
                    {
                        rapid = (now - _lastEventMs) <= 10.0;
                        _lastEventMs = now;
                        if (rapid) _rapidKeys.Add(norm);
                        else if (!rapid) _rapidKeys.Remove(norm);
                    }
                    if (rapid) return;
                }
                else
                {
                    bool wasRapid;
                    lock (_rapidKeys) wasRapid = _rapidKeys.Remove(norm);
                    if (wasRapid) return;
                }
            }

            EventsHandled++;
            LastEvent = (isDown ? "down " : "up ") + name + " (vk 0x" + vk.ToString("X2") + ")";
            OnKey?.Invoke(name, isDown);
        }

        private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    if (MouseEnabled == null || MouseEnabled())
                    {
                        int msg = wParam.ToInt32();
                        MouseButtonEvent? ev = null;
                        switch (msg)
                        {
                            case WM_LBUTTONDOWN: ev = MouseButtonEvent.LeftDown; break;
                            case WM_LBUTTONUP: ev = MouseButtonEvent.LeftUp; break;
                            case WM_RBUTTONDOWN: ev = MouseButtonEvent.RightDown; break;
                            case WM_RBUTTONUP: ev = MouseButtonEvent.RightUp; break;
                        }
                        if (ev.HasValue)
                        {
                            EventsHandled++;
                            LastEvent = "mouse " + ev.Value;
                            float az = 0f;
                            try
                            {
                                if (GetCursorPos(out POINT pt))
                                {
                                    int vl = GetSystemMetrics(76), vt = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
                                    az = SpatialMath.AzimuthForPoint(pt.X, pt.Y, vl, vt, vw, vh);
                                }
                            }
                            catch (Exception) { }
                            OnMouse?.Invoke(ev.Value, az);
                        }
                    }
                }
                catch (Exception) { }
            }
            return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        /// <summary>Makes sure the hook thread is alive (after sleep/hooks removed) and reinstalls if needed.</summary>
        public bool HealthCheck()
        {
            if (!_running) return Install();
            if (_hookThread != null && _hookThread.IsAlive) return true;
            _running = false;
            return Install();
        }

        public void Dispose()
        {
            _running = false;
            var thread = _hookThread;
            uint threadId = _hookThreadId;
            _hookThread = null;
            _hookThreadId = 0;
            // Only signal a thread that is still alive: after the thread exits its id can be
            // reused by a newly installed hook, and a stale WM_QUIT would kill it.
            if (thread != null && thread.IsAlive && threadId != 0)
            {
                try { PostThreadMessage(threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero); } catch (Exception) { }
                try { thread.Join(2000); } catch (Exception) { }
            }
        }
    }
}
