using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NAudio.Wave;

namespace ThockWin.Core.Audio
{
    /// <summary>
    /// Mixes short one-shot voices on a fixed-rate stereo float buffer, port of the
    /// parts of Thock's SoundManager/SoundEngine that matter for playback.
    /// </summary>
    public sealed class SoundEngine : IDisposable
    {
        public const int OutSampleRate = 44100;
        public const int OutChannels = 2;
        private const int BufferFrames = 512;

        private readonly object _lock = new object();
        private readonly Dictionary<string, PcmSound> _sounds = new Dictionary<string, PcmSound>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PcmSound> _mouseSounds = new Dictionary<string, PcmSound>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<MouseButtonEvent, List<string>> _mouseFiles = new Dictionary<MouseButtonEvent, List<string>>();
        private readonly List<Voice> _voices = new List<Voice>();
        private string _lastKeyDown;
        private string _lastKeyUp;

        private WaveOutEvent _output;
        private MixProvider _provider;
        private int _outputDeviceNumber = -1;   // -1 = Windows default device
        private bool _recoveringOutput;
        private volatile bool _disposed;

        public Soundpack CurrentKeyboardPack { get; private set; }
        public Soundpack CurrentMousePack { get; private set; }
        public int LoadedSoundCount => _sounds.Count;
        public List<string> LoadErrors { get; } = new List<string>();

        // Live settings snapshot (set by app)
        public float MasterVolume = 0.8f;
        public float KeyboardVolume = 1.0f;
        public float MouseVolume = 1.0f;
        public float PitchVariation = 0f;      // semitones
        public bool SoftClipping = false;
        public bool AutoMuted = false;
        public bool Enabled = true;
        public bool SpatialEnabled = true;
        public int AudioBufferMs = 40;
        public float SpatialSpread = SpatialMath.DefaultWidth;
        public bool HeadphoneMode = false;      // HRTF approximation (ITD + head shadow) instead of plain pan
        public int OutputDeviceNumber = -1;     // -1 = Windows default WaveOut device

        private sealed class Voice
        {
            public PcmSound Sound;
            public double Position;
            public double Rate;
            public float GainL, GainR;

            // Headphone HRTF approximation (used only when HeadphoneMode && SpatialEnabled)
            public float[] Scratch;
            public int ItdDelay;            // samples
            public int DelayPos;
            public float[] DelayL, DelayR;
            public float ShadowCoeff;
            public float ShadowL, ShadowR;  // low-pass state of the head shadow filter
            public bool ShadowLeftEar, ShadowRightEar;
        }

        // ------------------------------------------------------------------
        // Loading
        // ------------------------------------------------------------------

        public static readonly string[] AudioExtensions = { ".wav", ".mp3", ".aiff", ".aif", ".m4a", ".ogg", ".flac" };

        public void LoadKeyboardPack(Soundpack pack)
        {
            lock (_lock)
            {
                _sounds.Clear();
                LoadErrors.Clear();
                _lastKeyDown = null;
                _lastKeyUp = null;
                CurrentKeyboardPack = pack;
                if (pack == null) return;
                LoadDirectory(pack.FolderPath);
            }
        }

