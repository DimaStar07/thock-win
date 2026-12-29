using System;
using System.IO;
using System.Text.Json;

namespace ThockWin.Core
{
    /// <summary>Persisted user settings at %APPDATA%\ThockWin\settings.json.</summary>
    public sealed class Settings
    {
        public bool Enabled { get; set; } = true;
        public float MasterVolume { get; set; } = 0.8f;
        public float KeyboardVolume { get; set; } = 1.0f;
        public float MouseVolume { get; set; } = 1.0f;
        public float PitchVariation { get; set; } = 0.0f;      // semitones, 0..2 (Thock slider)
        public bool MouseSoundEnabled { get; set; } = false;
        public bool SoftClippingEnabled { get; set; } = false;
        public bool DisableModifierKeys { get; set; } = false;
        public bool IgnoreRapidKeyEvents { get; set; } = false;
        public bool AutoMuteOnMusic { get; set; } = false;
        public bool AutoMuteOnMicrophone { get; set; } = false;
        public bool SpatialAudioEnabled { get; set; } = true;
        public int AudioBufferMs { get; set; } = 40;
        public int IdleTimeoutSeconds { get; set; } = 10;      // 0 = keep output alive forever
        public bool AutoStart { get; set; } = false;
        public float SpatialWidth { get; set; } = 40f;         // degrees, 15..60 (Thock spatialWidth)
        public bool HeadphoneMode { get; set; } = false;       // HRTF approximation instead of plain pan
        public int AudioDeviceNumber { get; set; } = -1;       // -1 = Windows default WaveOut device
        public int WindowX { get; set; } = -1;
        public int WindowY { get; set; } = -1;
        public int WindowWidth { get; set; } = 0;
        public int WindowHeight { get; set; } = 0;
        public string CurrentKeyboardId { get; set; } = "";
        public string CurrentMouseId { get; set; } = "";
        public bool FirstRunDone { get; set; } = false;

        [System.Text.Json.Serialization.JsonIgnore]
        public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ThockWin");

        [System.Text.Json.Serialization.JsonIgnore]
        public static string FilePath => Path.Combine(Dir, "settings.json");

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            WriteIndented = true,
        };

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (s != null) return s;
                }
            }
            catch (Exception) { }
            return new Settings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
            }
            catch (Exception) { }
        }

        /// <summary>If autostart is on (setting + registry), refresh the Run value to the current exe path.</summary>
        public void EnsureAutoStartPath()
        {
            if (AutoStart && AutoStartManager.IsEnabled())
                AutoStartManager.RefreshIfEnabled();
        }

        // ----- defaults / reset / import / export -----

        /// <summary>Resets every user-adjustable setting to factory defaults, keeping the selected pack ids.</summary>
        public void ResetToDefaults()
        {
            string kb = CurrentKeyboardId, ms = CurrentMouseId;
            var d = new Settings();
            Enabled = d.Enabled; MasterVolume = d.MasterVolume; KeyboardVolume = d.KeyboardVolume; MouseVolume = d.MouseVolume;
            PitchVariation = d.PitchVariation; MouseSoundEnabled = d.MouseSoundEnabled; SoftClippingEnabled = d.SoftClippingEnabled;
            DisableModifierKeys = d.DisableModifierKeys; IgnoreRapidKeyEvents = d.IgnoreRapidKeyEvents;
            AutoMuteOnMusic = d.AutoMuteOnMusic; AutoMuteOnMicrophone = d.AutoMuteOnMicrophone;
            SpatialAudioEnabled = d.SpatialAudioEnabled; SpatialWidth = d.SpatialWidth; HeadphoneMode = d.HeadphoneMode;
            AudioBufferMs = d.AudioBufferMs; IdleTimeoutSeconds = d.IdleTimeoutSeconds; AutoStart = d.AutoStart;
            AudioDeviceNumber = d.AudioDeviceNumber;
            WindowX = -1; WindowY = -1; WindowWidth = 0; WindowHeight = 0;
            CurrentKeyboardId = kb; CurrentMouseId = ms;
        }

        /// <summary>Exports settings as indented JSON to the given file.</summary>
        public void ExportTo(string path)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
        }

        /// <summary>Imports settings from a JSON file. Returns the parsed settings or null on failure.</summary>
        public static Settings ImportFrom(string path, out string error)
        {
            error = null;
            try
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (s == null) { error = "Empty settings file"; return null; }
                return s;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        /// <summary>Copies the values of another Settings instance into this one (keeps current window bounds).</summary>
        public void CopyValuesFrom(Settings o)
        {
            int wx = WindowX, wy = WindowY, ww = WindowWidth, wh = WindowHeight;
            Enabled = o.Enabled; MasterVolume = o.MasterVolume; KeyboardVolume = o.KeyboardVolume; MouseVolume = o.MouseVolume;
            PitchVariation = o.PitchVariation; MouseSoundEnabled = o.MouseSoundEnabled; SoftClippingEnabled = o.SoftClippingEnabled;
            DisableModifierKeys = o.DisableModifierKeys; IgnoreRapidKeyEvents = o.IgnoreRapidKeyEvents;
            AutoMuteOnMusic = o.AutoMuteOnMusic; AutoMuteOnMicrophone = o.AutoMuteOnMicrophone;
            SpatialAudioEnabled = o.SpatialAudioEnabled; SpatialWidth = o.SpatialWidth; HeadphoneMode = o.HeadphoneMode;
            AudioBufferMs = o.AudioBufferMs; IdleTimeoutSeconds = o.IdleTimeoutSeconds;
            AudioDeviceNumber = o.AudioDeviceNumber;
            if (!string.IsNullOrEmpty(o.CurrentKeyboardId)) CurrentKeyboardId = o.CurrentKeyboardId;
            if (!string.IsNullOrEmpty(o.CurrentMouseId)) CurrentMouseId = o.CurrentMouseId;
            WindowX = wx; WindowY = wy; WindowWidth = ww; WindowHeight = wh;
        }
    }

    /// <summary>Autostart via HKCU\Software\Microsoft\Windows\CurrentVersion\Run (no admin rights needed).</summary>
    public static class AutoStartManager
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "ThockWin";

        public static string ExecutablePath()
        {
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(exe)) return exe;
            }
            catch (Exception) { }
            return System.IO.Path.Combine(AppContext.BaseDirectory, "ThockWin.exe");
        }

        public static string CommandFor(string exe)
        {
            return "\"" + exe + "\" --background";
        }

        public static bool IsEnabled()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false);
                return key?.GetValue(ValueName) != null;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Raw registry value text for "ThockWin", or null when absent/unreadable.</summary>
        public static string CurrentRunValue()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false);
                return key?.GetValue(ValueName) as string;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Rewrite the Run value to the current exe path if it exists but points elsewhere. Does nothing when the value is absent.</summary>
        public static void RefreshIfEnabled()
        {
            string current = CurrentRunValue();
            if (current == null) return;
            if (current == CommandFor(ExecutablePath())) return;
            Set(true);
        }

        public static void Set(bool enabled)
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
                if (enabled)
                {
                    key.SetValue(ValueName, CommandFor(ExecutablePath()));
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
            catch (Exception) { }
        }
    }
}
