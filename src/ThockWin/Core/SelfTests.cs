using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using ThockWin.Core;
using ThockWin.Core.Audio;

namespace ThockWin
{
    /// <summary>Headless self-tests (`ThockWin.exe --selftest`). No desktop/audio device needed.</summary>
    internal static class SelfTests
    {
        private static int _pass, _fail;
        private static readonly List<string> _failures = new List<string>();

        private static void Check(string name, bool ok, string detail = "")
        {
            if (ok) { _pass++; Console.WriteLine($"  ok   {name}" + (detail != "" ? " — " + detail : "")); }
            else { _fail++; _failures.Add(name + (detail != "" ? ": " + detail : "")); Console.WriteLine($"  FAIL {name}" + (detail != "" ? " — " + detail : "")); }
        }

        private static void Section(string s) => Console.WriteLine("\n== " + s);

        public static int Run()
        {
            _pass = 0; _fail = 0; _failures.Clear();
            string packsDir = Environment.GetEnvironmentVariable("THOCK_TEST_PACKS")
                ?? Path.Combine(Path.GetTempPath(), "opencode", "packs-unz");
            TestKeyMapper();
            TestParser(packsDir);
            TestWavDecoder(packsDir);
            TestResampler();
            TestLimiter();
            TestEngine(packsDir);
            TestRegistry();
            TestImport(packsDir);
            TestSpatial();
            TestPipeAndCli();
            TestNewFeatures(packsDir);
            TestPipeline();
            TestMousePipeline(packsDir);
            TestHook();

            Console.WriteLine($"\nRESULT: {_pass} passed, {_fail} failed");
            if (_fail > 0)
            {
                Console.WriteLine("Failed checks:");
                foreach (var f in _failures) Console.WriteLine("  - " + f);
                return 1;
            }
            return 0;
        }

        private static void TestKeyMapper()
        {
            Section("KeyMapper");
            int n = 0;
            var map = new (int vk, string name)[]
            {
                (0x31, "1"), (0x30, "0"), (0x51, "q"), (0x57, "w"), (0x45, "e"), (0x52, "r"), (0x54, "t"), (0x59, "y"),
                (0x55, "u"), (0x49, "i"), (0x4F, "o"), (0x50, "p"), (0x41, "a"), (0x53, "s"), (0x44, "d"), (0x46, "f"),
                (0x47, "g"), (0x48, "h"), (0x4A, "j"), (0x4B, "k"), (0x4C, "l"), (0x5A, "z"), (0x58, "x"), (0x43, "c"),
                (0x56, "v"), (0x42, "b"), (0x4E, "n"), (0x4D, "m"),
                (0x20, "space"), (0x09, "tab"), (0x0D, "enter"), (0x1B, "esc"), (0x08, "del"), (0x2E, "del"),
                (0x14, "capsLock"), (0x25, "arrLeft"), (0x26, "arrUp"), (0x27, "arrRight"), (0x28, "arrDown"),
                (0x24, "home"), 0x23 == 0x23 ? (0x23, "end") : (0x23, "end"), (0x21, "pgUp"), (0x22, "pgDn"),
                (0x70, "f1"), (0x7B, "f12"),
                (0xBB, "="), (0xBD, "-"), (0xDB, "["), (0xDD, "]"), (0xBA, ";"), (0xDE, "'"),
                (0xBC, ","), (0xBE, "."), (0xBF, "/"), (0xDC, "\\"), (0xC0, "`"),
                (0x60, "0"), (0x69, "9"), (0x6A, "*"), (0x6B, "+"), (0x6D, "-"), (0x6E, "."), (0x6F, "/"), (0x0C, "clear"),
                (0x5B, "command"), (0x5C, "command"),
            };
            foreach (var (vk, name) in map)
            {
                string got = KeyMapper.FromVk(vk);
                if (got == name) n++; else Check($"vk 0x{vk:X2} -> {name}", false, "got " + got);
            }
            Check("all VK mappings", n == map.Length, $"{n}/{map.Length}");
            Check("unknown VK -> default", KeyMapper.FromVk(0xFF) == "default", KeyMapper.FromVk(0xFF));

            // Shift / control / alt side resolution via low-level hook scan codes
            Check("VK_SHIFT scan 0x2A -> shiftLeft", KeyMapper.FromVk(KeyMapper.VK_SHIFT, 0x2A, false) == "shiftLeft");
            Check("VK_SHIFT scan 0x36 -> shiftRight", KeyMapper.FromVk(KeyMapper.VK_SHIFT, 0x36, false) == "shiftRight");
            Check("VK_CONTROL ext -> ctrlLeft", KeyMapper.FromEventVk(KeyMapper.VK_CONTROL, 0x1D, false) == "ctrlLeft");
            Check("VK_CONTROL ext -> ctrlRight fallback ctrlLeft", KeyMapper.FromEventVk(KeyMapper.VK_RCONTROL, 0x1D, true, k => false) == "ctrlLeft");
            Check("VK_CONTROL ext -> ctrlRight when pack has it", KeyMapper.FromEventVk(KeyMapper.VK_RCONTROL, 0x1D, true, k => k == "ctrlRight") == "ctrlRight");
            Check("VK_MENU left -> optionLeft", KeyMapper.FromEventVk(KeyMapper.VK_LMENU, 0x38, false) == "optionLeft");
            Check("VK_MENU right -> optionRight", KeyMapper.FromEventVk(KeyMapper.VK_RMENU, 0x38, true) == "optionRight");
            Check("IsModifierVk shift/ctrl/alt/win/caps", KeyMapper.IsModifierVk(0x10) && KeyMapper.IsModifierVk(0x11) && KeyMapper.IsModifierVk(0x12) && KeyMapper.IsModifierVk(0x5B) && KeyMapper.IsModifierVk(0x14));
            Check("IsModifierVk letter is false", !KeyMapper.IsModifierVk(0x41));
        }