        private void LoadDirectory(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                foreach (string file in Directory.GetFiles(dir))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (!AudioExtensions.Contains(ext)) continue;
                    string name = Path.GetFileName(file);
                    try
                    {
                        var pcm = PcmSound.Load(file);
                        if (pcm != null && pcm.FrameCount > 0) _sounds[name] = pcm;
                        else LoadErrors.Add(name + ": empty or unsupported");
                    }
                    catch (Exception ex)
                    {
                        LoadErrors.Add(name + ": " + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                LoadErrors.Add(ex.Message);
            }
        }

        public void LoadMousePack(Soundpack pack)
        {
            lock (_lock)
            {
                _mouseFiles.Clear();
                _mouseSounds.Clear();
                CurrentMousePack = pack;
                if (pack == null || pack.Config == null) return;
                var dir = pack.FolderPath;
                var mapping = new (MouseButtonEvent ev, string key, bool up)[]
                {
                    (MouseButtonEvent.LeftDown, "left", false),
                    (MouseButtonEvent.LeftUp, "left", true),
                    (MouseButtonEvent.RightDown, "right", false),
                    (MouseButtonEvent.RightUp, "right", true),
                };
                foreach (var m in mapping)
                {
                    if (!pack.Config.Sounds.TryGetValue(m.key, out var ks)) continue;
                    var files = m.up ? ks.Up : ks.Down;
                    if (files == null || files.Count == 0) continue;
                    var existing = files.Where(f => File.Exists(Path.Combine(dir, f))).ToList();
                    if (existing.Count > 0) _mouseFiles[m.ev] = existing;
                }
                // Load all mouse audio files into the mouse sound cache
                foreach (string file in Directory.GetFiles(dir))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (!AudioExtensions.Contains(ext)) continue;
                    string name = Path.GetFileName(file);
                    try
                    {
                        var pcm = PcmSound.Load(file);
                        if (pcm != null && pcm.FrameCount > 0) _mouseSounds[name] = pcm;
                    }
                    catch (Exception ex) { LoadErrors.Add(name + ": " + ex.Message); }
                }
            }
        }

        // ------------------------------------------------------------------
        // Selection helpers (port of SoundpackConfigManager lookups)
        // ------------------------------------------------------------------

        public List<string> GetKeyDownFiles(string key)
        {
            var p = CurrentKeyboardPack;
            if (p?.Config == null) return new List<string>();
            if (key != null && p.Config.Sounds.TryGetValue(key, out var ks) && ks.Down.Count > 0) return ks.Down;
            if (p.Config.Sounds.TryGetValue(KeyMapper.DefaultKey, out var def) && def.Down.Count > 0) return def.Down;
            return new List<string>();
        }

        public List<string> GetKeyUpFiles(string key)
        {
            var p = CurrentKeyboardPack;
            if (p?.Config == null) return new List<string>();
            if (!p.SupportsKeyUp) return new List<string>();
            if (key != null && p.Config.Sounds.TryGetValue(key, out var ks) && ks.Up.Count > 0) return ks.Up;
            if (p.Config.Sounds.TryGetValue(KeyMapper.DefaultKey, out var def) && def.Up.Count > 0) return def.Up;
            return new List<string>();
        }

        public List<string> GetMouseFiles(MouseButtonEvent ev)
        {
            return _mouseFiles.TryGetValue(ev, out var list) ? list : null;
        }

        public bool HasKey(string key)
        {
            var p = CurrentKeyboardPack;
            return p?.Config != null && key != null && p.Config.Sounds.ContainsKey(key);
        }

        /// <summary>Picks a random sound skipping the immediately previous one when possible (SoundEngine.pickSound).</summary>
        public static string PickSound(List<string> sounds, string lastSound, Random rng = null)
        {
            if (sounds == null || sounds.Count == 0) return null;
            var fresh = sounds.Where(s => !string.Equals(s, lastSound, StringComparison.OrdinalIgnoreCase)).ToList();
            var pool = fresh.Count > 0 ? fresh : sounds;
            rng ??= Random.Shared;
            return pool[rng.Next(pool.Count)];
        }

        // ------------------------------------------------------------------
        // Playback
        // ------------------------------------------------------------------

        /// <summary>Returns true when a sound was triggered.</summary>
        public bool PlayForEvent(string keyName, bool isKeyDown, Random rng = null)
        {
            float azimuth = SpatialEnabled ? KeyMapper.AzimuthForKey(keyName) : 0f;
            return PlayForEvent(keyName, isKeyDown, azimuth, rng);
        }

        public bool PlayForEvent(string keyName, bool isKeyDown, float azimuth, Random rng = null)
        {
            if (!Enabled || AutoMuted) return false;
            lock (_lock)
            {
                var files = isKeyDown ? GetKeyDownFiles(keyName) : GetKeyUpFiles(keyName);
                string pick = PickSound(files, isKeyDown ? _lastKeyDown : _lastKeyUp, rng);
                if (pick == null) return false;
                if (isKeyDown) _lastKeyDown = pick; else _lastKeyUp = pick;
                return Enqueue(pick, KeyboardVolume, rng, null, azimuth);
            }
        }

