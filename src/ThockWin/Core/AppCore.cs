using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThockWin.Core.Audio;

namespace ThockWin.Core
{
    /// <summary>
    /// Headless application core: settings, library, current packs, audio engine and
    /// input hook wiring. Used by both the GUI and CLI/self-tests.
    /// </summary>
    public sealed class AppCore : IDisposable
    {
        public Settings Settings { get; private set; }
        public SoundpackLibrary Library { get; private set; }
        public SoundEngine Engine { get; private set; }
        public InputHook Hook { get; private set; }
        public MediaWatcher Media { get; private set; }
        public Soundpack KeyboardPack { get; private set; }
        public Soundpack MousePack { get; private set; }
        public bool Paused { get; set; }           // cleaning mode

        public event Action StateChanged;           // packs changed, settings changed
        public event Action<string, bool> KeyPlayed; // key name, isDown (for UI test display)

        private readonly object _packLock = new object();

        public AppCore()
        {
            Settings = Settings.Load();
            Engine = new SoundEngine();
            Hook = new InputHook();
            Media = new MediaWatcher();
            ReloadLibrary(selectDefaults: true);
            ApplySettingsToEngine();
            WireHook();
        }

        public void ReloadLibrary(bool selectDefaults)
        {
            lock (_packLock)
            {
                Library = SoundpackLibrary.Load();
                if (selectDefaults)
                {
                    KeyboardPack = ResolveCurrent(Settings.CurrentKeyboardId, "keyboard");
                    MousePack = ResolveCurrent(Settings.CurrentMouseId, "mouse");
                    Settings.CurrentKeyboardId = KeyboardPack?.Id ?? "";
                    Settings.CurrentMouseId = MousePack?.Id ?? "";
                    Settings.Save();
                }
                Engine.LoadKeyboardPack(KeyboardPack);
                Engine.LoadMousePack(MousePack);
            }
        }

        private Soundpack ResolveCurrent(string id, string category)
        {
            if (!string.IsNullOrEmpty(id))
            {
                var p = Library.GetById(id);
                if (p != null && string.Equals(p.Category, category, StringComparison.OrdinalIgnoreCase)) return p;
            }
            return Library.GetForCategory(category).FirstOrDefault();
        }

        public void ApplySettingsToEngine()
        {
            Engine.MasterVolume = Settings.MasterVolume;
            Engine.KeyboardVolume = Settings.KeyboardVolume;
            Engine.MouseVolume = Settings.MouseVolume;
            Engine.PitchVariation = Settings.PitchVariation;
            Engine.SoftClipping = Settings.SoftClippingEnabled;
            Engine.Enabled = Settings.Enabled;
            Engine.AudioBufferMs = Settings.AudioBufferMs;
            Engine.SpatialEnabled = Settings.SpatialAudioEnabled;
            Engine.SpatialSpread = Math.Clamp(Settings.SpatialWidth <= 0 ? 40f : Settings.SpatialWidth, 15f, 60f);
            Engine.HeadphoneMode = Settings.HeadphoneMode;
            Engine.SetOutputDevice(Settings.AudioDeviceNumber);
        }

        public string GetEffectiveAutoMute()
        {
            if (Settings.AutoMuteOnMusic && Media.IsMusicPlaying) return "music";
            if (Settings.AutoMuteOnMicrophone && Media.IsMicrophoneActive) return "microphone";
            return null;
        }

        private void UpdateAutoMute()
        {
            Engine.AutoMuted = Paused || GetEffectiveAutoMute() != null;
        }

        private void WireHook()
        {
            Hook.OnKey = (name, isDown) =>
            {
                if (Paused) return;
                UpdateAutoMute();
                if (Settings.SpatialAudioEnabled)
                {
                    float spread = Math.Clamp(Settings.SpatialWidth <= 0 ? 40f : Settings.SpatialWidth, 15f, 60f);
                    float az = SpatialMath.KeyAzimuth(KeyMapper.KeyXForKeyName(name), spread);
                    Engine.PlayForEvent(name, isDown, az);
                }
                else Engine.PlayForEvent(name, isDown, 0f);
                KeyPlayed?.Invoke(name, isDown);
            };
            Hook.OnMouse = (ev, azimuth) =>
            {
                if (Paused || !Settings.MouseSoundEnabled) return;
                UpdateAutoMute();
                if (Settings.SpatialAudioEnabled)
                {
                    // The hook already computed azimuth with the default width; re-scale to user's width.
                    float spread = Math.Clamp(Settings.SpatialWidth <= 0 ? 40f : Settings.SpatialWidth, 15f, 60f);
                    azimuth = azimuth * (spread / SpatialMath.DefaultWidth);
                }
                else azimuth = 0f;
                Engine.PlayMouse(ev, azimuth);
            };
            Hook.KeyNameResolver = (vk, scan, extended, _) =>
            {
                return KeyMapper.FromEventVk(vk, scan, extended, HasKeyOrDefault);
            };
            Hook.MouseEnabled = () => Settings.MouseSoundEnabled;
            Hook.ModifierSoundsDisabled = () => Settings.DisableModifierKeys;
            Hook.IgnoreRapid = () => Settings.IgnoreRapidKeyEvents;
            Hook.Paused = () => Paused;
        }