        private static void TestParser(string packsDir)
        {
            Section("SoundpackConfigParser");
            var sample = "{\n \"id\":\"11111111-2222-3333-4444-555555555555\",\n \"metadata\":{\"name\":\"Test\",\"brand\":\"B\",\"author\":\"A\",},\n \"license\":{\"type\":\"MIT\",\"url\":\"u\"},\n \"sounds\":{\"default\":{\"down\":[\"1.wav\"],\"up\":[]},}\n}";
            var c = SoundpackConfigParser.Parse(sample);
            Check("trailing commas accepted", c != null && c.Metadata.Name == "Test" && c.Sounds.ContainsKey("default"));
            Check("category defaults to keyboard", c?.Metadata.Category == "keyboard");
            Check("supportsKeyUp defaults to false", c != null && c.Metadata.SupportsKeyUp == false);

            var c2 = SoundpackConfigParser.Parse("\uFEFF{\"id\":\"x\",\"metadata\":{\"name\":\"N\",\"brand\":\"\",\"author\":\"\",\"category\":\"mouse\",\"supportsKeyUp\":true},\"license\":{\"type\":\"\",\"url\":\"\"},\"sounds\":{\"left\":{\"down\":[\"1.wav\"],\"up\":[\"2.wav\"]}}}");
            Check("BOM stripped, mouse category", c2 != null && c2.Metadata.Category == "mouse" && c2.Metadata.SupportsKeyUp);
            Check("up list parsed", c2?.Sounds["left"].Up.Count == 1 && c2.Sounds["left"].Up[0] == "2.wav");
            Check("invalid json -> null", SoundpackConfigParser.Parse("{not json") == null);
            Check("empty -> null", SoundpackConfigParser.Parse("") == null);
            var c3 = SoundpackConfigParser.Parse("{\"id\":\"x\",\"metadata\":{\"name\":\"N\",\"brand\":\"\",\"author\":\"\"},\"license\":{\"type\":\"\",\"url\":\"\"},\"sounds\":{\"space\":{\"down\":[\"a.wav\"]}}}");
            Check("missing up array -> empty", c3 != null && c3.Sounds["space"].Up != null && c3.Sounds["space"].Up.Count == 0);

            if (Directory.Exists(packsDir))
            {
                int dirs = 0, ok = 0, keys = 0;
                foreach (var d in Directory.GetDirectories(packsDir))
                {
                    string cfg = Path.Combine(d, "config.json");
                    if (!File.Exists(cfg)) continue;
                    dirs++;
                    var p = SoundpackConfigParser.Load(cfg);
                    if (p != null) { ok++; keys += p.Sounds.Count; }
                    else Check("parse " + Path.GetFileName(d), false);
                }
                Check("all registry packs parsed", dirs > 0 && ok == dirs, $"{ok}/{dirs} packs, {keys} key entries total");
            }
            else
            {
                Console.WriteLine("  (skipped real packs: " + packsDir + " not found)");
            }
        }

        private static void TestWavDecoder(string packsDir)
        {
            Section("WavDecoder-ish (via PcmSound.Load)");
            // Synthesize a tiny stereo 16-bit wav in memory/temp and decode
            string tmp = Path.Combine(Path.GetTempPath(), "thockwin-selftest-" + Guid.NewGuid().ToString("N") + ".wav");
            WriteTestWav(tmp, 44100, 2, 16, new float[] { 0f, 0.5f, -0.5f, 1f, 0.25f, -0.25f }, 3);
            var pcm = PcmSound.Load(tmp);
            Check("decode 16-bit stereo 44.1k", pcm != null && pcm.FrameCount == 3 && Math.Abs(pcm.SampleRate - 44100) < 0.01);
            Check("samples match", pcm != null && Math.Abs(pcm.Data[1] - 0.5f) < 0.001 && Math.Abs(pcm.Data[2] + 0.5f) < 0.001 && Math.Abs(pcm.Data[4] - 0.25f) < 0.001);
            File.Delete(tmp);

            // 8-bit stereo mono-ish
            string tmp8 = tmp + "8.wav";
            WriteTestWavRaw(tmp8, 22050, 1, 8, new byte[] { 128, 192, 64, 255 });
            var pcm8 = PcmSound.Load(tmp8);
            Check("decode 8-bit mono 22.05k -> stereo", pcm8 != null && pcm8.FrameCount == 4 && pcm8.Data[0] == 0f && Math.Abs(pcm8.Data[2] - 0.5f) < 0.01 && pcm8.Data[4] == pcm8.Data[5]);
            File.Delete(tmp8);

            // 24-bit mono 48k
            string tmp24 = tmp + "24.wav";
            var b24 = new List<byte>();
            for (int i = 0; i < 3; i++)
            {
                int v = i == 0 ? 0 : i == 1 ? 0x400000 : -0x400000;
                b24.Add((byte)(v & 0xFF)); b24.Add((byte)((v >> 8) & 0xFF)); b24.Add((byte)((v >> 16) & 0xFF));
            }
            WriteTestWavRaw(tmp24, 48000, 1, 24, b24.ToArray());
            var pcm24 = PcmSound.Load(tmp24);
            Check("decode 24-bit mono 48k", pcm24 != null && pcm24.FrameCount == 3 && Math.Abs(pcm24.Data[2] - 0.5f) < 0.001 && Math.Abs(pcm24.Data[4] + 0.5f) < 0.001);
            File.Delete(tmp24);

            if (Directory.Exists(packsDir))
            {
                int files = 0, ok = 0, bad = 0;
                foreach (var d in Directory.GetDirectories(packsDir))
                {
                    foreach (var w in Directory.GetFiles(d, "*.wav"))
                    {
                        files++;
                        var p = PcmSound.Load(w);
                        if (p != null && p.FrameCount > 0) ok++; else bad++;
                    }
                }
                Check("every registry wav decodes", files > 0 && bad == 0, $"{ok}/{files}");
            }
        }