        public bool PlayMouse(MouseButtonEvent ev, Random rng = null)
        {
            return PlayMouse(ev, 0f, rng);
        }

        public bool PlayMouse(MouseButtonEvent ev, float azimuth, Random rng = null)
        {
            if (!Enabled || AutoMuted) return false;
            lock (_lock)
            {
                var files = GetMouseFiles(ev);
                if (files == null || files.Count == 0) return false;
                string pick = PickSound(files, null, rng);
                return Enqueue(pick, MouseVolume, rng, _mouseSounds, azimuth);
            }
        }

        private bool Enqueue(string fileName, float sourceVolume, Random rng, Dictionary<string, PcmSound> cache = null, float azimuth = 0f)
        {
            cache ??= _sounds;
            if (!cache.TryGetValue(fileName, out var pcm)) return false;
            double pitchOffset = 0;
            if (PitchVariation > 0f)
            {
                rng ??= Random.Shared;
                pitchOffset = (rng.NextDouble() * 2.0 - 1.0) * PitchVariation;
            }
            double rate = pitchOffset == 0 ? 1.0 : Math.Pow(2.0, pitchOffset / 12.0);
            float gain = MasterVolume * sourceVolume;
            float panL = 1f, panR = 1f;
            bool useHrtf = SpatialEnabled && HeadphoneMode && Math.Abs(azimuth) > 0.5f;
            // In headphone (HRTF) mode the interaural delay + head shadow provide both the
            // timing and the level cue, so the plain pan law is not applied on top of it.
            if (SpatialEnabled && !useHrtf && azimuth != 0f) SpatialMath.PanGains(azimuth, out panL, out panR);
            var v = new Voice
            {
                Sound = pcm,
                Position = 0,
                Rate = rate * (pcm.SampleRate / OutSampleRate),
                GainL = gain * panL,
                GainR = gain * panR,
            };
            if (useHrtf)
            {
                // HRTF approximation: interaural time difference (Woodworth law, max 0.6 ms at 90 deg)
                // and a first-order low-pass "head shadow" on the far ear.
                float a = Math.Clamp(Math.Abs(azimuth), 0f, 90f);
                // Positive azimuth = source on the right (same convention as SpatialMath.PanGains),
                // so in that case the LEFT ear is the far one.
                bool leftIsFar = azimuth > 0f;
                v.ItdDelay = (int)Math.Round(0.0006 * Math.Sin(a * Math.PI / 180.0) * OutSampleRate);
                if (v.ItdDelay > 0)
                {
                    v.DelayL = new float[v.ItdDelay + 1];
                    v.DelayR = new float[v.ItdDelay + 1];
                }
                double fc = 4000.0 - 2500.0 * (a / 90.0);          // darker as the source moves to the side
                v.ShadowCoeff = (float)(1.0 - Math.Exp(-2.0 * Math.PI * fc / OutSampleRate));
                v.ShadowLeftEar = leftIsFar;
                v.ShadowRightEar = !leftIsFar;
            }
            _voices.Add(v);
            _lastPlaybackMs = Environment.TickCount64;
            EnsureOutput();
            return true;
        }

        private long _lastPlaybackMs;

        /// <summary>Stops the output device after the idle timeout (Thock's idleTimeoutSeconds). Call from a timer.</summary>
        public void StopIfIdle(int idleTimeoutSeconds)
        {
            if (idleTimeoutSeconds <= 0) return;
            WaveOutEvent output = null;
            lock (_lock)
            {
                if (_output == null || _voices.Count > 0) return;
                if (Environment.TickCount64 - _lastPlaybackMs < idleTimeoutSeconds * 1000L) return;
                output = _output;
                _output = null;
            }
            try { output.PlaybackStopped -= OnOutputStopped; } catch (Exception) { }
            try { output.Stop(); } catch (Exception) { }
            try { output.Dispose(); } catch (Exception) { }
        }