        private bool HasKeyOrDefault(string key)
        {
            if (KeyboardPack?.Config == null) return false;
            // For ctrlRight: only use it when the pack explicitly defines it.
            return KeyboardPack.Config.Sounds.ContainsKey(key);
        }

        public bool StartHook()
        {
            return Hook.Install();
        }

        public void StartMediaWatcher() => Media.Start();

        public Soundpack SelectKeyboard(string query, out string error)
        {
            error = null;
            try
            {
                var p = Library.Resolve(query, "keyboard");
                if (p == null) { error = $"No keyboard soundpack matching '{query}'."; return null; }
                SelectKeyboardPack(p);
                return p;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        public void SelectKeyboardPack(Soundpack p)
        {
            if (p == null) return;
            lock (_packLock)
            {
                KeyboardPack = p;
                Settings.CurrentKeyboardId = p.Id;
                Settings.Save();
                Engine.LoadKeyboardPack(p);
            }
            StateChanged?.Invoke();
        }

        public Soundpack SelectMouse(string query, out string error)
        {
            error = null;
            try
            {
                var p = Library.Resolve(query, "mouse");
                if (p == null) { error = $"No mouse soundpack matching '{query}'."; return null; }
                SelectMousePack(p);
                return p;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        public void SelectMousePack(Soundpack p)
        {
            if (p == null) return;
            lock (_packLock)
            {
                MousePack = p;
                Settings.CurrentMouseId = p.Id;
                Settings.Save();
                Engine.LoadMousePack(p);
            }
            StateChanged?.Invoke();
        }

        /// <summary>Cycle to next/previous keyboard pack (Thock's SoundpackCycle).</summary>
        public Soundpack CycleKeyboard(int direction)
        {
            var list = Library.GetForCategory("keyboard");
            if (list.Count == 0) return null;
            int idx = KeyboardPack == null ? -1 : list.FindIndex(p => p.Id == KeyboardPack.Id);
            int next = ((idx < 0 ? 0 : idx) + direction) % list.Count;
            if (next < 0) next += list.Count;
            SelectKeyboardPack(list[next]);
            return list[next];
        }

        public Soundpack CycleMouse(int direction)
        {
            var list = Library.GetForCategory("mouse");
            if (list.Count == 0) return null;
            int idx = MousePack == null ? -1 : list.FindIndex(p => p.Id == MousePack.Id);
            int next = ((idx < 0 ? 0 : idx) + direction) % list.Count;
            if (next < 0) next += list.Count;
            SelectMousePack(list[next]);
            return list[next];
        }

        public bool ToggleEnabled()
        {
            Settings.Enabled = !Settings.Enabled;
            ApplySettingsToEngine();
            Settings.Save();
            StateChanged?.Invoke();
            return Settings.Enabled;
        }

        public bool SetEnabled(bool enabled)
        {
            Settings.Enabled = enabled;
            ApplySettingsToEngine();
            Settings.Save();
            StateChanged?.Invoke();
            return Settings.Enabled;
        }

        /// <summary>First run on a fresh %APPDATA%\ThockWin: auto-install one keyboard + one mouse pack from the registry so the app makes a sound right away.</summary>
        public bool TryFirstRunSetup()
        {
            if (Settings.FirstRunDone) return false;
            Settings.FirstRunDone = true;
            Settings.Save();
            try
            {
                if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) { Log.Info("first run: no network, skip auto-install"); return false; }
                var reg = new SoundpackRegistry();
                var manifest = reg.FetchAsync().GetAwaiter().GetResult();
                if (reg.IsOfflineCopy || manifest == null) return false;
                var kb = manifest.Keyboard.FirstOrDefault(e => e.Metadata != null && e.Metadata.Name == "Alpaca") ?? manifest.Keyboard.FirstOrDefault();
                var ms = manifest.Mouse.FirstOrDefault(e => e.Metadata != null && e.Metadata.Name == "Orochi V2") ?? manifest.Mouse.FirstOrDefault();
                bool changed = false;
                if (kb != null && Library.GetById(kb.Id) == null) { try { reg.InstallAsync(kb).GetAwaiter().GetResult(); changed = true; Log.Info("first run: installed " + kb.Metadata.Name); } catch (Exception ex) { Log.Error("first run kb", ex); } }
                if (ms != null && Library.GetById(ms.Id) == null) { try { reg.InstallAsync(ms).GetAwaiter().GetResult(); changed = true; Log.Info("first run: installed " + ms.Metadata.Name); } catch (Exception ex) { Log.Error("first run mouse", ex); } }
                if (changed) ReloadLibrary(selectDefaults: true);
                return changed;
            }
            catch (Exception ex) { Log.Error("first run", ex); return false; }
        }

        public void SetPaused(bool paused)
        {
            Paused = paused;
            if (!paused)
            {
                Hook.HealthCheck();
                ReloadLibrary(selectDefaults: true);
                ApplySettingsToEngine();
            }
            StateChanged?.Invoke();
        }

        public void Dispose()
        {
            Hook.Dispose();
            Media.Dispose();
            Engine.Dispose();
        }
    }
}