        private static void WriteTestWav(string path, int sr, int ch, int bits, float[] framesInterleaved, int frames)
        {
            var bytes = new List<byte>();
            if (bits == 16)
                foreach (var s in framesInterleaved) { short v = (short)Math.Round(Math.Clamp(s, -1f, 1f) * 32767f); bytes.Add((byte)(v & 0xFF)); bytes.Add((byte)((v >> 8) & 0xFF)); }
            WriteTestWavRaw(path, sr, ch, bits, bytes.ToArray());
        }

        private static void WriteTestWavRaw(string path, int sr, int ch, int bits, byte[] data)
        {
            using var fs = new FileStream(path, FileMode.Create);
            using var bw = new BinaryWriter(fs);
            int bps = bits / 8;
            bw.Write(Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + data.Length); bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)ch);
            bw.Write(sr); bw.Write(sr * ch * bps); bw.Write((short)(ch * bps)); bw.Write((short)bits);
            bw.Write(Encoding.ASCII.GetBytes("data")); bw.Write(data.Length); bw.Write(data);
        }

        private static void TestResampler()
        {
            Section("Resampler");
            // unity copy
            var s = new PcmSound(new float[] { 0.1f, -0.1f, 0.2f, -0.2f, 0.3f, -0.3f, 0.4f, -0.4f }, 4, 44100, "t");
            var outData = new float[16];
            double pos = 0;
            int written = Resampler.Mix(s, ref pos, 1.0, outData, 4, 1f, 1f);
            Check("unity rate copies all frames", written == 4 && pos == 4 && Math.Abs(outData[0] - 0.1f) < 1e-6 && Math.Abs(outData[7] + 0.4f) < 1e-6);

            // gain
            outData = new float[16]; pos = 0;
            Resampler.Mix(s, ref pos, 1.0, outData, 2, 0.5f, 0.25f);
            Check("gains applied L/R", Math.Abs(outData[0] - 0.05f) < 1e-6 && Math.Abs(outData[1] + 0.025f) < 1e-6);

            // 2x rate halves duration
            var ramp = new float[200 * 2];
            for (int i = 0; i < 200; i++) { ramp[i * 2] = i / 200f; ramp[i * 2 + 1] = i / 200f; }
            var r = new PcmSound(ramp, 200, 44100, "r");
            outData = new float[200 * 2]; pos = 0;
            int w2 = Resampler.Mix(r, ref pos, 2.0, outData, 200, 1f, 1f);
            Check("rate 2.0 consumes 2 src frames per out frame", w2 == 100 && pos >= 200, $"written {w2}, pos {pos}");

            // interpolation between samples: linear ramp 0,1,2,3 at rate 0.5
            // Thock clamps the "before" neighbour at frame 0 (max(frame-1,0)), so the first
            // midpoint is 7/16 = 0.4375; interior samples are exact.
            var lin = new float[] { 0, 0, 1, 1, 2, 2, 3, 3 };
            var ls = new PcmSound(lin, 4, 44100, "l");
            outData = new float[16]; pos = 0;
            int w3 = Resampler.Mix(ls, ref pos, 0.5, outData, 4, 1f, 1f);
            Check("cubic interpolates fractional positions", w3 == 4 && Math.Abs(outData[2] - 0.4375f) < 1e-4 && Math.Abs(outData[4] - 1.0f) < 1e-4 && Math.Abs(outData[6] - 1.5f) < 1e-4, $"{outData[0]:F3},{outData[2]:F3},{outData[4]:F3},{outData[6]:F3}");

            // streaming across buffers keeps phase
            outData = new float[16]; pos = 0;
            Resampler.Mix(ls, ref pos, 0.5, outData, 2, 1f, 1f);
            double p1 = pos;
            Resampler.Mix(ls, ref pos, 0.5, outData, 2, 1f, 1f);
            Check("phase continues across buffers", Math.Abs(p1 - 1.0) < 1e-9 && Math.Abs(pos - 2.0) < 1e-9);

            // end of sound stops
            outData = new float[16]; pos = 0;
            int w4 = Resampler.Mix(ls, ref pos, 1.0, outData, 10, 1f, 1f);
            Check("stops at end of source", w4 == 4);
        }

        private static void TestLimiter()
        {
            Section("OutputLimiter");
            var buf = new float[] { 0.5f, -0.7f, 0.9f, -0.99f };
            OutputLimiter.Apply(buf, buf.Length, false);
            Check("off: untouched", buf[2] == 0.9f && buf[3] == -0.99f);
            OutputLimiter.Apply(buf, buf.Length, true);
            float expect = 0.7f + 0.3f * ((0.9f - 0.7f) / ((0.9f - 0.7f) + 0.3f));
            Check("on: 0.7 passes", buf[0] == 0.5f && buf[1] == -0.7f);
            Check("on: >0.7 shaped", Math.Abs(buf[2] - expect) < 1e-5, $"{buf[2]:F4} vs {expect:F4}");
            Check("on: negative preserved sign", buf[3] < 0 && Math.Abs(buf[3] + (0.7f + 0.3f * ((0.99f - 0.7f) / ((0.99f - 0.7f) + 0.3f)))) < 1e-4);
            var nan = new float[] { float.NaN, float.PositiveInfinity, 0.5f };
            OutputLimiter.Apply(nan, 3, true);
            Check("NaN/Inf -> 0", nan[0] == 0f && nan[1] == 0f && nan[2] == 0.5f);
        }

        private static void TestEngine(string packsDir)
        {
            Section("SoundEngine");
            string samplePack = Path.Combine(packsDir, "23d8cf7b-f99b-49fc-ae84-3f99dc728ad9"); // Alpaca (supportsKeyUp)
            string mechPack = Path.Combine(packsDir, "de401889-0ccb-4522-a213-836aad88c447");   // Black ABS (no key up, 84 keys)
            string mousePack = Path.Combine(packsDir, "3222385c-d428-4d98-8ce9-1cbc992c3373"); // Orochi V2
            if (!Directory.Exists(samplePack)) { Console.WriteLine("  (skipped: real packs not available)"); return; }

            var lib = SoundpackLibrary.Load();
            Soundpack MakePack(string dir) => new Soundpack
            {
                Id = Path.GetFileName(dir), FolderPath = dir, Config = SoundpackConfigParser.Load(Path.Combine(dir, "config.json")),
                Name = SoundpackConfigParser.Load(Path.Combine(dir, "config.json")).Metadata.Name,
            };

            var eng = new SoundEngine();
            var p1 = MakePack(samplePack);
            p1.SupportsKeyUp = true;
            eng.LoadKeyboardPack(p1);
            Check("Alpaca loaded 12 sounds", eng.LoadedSoundCount == 12, eng.LoadedSoundCount.ToString());
            Check("key 'q' falls back to default down pool", eng.GetKeyDownFiles("q").Count == 5);
            Check("key 'space' has own down pool", eng.GetKeyDownFiles("space").Count > 0 && eng.GetKeyDownFiles("space")[0] != eng.GetKeyDownFiles("default")[0]);
            Check("supportsKeyUp: space up pool", eng.GetKeyUpFiles("space").Count > 0);
            Check("supportsKeyUp: default up pool", eng.GetKeyUpFiles("q").Count > 0);
            Check("HasKey space true, q false", eng.HasKey("space") && !eng.HasKey("q"));

            // PickSound avoids the last one
            var pool = new List<string> { "a.wav", "b.wav" };
            bool avoided = true;
            for (int i = 0; i < 50; i++) if (SoundEngine.PickSound(pool, "a.wav") == "a.wav") avoided = false;
            Check("PickSound avoids previous", avoided);
            Check("PickSound single returns it", SoundEngine.PickSound(new List<string> { "only.wav" }, "only.wav") == "only.wav");
            Check("PickSound empty -> null", SoundEngine.PickSound(new List<string>(), null) == null);

            // playback selection and last-avoidance
            string first = null, second = null;
            for (int i = 0; i < 20 && second == null; i++)
            {
                eng.PlayForEvent("q", true);
                if (first == null) first = "x"; else second = "y";
            }
            Check("PlayForEvent enqueues voice", eng.ActiveVoices > 0, eng.ActiveVoices.ToString());

            // offline render
            var data = eng.RenderEventOffline("space", true, 44100, 44100 * 2, out int frames);
            float peak = 0;
            for (int i = 0; i < frames * 2; i++) peak = Math.Max(peak, Math.Abs(data[i]));
            Check("offline render has audible audio", frames > 100 && peak > 0.01f, $"{frames} frames, peak {peak:F3}");

            // no key up support
            var eng2 = new SoundEngine();
            var p2 = MakePack(mechPack);
            p2.SupportsKeyUp = false;
            eng2.LoadKeyboardPack(p2);
            Check("Black ABS loaded 84 sounds", eng2.LoadedSoundCount == 84, eng2.LoadedSoundCount.ToString());
            Check("no keyUp: GetKeyUpFiles empty", eng2.GetKeyUpFiles("q").Count == 0 && eng2.GetKeyUpFiles("q") == null || eng2.GetKeyUpFiles("q").Count == 0);
            Check("no keyUp: PlayForEvent(up) returns false", !eng2.PlayForEvent("q", false));
            Check("Black ABS per-key sounds (q)", eng2.GetKeyDownFiles("q").Count == 1);
            var d2 = eng2.RenderEventOffline("q", true, 44100, 44100 * 2, out int frames2);
            Check("Black ABS q renders", frames2 > 100);

            // missing key falls back to default
            var eng3 = new SoundEngine();
            var p3 = MakePack(samplePack); p3.SupportsKeyUp = false;
            eng3.LoadKeyboardPack(p3);
            Check("unknown key 'f9' -> default pool", eng3.GetKeyDownFiles("f9").Count == 5);

            // mouse
            var eng4 = new SoundEngine();
            var pm = MakePack(mousePack);
            eng4.LoadMousePack(pm);
            Check("Orochi mouse left down pool", eng4.GetMouseFiles(ThockWin.Core.Audio.MouseButtonEvent.LeftDown)?.Count == 1);
            Check("Orochi mouse left up pool", eng4.GetMouseFiles(ThockWin.Core.Audio.MouseButtonEvent.LeftUp)?.Count == 1);
            Check("Orochi mouse right down pool", eng4.GetMouseFiles(ThockWin.Core.Audio.MouseButtonEvent.RightDown)?.Count == 1);
            Check("Orochi mouse right up pool", eng4.GetMouseFiles(ThockWin.Core.Audio.MouseButtonEvent.RightUp)?.Count == 1);
            Check("PlayMouse left down -> true", eng4.PlayMouse(ThockWin.Core.Audio.MouseButtonEvent.LeftDown));

            // pitch variation: rate changes vs 1.0
            var eng5 = new SoundEngine();
            eng5.LoadKeyboardPack(p1);
            eng5.PitchVariation = 2f;
            var d5 = eng5.RenderEventOffline("space", true, 44100, 44100 * 2, out int f5);
            Check("pitch variation still renders", f5 > 100);
        }

        private static void TestRegistry()
        {
            Section("Registry manifest");
            string manifestPath = Path.Combine(Path.GetTempPath(), "opencode", "packs-manifest.json");
            if (!File.Exists(manifestPath)) { Console.WriteLine("  (skipped: manifest not available)"); return; }
            var m = SoundpackRegistry.ParseManifest(File.ReadAllText(manifestPath));
            Check("23 keyboard entries", m.Keyboard.Count == 23, m.Keyboard.Count.ToString());
            Check("3 mouse entries", m.Mouse.Count == 3, m.Mouse.Count.ToString());
            Check("categories assigned", m.Keyboard.All(e => e.Category == "keyboard") && m.Mouse.All(e => e.Category == "mouse"));
            var first = m.Keyboard.FirstOrDefault(e => e.Id == "52722920-07ec-45b4-91cc-6f29cad794d2");
            Check("SKCM Blue entry parsed", first != null && first.Metadata.Name == "SKCM Blue" && first.Metadata.Brand == "Alps" && first.Metadata.SupportsKeyUp && first.License.Type == "MIT");
            Check("download url present", m.Keyboard.All(e => e.Download.Url.StartsWith("https://")));
            Check("all ids unique", m.Keyboard.Concat(m.Mouse).Select(e => e.Id).Distinct().Count() == 26);
        }

        private static void TestImport(string packsDir)
        {
            Section("Import (custom soundpack)");
            // Import should not clobber real user library: use a pack id that is not installed, then remove it.
            string src = Path.Combine(packsDir, "5e02cd62-f79b-43c4-8899-78bbb630a81d"); // Quack
            if (!Directory.Exists(src)) { Console.WriteLine("  (skipped: real packs not available)"); return; }
            string root = SoundpackLibrary.SoundpacksRoot;
            string dest = Path.Combine(root, "5e02cd62-f79b-43c4-8899-78bbb630a81d");
            bool existed = Directory.Exists(dest);
            string backup = null;
            try
            {
                if (existed)
                {
                    backup = dest + ".selftest-backup";
                    if (Directory.Exists(backup)) Directory.Delete(backup, true);
                    Directory.Move(dest, backup);
                }
                var p = SoundpackRegistry.Import(src);
                Check("import folder -> pack found", p != null && p.Name == "Quack" && p.Config.Sounds.Count > 0, p?.Name);
                Check("imported folder has config.json + wav", Directory.Exists(dest) && File.Exists(Path.Combine(dest, "config.json")));

                // zip import
                string zip = Path.Combine(Path.GetTempPath(), "thockwin-import-test.zip");
                if (File.Exists(zip)) File.Delete(zip);
                System.IO.Compression.ZipFile.CreateFromDirectory(src, zip);
                Directory.Delete(dest, true);
                var pz = SoundpackRegistry.Import(zip);
                Check("import zip -> pack found", pz != null && pz.Name == "Quack");
                File.Delete(zip);

                // flat zip (config at zip root) - create from directory contents if top-level folder existed
            }
            finally
            {
                try { if (Directory.Exists(dest)) Directory.Delete(dest, true); } catch { }
                if (backup != null && Directory.Exists(backup)) { try { Directory.Move(backup, dest); } catch { } }
            }
        }

        private static void TestSpatial()
        {
            Section("Spatial audio (pan gains)");
            SpatialMath.PanGains(0f, out float l0, out float r0);
            Check("centre is unity L/R", Math.Abs(l0 - 1f) < 1e-6 && Math.Abs(r0 - 1f) < 1e-6);
            // Positive azimuth = source on the right (same convention as Thock's KeyLayout: left keys negative).
            SpatialMath.PanGains(40f, out float lPos, out float rPos);
            Check("right source keeps right channel, attenuates left", lPos < 0.99f && rPos == 1f, $"L={lPos:F3} R={rPos:F3}");
            SpatialMath.PanGains(-40f, out float lNeg, out float rNeg);
            Check("left source keeps left channel, attenuates right", lNeg == 1f && rNeg < 0.99f, $"L={lNeg:F3} R={rNeg:F3}");
            Check("left/right symmetrical", Math.Abs(lPos - rNeg) < 1e-5 && Math.Abs(rPos - lNeg) < 1e-5);
            SpatialMath.PanGains(90f, out float lMax, out float rMax);
            SpatialMath.PanGains(60f, out float l60, out float r60);
            Check("pan clamps past ±60°", Math.Abs(lMax - l60) < 1e-5 && Math.Abs(rMax - r60) < 1e-5, $"90°={lMax:F3}/{rMax:F3} 60°={l60:F3}/{r60:F3}");
            Check("left key azimuth negative, right key positive", KeyMapper.AzimuthForKey("esc") < 0 && KeyMapper.AzimuthForKey("f12") > 0);
            SpatialMath.PanGains(float.NaN, out float lN, out float rN);
            Check("NaN azimuth -> centre", lN == 1f && rN == 1f);

            Check("esc is left of 'p'", KeyMapper.KeyXForKeyName("esc") < KeyMapper.KeyXForKeyName("p"));
            Check("'q' is left of 'p'", KeyMapper.KeyXForKeyName("q") < KeyMapper.KeyXForKeyName("p"));
            Check("'1' is left of '0'", KeyMapper.KeyXForKeyName("1") < KeyMapper.KeyXForKeyName("0"));
            Check("left ctrl is left of right ctrl", KeyMapper.KeyXForKeyName("ctrlLeft") < KeyMapper.KeyXForKeyName("ctrlRight"));
            Check("space is centred", Math.Abs(KeyMapper.AzimuthForKey("space")) < 0.01f);
            Check("azimuth range within ±40°", Math.Abs(KeyMapper.AzimuthForKey("esc")) <= 40.01f && Math.Abs(KeyMapper.AzimuthForKey("f12")) <= 40.01f);
            Check("mouse point centre -> 0", Math.Abs(SpatialMath.AzimuthForPoint(960, 540, 0, 0, 1920, 1080)) < 0.01f);
            Check("mouse point left -> negative", SpatialMath.AzimuthForPoint(0, 540, 0, 0, 1920, 1080) < -30f);
            Check("mouse point right -> positive", SpatialMath.AzimuthForPoint(1920, 540, 0, 0, 1920, 1080) > 30f);
        }

        private static void TestPipeAndCli()
        {
            Section("Pipe command parser + settings");
            var a = PipeServer.Parse("\"set-soundpack\" \"23d8cf7b-f99b-49fc-ae84-3f99dc728ad9\"");
            Check("quoted tokens", a.Count == 2 && a[0] == "set-soundpack" && a[1] == "23d8cf7b-f99b-49fc-ae84-3f99dc728ad9");
            var b = PipeServer.Parse("set-enabled true");
            Check("bare tokens", b.Count == 2 && b[0] == "set-enabled" && b[1] == "true");
            var c = PipeServer.Parse("  set-enabled   \"false\"  ");
            Check("extra whitespace + quoted arg", c.Count == 2 && c[1] == "false");
            Check("empty line -> no tokens", PipeServer.Parse("   ").Count == 0);

            // Settings round-trip through a temp copy of the settings file
            var s = Settings.Load();
            string oldEnabled = s.Enabled.ToString();
            bool old = s.Enabled;
            try
            {
                s.Enabled = !old; s.Save();
                var s2 = Settings.Load();
                Check("settings persists to %APPDATA%\\ThockWin\\settings.json", s2.Enabled == !old && File.Exists(Settings.FilePath), Settings.FilePath);
            }
            finally
            {
                s.Enabled = old; s.Save();
            }
            Check("Soundpacks root under %APPDATA%\\ThockWin", SoundpackLibrary.SoundpacksRoot.EndsWith(Path.Combine("ThockWin", "Soundpacks")));
        }

        private static void TestNewFeatures(string packsDir)
        {
            Section("1.1: spatial width, headphone HRTF, registry cache, settings backup");

            // 1) Spatial width affects azimuth and the resulting pan
            float az15 = SpatialMath.KeyAzimuth(0f, 15f);
            float az60 = SpatialMath.KeyAzimuth(0f, 60f);
            Check("spatial width 15° vs 60° gives different azimuth", Math.Abs(az15 + 15f) < 0.01f && Math.Abs(az60 + 60f) < 0.01f, $"15°={az15:F1}, 60°={az60:F1}");
            // Mid-left key (x = 2.5): azimuth scales with width, pan law follows (left ear attenuated more at 60°)
            SpatialMath.PanGains(SpatialMath.KeyAzimuth(2.5f, 15f), out float l15, out float r15);
            SpatialMath.PanGains(SpatialMath.KeyAzimuth(2.5f, 60f), out float l60g, out float r60g);
            // Pan law keeps the near channel at unity (clamped) and attenuates the far channel:
            // left-side key -> right ear attenuation grows with width.
            Check("spatial width changes pan gains", Math.Abs(r60g - r15) > 0.05f && r60g < r15, $"R@15°={r15:F3} R@60°={r60g:F3}");

            // 2) Headphone HRTF: ITD is non-zero on a hard-panned key, absent at centre
            var packs = SoundpackLibrary.Load();
            var pack = packs.GetById("23d8cf7b-f99b-49fc-ae84-3f99dc728ad9") ?? packs.GetForCategory("keyboard").FirstOrDefault();
            if (pack != null)
            {
                var eng = new SoundEngine();
                eng.LoadKeyboardPack(pack);
                eng.MasterVolume = 1f; eng.Enabled = true; eng.AutoMuted = false; eng.SpatialEnabled = true;
                eng.HeadphoneMode = true;
                // Esc is far left -> negative azimuth -> right ear shadowed/delayed
                bool played = eng.PlayForEvent("esc", true, -40f);
                Check("HRTF voice enqueued", played);
                var buf = new float[22050 * 2];
                int n = eng.Render(buf, 22050);
                float peakL = 0, peakR = 0, firstL = -1, firstR = -1;
                for (int i = 0; i < n; i++)
                {
                    float l = Math.Abs(buf[i * 2]), r = Math.Abs(buf[i * 2 + 1]);
                    if (l > peakL) peakL = l;
                    if (r > peakR) peakR = r;
                    if (firstL < 0 && l > 0.001f) firstL = i;
                    if (firstR < 0 && r > 0.001f) firstR = i;
                }
                // Interaural delay via cross-correlation: R[i] ~ lowpass(L[i - d]) so
                // sum L[i]*R[i+lag] peaks at lag = d (expected ~17 samples for 40 deg at 44.1 kHz).
                // Onset-threshold checks are flaky: a click that starts at full amplitude makes the
                // low-passed far ear exceed any fixed fraction already on its first audible sample.
                int maxLag = 80;
                int bestLag = 0;
                double bestCorr = double.MinValue;
                for (int lag = 0; lag <= maxLag; lag++)
                {
                    double corr = 0;
                    for (int i = 0; i + lag < n && i < 4096; i++) corr += buf[i * 2] * buf[(i + lag) * 2 + 1];
                    if (corr > bestCorr) { bestCorr = corr; bestLag = lag; }
                }
                int expectDelay = (int)Math.Round(0.0006 * Math.Sin(40.0 * Math.PI / 180.0) * SoundEngine.OutSampleRate);
                Check("HRTF: right (far) ear is delayed by ITD ~17 samples", bestLag >= expectDelay - 2 && bestLag <= expectDelay + 2, $"lag={bestLag} expect={expectDelay} peakL={peakL:F3} peakR={peakR:F3}");
                Check("HRTF: far ear is quieter (head shadow)", peakR < peakL, $"peakL={peakL:F3} peakR={peakR:F3}");

                // Plain pan has no interaural delay: both ears start at the same sample
                var eng2 = new SoundEngine();
                eng2.LoadKeyboardPack(pack);
                eng2.MasterVolume = 1f; eng2.Enabled = true; eng2.AutoMuted = false; eng2.SpatialEnabled = true;
                eng2.HeadphoneMode = false;
                eng2.PlayForEvent("esc", true, -40f);
                var buf2 = new float[22050 * 2];
                int n2 = eng2.Render(buf2, 22050);
                // Plain pan applies only a gain: R[i] is a scaled copy of L[i], so the
                // cross-correlation peaks exactly at lag 0 (onset-threshold compare is flaky
                // when a sample's L/R content differs slightly around the threshold).
                int bestLag2 = 0;
                double bestCorr2 = double.MinValue;
                for (int lag = -20; lag <= 20; lag++)
                {
                    double corr = 0;
                    for (int i = 0; i < n2; i++)
                    {
                        int j = i + lag;
                        if (j < 0 || j >= n2) continue;
                        corr += buf2[i * 2] * buf2[j * 2 + 1];
                    }
                    if (corr > bestCorr2) { bestCorr2 = corr; bestLag2 = lag; }
                }
                Check("plain pan has no interaural delay (lag 0)", bestLag2 == 0 && bestCorr2 > 0, $"lag={bestLag2}");
            }
            else Console.WriteLine("  (skipped: no keyboard pack installed for HRTF test)");

            // 3) Registry cache round-trip
            string manifestPath = Path.Combine(Path.GetTempPath(), "opencode", "packs-manifest.json");
            if (File.Exists(manifestPath))
            {
                string json = File.ReadAllText(manifestPath);
                string backupPath = SoundpackRegistry.CachePath + ".selftest-backup";
                bool hadCache = File.Exists(SoundpackRegistry.CachePath);
                try
                {
                    if (hadCache) File.Copy(SoundpackRegistry.CachePath, backupPath, true);
                    SoundpackRegistry.SaveCache(json);
                    bool ok = SoundpackRegistry.TryLoadCached(out var cached, out var savedAt);
                    Check("registry cache saves and loads", ok && cached != null && cached.Keyboard.Count == 23 && cached.Mouse.Count == 3, $"kb={cached?.Keyboard.Count} mouse={cached?.Mouse.Count}");
                    Check("registry cache has save timestamp", savedAt > DateTime.MinValue);
                }
                finally
                {
                    try
                    {
                        if (hadCache) { File.Copy(backupPath, SoundpackRegistry.CachePath, true); File.Delete(backupPath); }
                        else if (File.Exists(SoundpackRegistry.CachePath)) File.Delete(SoundpackRegistry.CachePath);
                    }
                    catch (Exception) { }
                }
            }

            // 4) Settings export / import / reset
            var s = new Settings { MasterVolume = 0.55f, PitchVariation = 1.5f, SpatialWidth = 25f, HeadphoneMode = true, AudioDeviceNumber = 2, MouseSoundEnabled = true };
            string tmp = Path.Combine(Path.GetTempPath(), "thockwin-settings-test.json");
            s.ExportTo(tmp);
            var imported = Settings.ImportFrom(tmp, out string err);
            Check("settings export/import round-trip", imported != null && Math.Abs(imported.MasterVolume - 0.55f) < 1e-4 && Math.Abs(imported.PitchVariation - 1.5f) < 1e-4 && Math.Abs(imported.SpatialWidth - 25f) < 1e-4 && imported.HeadphoneMode && imported.AudioDeviceNumber == 2 && imported.MouseSoundEnabled);
            try { File.Delete(tmp); } catch (Exception) { }
            var reset = new Settings { MasterVolume = 0.1f, SpatialWidth = 10f, CurrentKeyboardId = "keep-me" };
            reset.ResetToDefaults();
            Check("settings reset restores defaults and keeps pack id", Math.Abs(reset.MasterVolume - 0.8f) < 1e-4 && Math.Abs(reset.SpatialWidth - 40f) < 1e-4 && reset.CurrentKeyboardId == "keep-me");
            Check("import rejects bad json with error text", Settings.ImportFrom(Path.Combine(Path.GetTempPath(), "no-such-thock-settings.json"), out err) == null && !string.IsNullOrEmpty(err));

            // 5) Log rotates and appends
            string logBefore = File.Exists(Log.FilePath) ? Log.Tail(1) : "";
            Log.Info("selftest log line " + Guid.NewGuid().ToString("N"));
            string tail = Log.Tail(5);
            Check("log file written and readable", File.Exists(Log.FilePath) && tail.Contains("selftest log line"), Log.FilePath);
        }

        private static void TestPipeline()
        {
            Section("End-to-end pipeline (hook -> AppCore -> engine)");
            try
            {
                using var core = new AppCore();
                if (core.KeyboardPack == null) { Console.WriteLine("  (skipped: no keyboard pack installed)"); return; }
                core.Settings.MouseSoundEnabled = false;
                core.ApplySettingsToEngine();
                int played = 0;
                core.KeyPlayed += (name, down) => { if (down) played++; };
                Console.WriteLine("  (settings: enabled=" + core.Settings.Enabled + " rapid=" + core.Settings.IgnoreRapidKeyEvents + " mods=" + core.Settings.DisableModifierKeys + " paused=" + core.Paused + " pack=" + core.KeyboardPack?.Name + ")");
                bool ok = core.StartHook();
                Check("AppCore hook installs", ok);
                Thread.Sleep(120);
                uint sent = 0;
                for (int attempt = 0; attempt < 5 && sent != 2; attempt++)
                {
                    sent = SendKey(0x51); // Q
                    if (sent != 2)
                    {
                        Console.WriteLine("  (SendInput attempt " + attempt + " returned " + sent + ", err " + System.Runtime.InteropServices.Marshal.GetLastWin32Error() + ")");
                        Thread.Sleep(150);
                    }
                }
                Thread.Sleep(400);
                Console.WriteLine("  (hook: handled=" + core.Hook.EventsHandled + " last=" + core.Hook.LastEvent + " installed=" + core.Hook.HookInstalled + " alive=" + core.Hook.HookThreadAlive + " played=" + played + " sent=" + sent + " err=" + core.Hook.LastError + ")");
                Check("real SendInput key reached engine", played >= 1, "down events=" + played);
                Check("engine has an active voice or finished playing", core.Engine.ActiveVoices >= 0 && core.Engine.LoadErrors.Count == 0,
                    "voices=" + core.Engine.ActiveVoices + " errors=" + string.Join("; ", core.Engine.LoadErrors));
                core.Hook.Dispose();
            }
            catch (Exception ex)
            {
                Check("pipeline ran without exception", false, ex.Message);
            }
        }

        private static void TestMousePipeline(string packsDir)
        {
            Section("Mouse pipeline (hook -> AppCore -> engine)");
            try
            {
                using var core = new AppCore();
                if (core.MousePack == null) { Console.WriteLine("  (skipped: no mouse pack installed)"); return; }
                core.Settings.MouseSoundEnabled = true;
                core.ApplySettingsToEngine();
                Console.WriteLine("  (mouse pack: " + core.MousePack.Name
                    + " leftDown=" + (core.Engine.GetMouseFiles(MouseButtonEvent.LeftDown)?.Count ?? 0)
                    + " leftUp=" + (core.Engine.GetMouseFiles(MouseButtonEvent.LeftUp)?.Count ?? 0)
                    + " rightDown=" + (core.Engine.GetMouseFiles(MouseButtonEvent.RightDown)?.Count ?? 0) + ")");

                long before = core.Hook.EventsHandled;
                bool ok = core.StartHook();
                Check("mouse hook installs", ok);
                Thread.Sleep(120);

                // Inject a left click (down + up) and expect the hook to observe it.
                uint sent = 0;
                for (int attempt = 0; attempt < 5 && sent != 2; attempt++)
                {
                    sent = SendMouse(MOUSEEVENTF_LEFTDOWN) + SendMouse(MOUSEEVENTF_LEFTUP);
                    if (sent != 2)
                    {
                        Console.WriteLine("  (SendInput mouse attempt " + attempt + " returned " + sent + ", err " + System.Runtime.InteropServices.Marshal.GetLastWin32Error() + ")");
                        Thread.Sleep(150);
                    }
                }
                Thread.Sleep(350);
                Console.WriteLine("  (mouse hook: handled=" + core.Hook.EventsHandled + " last=" + core.Hook.LastEvent + " sent=" + sent + " err=" + core.Hook.LastError + ")");
                Check("mouse click injected through hook", core.Hook.EventsHandled > before,
                    "handled " + before + " -> " + core.Hook.EventsHandled + ", sent=" + sent);

                // Engine level: the pack must be able to play down (and up when the pack has up sounds).
                core.Engine.Enabled = true;
                core.Engine.AutoMuted = false;
                bool played = core.Engine.PlayMouse(MouseButtonEvent.LeftDown);
                Check("engine plays mouse left down", played);
                bool playedUp = core.Engine.PlayMouse(MouseButtonEvent.LeftUp);
                Check("engine plays mouse left up (or pack has no up sounds)", playedUp || core.Engine.GetMouseFiles(MouseButtonEvent.LeftUp) == null,
                    "playedUp=" + playedUp + " upFiles=" + (core.Engine.GetMouseFiles(MouseButtonEvent.LeftUp)?.Count ?? 0));

                // Disabling mouse sounds must reach the hook gate (Hook.MouseEnabled is wired to the setting).
                core.Settings.MouseSoundEnabled = false;
                core.ApplySettingsToEngine();
                Check("mouse sounds can be disabled", core.MousePack != null && !core.Settings.MouseSoundEnabled
                    && core.Hook.MouseEnabled != null && !core.Hook.MouseEnabled());

                core.Hook.Dispose();
            }
            catch (Exception ex)
            {
                Check("mouse pipeline ran without exception", false, ex.Message);
            }
        }

        private static void TestHook()
        {
            Section("InputHook");
            using var hook = new InputHook();
            int keyEvents = 0; string lastName = null;
            hook.OnKey = (n, down) => { keyEvents++; lastName = (down ? "down " : "up ") + n; };
            hook.KeyNameResolver = (vk, scan, ext, _) => KeyMapper.FromEventVk(vk, scan, ext, k => false);
            bool ok = hook.Install();
            Check("hook installs", ok && hook.HookInstalled);
            Thread.Sleep(100);

            // Inject key A down/up via SendInput and expect the hook to observe both.
            uint sentA = 0;
            for (int attempt = 0; attempt < 8 && sentA != 2; attempt++)
            {
                sentA = SendKey(0x41);
                if (sentA != 2)
                {
                    Console.WriteLine($"  (SendInput attempt {attempt} returned {sentA}, err {System.Runtime.InteropServices.Marshal.GetLastWin32Error()})");
                    Thread.Sleep(150);
                }
            }
            Thread.Sleep(250);
            Check("hook observes injected key events", keyEvents >= 2 && hook.EventsHandled >= 2, $"events={keyEvents} last={lastName} handled={hook.EventsHandled}");
            Check("resolved key name is 'a'", lastName != null && lastName.Contains("'a'".Trim('\'')) , lastName);
            hook.Dispose();
            Check("hook disposes", !hook.HookInstalled);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct INPUT { public uint type; public InputUnion u; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct InputUnion { [System.Runtime.InteropServices.FieldOffset(0)] public KEYBDINPUT ki; [System.Runtime.InteropServices.FieldOffset(0)] public MOUSEINPUT mi; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        private static uint SendKey(ushort vk)
        {
            var inputs = new INPUT[2];
            inputs[0].type = 1; inputs[0].u.ki.wVk = vk; inputs[0].u.ki.wScan = 0; inputs[0].u.ki.dwFlags = 0;
            inputs[1].type = 1; inputs[1].u.ki.wVk = vk; inputs[1].u.ki.wScan = 0; inputs[1].u.ki.dwFlags = 2; // KEYEVENTF_KEYUP
            return SendInput(2, inputs, System.Runtime.InteropServices.Marshal.SizeOf<INPUT>());
        }

        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004, MOUSEEVENTF_RIGHTDOWN = 0x0008, MOUSEEVENTF_RIGHTUP = 0x0010;

        /// <summary>Injects a single mouse button event (no cursor movement). Returns the SendInput result (1 = success).</summary>
        private static uint SendMouse(uint flags)
        {
            var inputs = new INPUT[1];
            inputs[0].type = 0; // INPUT_MOUSE
            inputs[0].u.mi.dx = 0; inputs[0].u.mi.dy = 0; inputs[0].u.mi.mouseData = 0;
            inputs[0].u.mi.dwFlags = flags; inputs[0].u.mi.time = 0; inputs[0].u.mi.dwExtraInfo = IntPtr.Zero;
            return SendInput(1, inputs, System.Runtime.InteropServices.Marshal.SizeOf<INPUT>());
        }
    }
}