        // ------------------------------------------------------------------
        // Audio output
        // ------------------------------------------------------------------

        private void EnsureOutput()
        {
            if (_output != null) return;
            try
            {
                _provider = new MixProvider(this);
                var output = new WaveOutEvent { DesiredLatency = Math.Max(20, AudioBufferMs), NumberOfBuffers = 2, DeviceNumber = OutputDeviceNumber };
                output.PlaybackStopped += OnOutputStopped;
                output.Init(_provider);
                output.Play();
                _output = output;
            }
            catch (Exception ex)
            {
                LoadErrors.Add("audio output: " + ex.Message);
                _output = null;
            }
        }

        /// <summary>
        /// Called by NAudio when the sound device stops unexpectedly (device removed / default device changed).
        /// Re-creates the output on the new default device and resumes the already queued voices.
        /// </summary>
        private void OnOutputStopped(object sender, StoppedEventArgs e)
        {
            if (_disposed) return;
            WaveOutEvent old = null;
            lock (_lock)
            {
                if (!ReferenceEquals(sender, _output)) return;
                old = _output;
                _output = null;
            }
            try { old.PlaybackStopped -= OnOutputStopped; } catch (Exception) { }
            try { old.Dispose(); } catch (Exception) { }

            if (e != null && e.Exception != null)
                Log.Info("audio output stopped: " + e.Exception.Message);

            if (_recoveringOutput) return;
            _recoveringOutput = true;
            try
            {
                // If voices are still queued (sound was playing when the device went away), reopen.
                bool hasVoices;
                lock (_lock) hasVoices = _voices.Count > 0;
                if (!hasVoices) return;
                bool ok = false;
                for (int attempt = 0; attempt < 5 && !ok; attempt++)
                {
                    lock (_lock)
                    {
                        try
                        {
                            _provider = new MixProvider(this);
                            var output = new WaveOutEvent { DesiredLatency = Math.Max(20, AudioBufferMs), NumberOfBuffers = 2, DeviceNumber = OutputDeviceNumber };
                            output.PlaybackStopped += OnOutputStopped;
                            output.Init(_provider);
                            output.Play();
                            _output = output;
                            ok = true;
                        }
                        catch (Exception ex)
                        {
                            LoadErrors.Add("audio recover: " + ex.Message);
                            _output = null;
                        }
                    }
                    if (!ok) Thread.Sleep(300);
                }
                Log.Info(ok ? "audio output recovered on new device" : "audio output recovery failed");
            }
            finally { _recoveringOutput = false; }
        }

        /// <summary>Switches the output device (number from WaveOutEvent.DeviceNumber, -1 = default).</summary>
        public void SetOutputDevice(int deviceNumber)
        {
            if (deviceNumber == _outputDeviceNumber) return;
            _outputDeviceNumber = deviceNumber;
            OutputDeviceNumber = deviceNumber;
            WaveOutEvent old;
            lock (_lock) { old = _output; _output = null; }
            if (old != null)
            {
                try { old.PlaybackStopped -= OnOutputStopped; } catch (Exception) { }
                try { old.Stop(); } catch (Exception) { }
                try { old.Dispose(); } catch (Exception) { }
            }
            lock (_lock) { if (_voices.Count > 0) EnsureOutput(); }
        }

        /// <summary>Mix active voices into interleaved stereo float buffer.</summary>
        public int Render(float[] outData, int frames)
        {
            Array.Clear(outData, 0, frames * 2);
            lock (_lock)
            {
                for (int i = _voices.Count - 1; i >= 0; i--)
                {
                    var v = _voices[i];
                    if (v.ItdDelay <= 0)
                    {
                        Resampler.Mix(v.Sound, ref v.Position, v.Rate, outData, frames, v.GainL, v.GainR);
                    }
                    else
                    {
                        // Render into a scratch buffer, then apply the interaural delay and head shadow.
                        if (v.Scratch == null || v.Scratch.Length < frames * 2) v.Scratch = new float[frames * 2];
                        Array.Clear(v.Scratch, 0, frames * 2);
                        Resampler.Mix(v.Sound, ref v.Position, v.Rate, v.Scratch, frames, v.GainL, v.GainR);
                        int d = v.ItdDelay;
                        int ringLen = d + 1;
                        float c = Math.Clamp(v.ShadowCoeff, 0.001f, 1f);
                        for (int k = 0; k < frames; k++)
                        {
                            float xL = v.Scratch[k * 2];
                            float xR = v.Scratch[k * 2 + 1];
                            v.DelayL[v.DelayPos] = xL;
                            v.DelayR[v.DelayPos] = xR;
                            int rd = v.DelayPos - d; if (rd < 0) rd += ringLen;
                            float oL, oR;
                            if (v.ShadowLeftEar)
                            {
                                // left ear is far: delayed + low-passed (head shadow)
                                v.ShadowL += c * (v.DelayL[rd] - v.ShadowL);
                                oL = v.ShadowL;
                            }
                            else oL = xL;
                            if (v.ShadowRightEar)
                            {
                                v.ShadowR += c * (v.DelayR[rd] - v.ShadowR);
                                oR = v.ShadowR;
                            }
                            else oR = xR;
                            outData[k * 2] += oL;
                            outData[k * 2 + 1] += oR;
                            v.DelayPos = (v.DelayPos + 1) % ringLen;
                        }
                    }
                    if (v.Position >= v.Sound.FrameCount) _voices.RemoveAt(i);
                }
                OutputLimiter.Apply(outData, frames * 2, SoftClipping);
            }
            return frames;
        }

        public int ActiveVoices { get { lock (_lock) return _voices.Count; } }

        private sealed class MixProvider : IWaveProvider
        {
            private readonly SoundEngine _engine;
            private readonly float[] _buf = new float[BufferFrames * 2];
            private readonly byte[] _bytes = new byte[BufferFrames * 2 * 4];

            public MixProvider(SoundEngine engine) { _engine = engine; }
            public WaveFormat WaveFormat => WaveFormat.CreateIeeeFloatWaveFormat(OutSampleRate, OutChannels);

            public int Read(byte[] buffer, int offset, int count)
            {
                int frames = BufferFrames;
                if (count < frames * 8) frames = count / 8;
                if (frames <= 0) return 0;
                _engine.Render(_buf, frames);
                Buffer.BlockCopy(_buf, 0, _bytes, 0, frames * 8);
                Buffer.BlockCopy(_bytes, 0, buffer, offset, frames * 8);
                return frames * 8;
            }
        }

        // ------------------------------------------------------------------
        // Offline rendering (tests / WAV export)
        // ------------------------------------------------------------------

        /// <summary>
        /// Renders the pack's sound for a key event offline to a stereo float buffer
        /// starting at the given sample rate. Does not touch the live output.
        /// </summary>
        public float[] RenderEventOffline(string keyName, bool isKeyDown, int sampleRate, int maxFrames, out int framesWritten)
        {
            lock (_lock)
            {
                var files = isKeyDown ? GetKeyDownFiles(keyName) : GetKeyUpFiles(keyName);
                string pick = PickSound(files, null);
                framesWritten = 0;
                if (pick == null || !_sounds.TryGetValue(pick, out var pcm)) return Array.Empty<float>();
                var outData = new float[maxFrames * 2];
                double pos = 0;
                double rate = pcm.SampleRate / (double)sampleRate;
                framesWritten = Resampler.Mix(pcm, ref pos, rate, outData, maxFrames, 1f, 1f);
                OutputLimiter.Apply(outData, framesWritten * 2, SoftClipping);
                return outData;
            }
        }

        public void Dispose()
        {
            _disposed = true;
            try
            {
                WaveOutEvent o;
                lock (_lock) { o = _output; _output = null; }
                if (o != null)
                {
                    try { o.PlaybackStopped -= OnOutputStopped; } catch (Exception) { }
                    o.Stop();
                    o.Dispose();
                }
            }
            catch (Exception) { }
        }
    }

    public enum MouseButtonEvent
    {
        LeftDown, LeftUp, RightDown, RightUp
    }
}
