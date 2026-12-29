using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ThockWin.Core;
using ThockWin.Core.Audio;
using ThockWin.UI;

namespace ThockWin
{
    internal static class Program
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        private static bool _consoleReady;
        private static bool _exceptionHandlersHooked;

        /// <summary>Installs global exception handlers exactly once.</summary>
        private static void SetupExceptionHandlers()
        {
            if (_exceptionHandlersHooked) return;
            _exceptionHandlersHooked = true;
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error("UnhandledException", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));
            System.Windows.Forms.Application.ThreadException += (s, e) => Log.Error("ThreadException", e.Exception);
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Log.Error("UnobservedTaskException", e.Exception); e.SetObserved(); };
        }

        private static void SetupConsole()
        {
            if (_consoleReady) return;
            _consoleReady = true;
            try { AttachConsole(-1); } catch (Exception) { }
            try { Console.OutputEncoding = Encoding.UTF8; } catch (Exception) { }
            try { Console.InputEncoding = Encoding.UTF8; } catch (Exception) { }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            SetupExceptionHandlers();
            Settings.Load().EnsureAutoStartPath();
            if (args.Length > 0) SetupConsole();
            if (args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();
                try
                {
                    switch (cmd)
                    {
                        case "--help": case "-h": case "/?": return CliHelp();
                        // thock-cli compatible verbs (original macOS CLI: `thock-cli ls`, `thock-cli set-soundpack ...`)
                        case "ls": case "--list": return CliList(args.Skip(1).ToArray());
                        case "set-soundpack": case "--set-soundpack": return CliSet(args.Skip(1).ToArray());
                        case "set-enabled": case "--set-enabled": return CliSetEnabled(args.Skip(1).ToArray());
                        case "--next": return CliCycle(+1);
                        case "--prev": return CliCycle(-1);
                        case "--toggle": return CliToggle();
                        case "--test": return CliTest(args.Skip(1).ToArray());
                        case "--registry": return CliRegistry(args.Skip(1).ToArray()).GetAwaiter().GetResult();
                        case "--install": return CliRegistryInstall(args.Skip(1).ToArray()).GetAwaiter().GetResult();
                        case "--import": return CliImport(args.Skip(1).ToArray());
                        case "--render": return CliRender(args.Skip(1).ToArray());
                        case "--pipe": return CliPipe(args.Skip(1).ToArray());
                        case "--selftest": return SelfTests.Run();
                        case "--dpi": return DpiDiagnostics.Run();
                        case "--autostart": return CliAutoStart(args.Skip(1).ToArray());
                        case "--idle-timeout": return CliIdleTimeout(args.Skip(1).ToArray());
                        case "--log": return CliLog(args.Skip(1).ToArray());
                        case "--diag": return CliDiag().GetAwaiter().GetResult();
                        case "--run": StartGui(new[] { "--minimized" }); return 0;
                        case "--background": StartGui(new[] { "--minimized" }); return 0;
                        case "--minimized": StartGui(args); return 0;
                        default:
                            Console.Error.WriteLine("Unknown command: " + args[0] + " (try --help)");
                            return 2;
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Error: " + ex.Message);
                    return 1;
                }
            }
            StartGui(args);
            return 0;
        }

        private static void StartGui(string[] args)
        {
            bool minimized = args.Contains("--minimized");
            using var single = new Mutex(true, "Local\\ThockWin.SingleInstance", out bool isFirst);
            if (!isFirst)
            {
                // Already running: forward the startup command to the existing instance, then exit.
                // Plain launch (no args) brings the window up; --background stays silent in the tray.
                NotifyRunningInstance(minimized ? "noop" : "show");
                return;
            }
            ApplicationConfiguration.Initialize();
            try
            {
                System.Windows.Forms.Application.Run(new MainForm(minimized, ""));
            }
            catch (Exception ex)
            {
                Log.Error("GUI", ex);
                throw;
            }
        }

        /// <summary>Sends a raw command line to the running app's \\.\pipe\thock (thock-cli style).</summary>
        private static int CliPipe(string[] args)
        {
            if (args.Length == 0) { Console.Error.WriteLine("Usage: --pipe \"set-soundpack <uuid>\" | --pipe \"set-enabled true\""); return 2; }
            string line = string.Join(" ", args);
            try
            {
                using var client = new System.IO.Pipes.NamedPipeClientStream(".", PipeServer.PipeName, System.IO.Pipes.PipeDirection.Out);
                client.Connect(1500);
                using var w = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
                w.WriteLine(line);
                Console.WriteLine("Sent to pipe: " + line);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Error: Thock pipe not found (is ThockWin running?). " + ex.Message);
                return 1;
            }
        }

        private static int CliHelp()
        {
            Console.WriteLine(@"Thock for Windows — mechanical keyboard & mouse sounds
Usage:
  ThockWin.exe                 Open settings window (starts background sounds)
  ThockWin.exe --background    Start in tray only
  ThockWin.exe ls [--json]        (same as --list; thock-cli compatible)
  ThockWin.exe set-soundpack <name|uuid> [--brand <b>] [--author <a>] [--mouse]
  ThockWin.exe set-enabled true|false
  ThockWin.exe --list [--json]
  ThockWin.exe --set-soundpack <name|uuid> [--brand <b>] [--author <a>] [--mouse]
  ThockWin.exe --next | --prev | --toggle
  ThockWin.exe --pipe 'set-soundpack <uuid>'   (send raw command to \\.\pipe\thock)
  Pipe \\.\pipe\thock accepts: set-soundpack <uuid> | set-enabled true|false
  ThockWin.exe --registry [--json]
  ThockWin.exe --install <name|uuid> | --install --all
  ThockWin.exe --import <folder|zip|config.json>
  ThockWin.exe --test <key> [--pack <name>] [--up]
  ThockWin.exe --render <key> <out.wav> [--pack <name>] [--up] [--pitch 0] [--soft] [--volume 1]
  ThockWin.exe --autostart [on|off|status]
  ThockWin.exe --idle-timeout [seconds]
  ThockWin.exe --log [clear]  — показать/очистить %APPDATA%\ThockWin\log.txt
  ThockWin.exe --selftest
  ThockWin.exe --diag
  ThockWin.exe --help");
            return 0;
        }

        private static int CliAutoStart(string[] args)
        {
            string a = args.Length > 0 ? args[0].ToLowerInvariant() : "status";
            if (a == "on" || a == "enable" || a == "1")
            {
                AutoStartManager.Set(true);
                var s = Settings.Load(); s.AutoStart = true; s.Save();
                Console.WriteLine("Autostart enabled: " + AutoStartManager.ExecutablePath() + " --background");
            }
            else if (a == "off" || a == "disable" || a == "0")
            {
                AutoStartManager.Set(false);
                var s = Settings.Load(); s.AutoStart = false; s.Save();
                Console.WriteLine("Autostart disabled");
            }
            else
            {
                Console.WriteLine("Autostart: " + (AutoStartManager.IsEnabled() ? "on" : "off"));
            }
            return 0;
        }

        private static int CliIdleTimeout(string[] args)
        {
            var s = Settings.Load();
            if (args.Length == 0)
            {
                Console.WriteLine("Idle timeout: " + s.IdleTimeoutSeconds + " s (0 = keep output device always open)");
                return 0;
            }
            if (int.TryParse(args[0], out int sec) && sec >= 0 && sec <= 3600)
            {
                s.IdleTimeoutSeconds = sec;
                s.Save();
                Console.WriteLine("Idle timeout set to " + sec + " s");
                return 0;
            }
            Console.Error.WriteLine("Usage: --idle-timeout [seconds 0..3600]");
            return 2;
        }

        private static int CliList(string[] args)
        {
            var lib = SoundpackLibrary.Load();
            if (args.Contains("--json"))
            {
                Console.WriteLine("[");
                for (int i = 0; i < lib.Packs.Count; i++)
                {
                    var p = lib.Packs[i];
                    Console.WriteLine("  " + System.Text.Json.JsonSerializer.Serialize(new
                    {
                        id = p.Id, name = p.Name, brand = p.Brand, author = p.Author,
                        category = p.Category, supportsKeyUp = p.SupportsKeyUp, path = p.FolderPath
                    }) + (i + 1 < lib.Packs.Count ? "," : ""));
                }
                Console.WriteLine("]");
                return 0;
            }
            if (lib.Packs.Count == 0)
            {
                Console.WriteLine("No soundpacks installed in " + SoundpackLibrary.SoundpacksRoot);
                return 0;
            }
            var s = Settings.Load();
            foreach (var cat in new[] { "keyboard", "mouse" })
            {
                var list = lib.Packs.Where(p => p.Category == cat).OrderBy(p => p.Name).ToList();
                if (list.Count == 0) continue;
                Console.WriteLine(char.ToUpper(cat[0]) + cat.Substring(1) + ":");
                int nw = list.Max(p => p.Name.Length);
                foreach (var p in list)
                {
                    string cur = (cat == "keyboard" ? s.CurrentKeyboardId == p.Id : s.CurrentMouseId == p.Id) ? "*" : " ";
                    Console.WriteLine($" {cur} {p.Name.PadRight(nw)}  by {p.Author}  ({p.Brand})  {p.Id}");
                }
                Console.WriteLine();
            }
            if (lib.Errors.Count > 0)
            {
                Console.WriteLine("Skipped folders:");
                foreach (var e in lib.Errors) Console.WriteLine("  " + e);
            }
            return 0;
        }

        private static int CliSet(string[] args)
        {
            if (args.Length == 0) { Console.Error.WriteLine("Usage: --set-soundpack <name|uuid> [--brand b] [--author a] [--mouse]"); return 2; }
            string query = null, brand = null, author = null; string cat = "keyboard";
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--brand" && i + 1 < args.Length) brand = args[++i];
                else if (args[i] == "--author" && i + 1 < args.Length) author = args[++i];
                else if (args[i] == "--mouse") cat = "mouse";
                else if (args[i] == "--keyboard") cat = "keyboard";
                else if (query == null) query = args[i];
            }
            var lib = SoundpackLibrary.Load();
            var p = lib.Resolve(query, cat, brand, author);
            if (p == null) { Console.Error.WriteLine($"Error: no {cat} soundpack matching '{query}'."); return 1; }
            var s = Settings.Load();
            if (cat == "mouse") s.CurrentMouseId = p.Id; else s.CurrentKeyboardId = p.Id;
            s.Save();
            // Notify running instance (if any) via named event file
            NotifyRunningInstance("set:" + p.Id);
            Console.WriteLine($"Selected {p.Category}: {p.Name} ({p.Brand}) by {p.Author}");
            return 0;
        }

        private static int CliCycle(int dir)
        {
            var s = Settings.Load();
            var lib = SoundpackLibrary.Load();
            var list = lib.GetForCategory("keyboard");
            if (list.Count == 0) { Console.Error.WriteLine("No keyboard soundpacks installed."); return 1; }
            int idx = list.FindIndex(p => p.Id == s.CurrentKeyboardId);
            int next = ((idx < 0 ? 0 : idx) + dir) % list.Count;
            if (next < 0) next += list.Count;
            s.CurrentKeyboardId = list[next].Id;
            s.Save();
            NotifyRunningInstance("set:" + list[next].Id);
            Console.WriteLine($"{list[next].Name} (selected, will apply in running app)");
            return 0;
        }

        private static int CliSetEnabled(string[] args)
        {
            if (args.Length == 0) { Console.Error.WriteLine("Usage: set-enabled true|false"); return 2; }
            string a = args[0].ToLowerInvariant();
            bool enabled;
            switch (a)
            {
                case "true": case "1": case "yes": case "on": enabled = true; break;
                case "false": case "0": case "no": case "off": enabled = false; break;
                default: Console.Error.WriteLine($"Invalid value for set-enabled: '{a}'"); return 2;
            }
            var s = Settings.Load();
            s.Enabled = enabled;
            s.Save();
            NotifyRunningInstance("enabled:" + (enabled ? "1" : "0"));
            Console.WriteLine(enabled ? "Enabled" : "Disabled");
            return 0;
        }

        private static int CliToggle()
        {
            var s = Settings.Load();
            s.Enabled = !s.Enabled;
            s.Save();
            NotifyRunningInstance("toggle");
            Console.WriteLine(s.Enabled ? "Enabled" : "Disabled");
            return 0;
        }

        private static void NotifyRunningInstance(string command)
        {
            try
            {
                string dir = Path.Combine(Settings.Dir, "cmd");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".txt");
                File.WriteAllText(file, command);
            }
            catch (Exception) { }
        }

        private static int CliTest(string[] args)
        {
            if (args.Length == 0) { Console.Error.WriteLine("Usage: --test <key> [--pack name] [--up]   e.g. --test space --pack Alpaca"); return 2; }
            string packName = null; bool up = false; string key = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--pack" && i + 1 < args.Length) packName = args[++i];
                else if (args[i] == "--up") up = true;
                else if (key == null) key = args[i];
            }
            key ??= "space";
            var s = Settings.Load();
            var lib = SoundpackLibrary.Load();
            var p = packName != null ? lib.Resolve(packName, "keyboard") : lib.GetById(s.CurrentKeyboardId) ?? lib.GetForCategory("keyboard").FirstOrDefault();
            if (p == null) { Console.Error.WriteLine($"Error: no keyboard soundpack matching '{packName ?? "(current)"}'."); return 1; }
            var eng = new SoundEngine();
            eng.LoadKeyboardPack(p);
            Console.WriteLine($"Pack: {p.Name} loaded {eng.LoadedSoundCount} sounds (errors {eng.LoadErrors.Count})");
            using var core = new AppCore();
            core.Engine.MasterVolume = 0.8f;
            bool played = core.Engine.PlayForEvent(key, !up);
            Console.WriteLine(played ? $"Played '{(up ? "up " : "down ")}{key}' via {p.Name}" : $"No sound for key '{key}' (up={up})");
            Thread.Sleep(500);
            return played ? 0 : 1;
        }

        private static async Task<int> CliRegistry(string[] args)
        {
            var reg = new SoundpackRegistry();
            var m = await reg.FetchAsync();
            var lib = SoundpackLibrary.Load();
            bool json = args.Contains("--json");
            var all = reg.AllEntries().ToList();
            if (json)
            {
                Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(all.Select(e => new
                {
                    id = e.Id, name = e.Metadata.Name, brand = e.Metadata.Brand, author = e.Metadata.Author,
                    category = e.Category, supportsKeyUp = e.Metadata.SupportsKeyUp, size = e.Download.Size,
                    url = e.Download.Url, license = e.License.Type, installed = lib.GetById(e.Id) != null
                }), new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                return 0;
            }
            Console.WriteLine($"Registry v{m.Version} ({m.LastUpdated}): {m.Keyboard.Count} keyboard, {m.Mouse.Count} mouse");
            foreach (var e in all)
            {
                bool inst = lib.GetById(e.Id) != null;
                Console.WriteLine($" {(inst ? "+" : " ")} {e.Category,-8} {e.Metadata.Name,-20} {e.Metadata.Brand,-14} by {e.Metadata.Author,-20} {e.Id}");
            }
            return 0;
        }

        private static async Task<int> CliRegistryInstall(string[] args)
        {
            if (args.Length == 0) { Console.Error.WriteLine("Usage: --install <name|uuid> | --install --all | --install --category keyboard"); return 2; }
            var reg = new SoundpackRegistry();
            var m = await reg.FetchAsync();
            var entries = reg.AllEntries().ToList();
            var selected = new List<RegistryEntry>();
            if (args.Contains("--all")) selected = entries;
            else if (args.Contains("--category"))
            {
                string c = args.SkipWhile(a => a != "--category").Skip(1).FirstOrDefault() ?? "keyboard";
                selected = entries.Where(e => e.Category == c).ToList();
            }
            else
            {
                string q = args[0].ToLowerInvariant();
                var exact = entries.Where(e => e.Id.Equals(q, StringComparison.OrdinalIgnoreCase) || e.Metadata.Name.Equals(args[0], StringComparison.OrdinalIgnoreCase)).ToList();
                if (exact.Count == 0) { Console.Error.WriteLine("Not found in registry: " + args[0]); return 1; }
                selected = exact;
            }
            int ok = 0, fail = 0;
            foreach (var e in selected)
            {
                try
                {
                    Console.Write($"Installing {e.Metadata.Name} ({e.Category}, {e.Download.Size / 1024} KB)... ");
                    var p = await reg.InstallAsync(e);
                    if (p == null) throw new Exception("extracted but config not found");
                    Console.WriteLine($"OK {p.Id} [{p.Config.Sounds.Count} keys]");
                    ok++;
                }
                catch (Exception ex) { Console.WriteLine("FAIL " + ex.Message); fail++; }
            }
            Console.WriteLine($"Done: {ok} installed, {fail} failed");
            return fail == 0 ? 0 : 1;
        }

        private static int CliImport(string[] args)
        {
            if (args.Length == 0) { Console.Error.WriteLine("Usage: --import <folder|zip|config.json>"); return 2; }
            var p = SoundpackRegistry.Import(args[0]);
            if (p == null) { Console.Error.WriteLine("Import failed: config.json not found or invalid"); return 1; }
            Console.WriteLine($"Imported: {p.Name} ({p.Category}) by {p.Author}, id {p.Id}, keys {p.Config.Sounds.Count}, folder {p.FolderPath}");
            return 0;
        }

        private static int CliRender(string[] args)
        {
            if (args.Length < 2) { Console.Error.WriteLine("Usage: --render <key> <out.wav> [--pack name] [--up] [--pitch 0] [--soft] [--volume 1]"); return 2; }
            string key = args[0], outPath = args[1];
            string packName = null; bool up = false, soft = false; float pitch = 0; float vol = 1f;
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--pack" && i + 1 < args.Length) packName = args[++i];
                else if (args[i] == "--up") up = true;
                else if (args[i] == "--soft") soft = true;
                else if (args[i] == "--pitch" && i + 1 < args.Length) float.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pitch);
                else if (args[i] == "--volume" && i + 1 < args.Length) float.TryParse(args[++i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out vol);
            }
            var lib = SoundpackLibrary.Load();
            var pack = packName != null ? lib.Resolve(packName, "keyboard") : lib.GetById(Settings.Load().CurrentKeyboardId) ?? lib.GetForCategory("keyboard").FirstOrDefault();
            if (pack == null) { Console.Error.WriteLine("No keyboard soundpack available."); return 1; }
            var eng = new SoundEngine();
            eng.LoadKeyboardPack(pack);
            eng.PitchVariation = pitch;
            eng.SoftClipping = soft;
            const int sr = 44100;
            int maxFrames = sr * 4;
            var data = eng.RenderEventOffline(key, !up, sr, maxFrames, out int frames);
            if (frames == 0) { Console.Error.WriteLine($"No sound for key '{key}' (up={up}) in {pack.Name}"); return 1; }
            WriteWav(outPath, data, frames, sr, vol);
            float peak = 0; double rms = 0;
            for (int i = 0; i < frames * 2; i++) { float v = Math.Abs(data[i]); if (v > peak) peak = v; rms += data[i] * data[i]; }
            rms = Math.Sqrt(rms / (frames * 2));
            Console.WriteLine($"Rendered {pack.Name} / {(up ? "up" : "down")} '{key}' -> {outPath}: {frames} frames ({frames * 1000.0 / sr:F1} ms), peak {peak:F3}, rms {rms:F4}");
            return 0;
        }

        private static void WriteWav(string path, float[] data, int frames, int sampleRate, float volume)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            using var fs = new FileStream(path, FileMode.Create);
            using var bw = new BinaryWriter(fs);
            int dataBytes = frames * 2 * 2;
            bw.Write(Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + dataBytes); bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)2);
            bw.Write(sampleRate); bw.Write(sampleRate * 4); bw.Write((short)4); bw.Write((short)16);
            bw.Write(Encoding.ASCII.GetBytes("data")); bw.Write(dataBytes);
            for (int i = 0; i < frames * 2; i++)
            {
                float v = data[i] * volume;
                if (v > 1f) v = 1f; if (v < -1f) v = -1f;
                bw.Write((short)Math.Round(v * 32767f));
            }
        }

        private static int CliLog(string[] args)
        {
            if (args.Length > 0 && args[0].ToLowerInvariant() == "clear")
            {
                try
                {
                    if (File.Exists(Log.FilePath)) File.Delete(Log.FilePath);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Could not clear log: " + ex.Message);
                    return 1;
                }
                Console.WriteLine("log cleared");
                return 0;
            }
            Console.WriteLine("Log file: " + Log.FilePath);
            string tail = Log.Tail(40);
            if (!string.IsNullOrEmpty(tail)) Console.WriteLine(tail);
            return 0;
        }

        private static async Task<int> CliDiag()
        {
            Console.WriteLine("ThockWin diagnostics");
            Console.WriteLine("Soundpacks root: " + SoundpackLibrary.SoundpacksRoot);
            var lib = SoundpackLibrary.Load();
            Console.WriteLine($"Installed packs: {lib.Packs.Count} (keyboard {lib.GetForCategory("keyboard").Count}, mouse {lib.GetForCategory("mouse").Count})");
            foreach (var e in lib.Errors) Console.WriteLine("  skip: " + e);
            var s = Settings.Load();
            Console.WriteLine($"Settings: enabled={s.Enabled} master={s.MasterVolume} kb={s.KeyboardVolume} mouse={s.MouseVolume} pitch={s.PitchVariation} mouseSounds={s.MouseSoundEnabled} soft={s.SoftClippingEnabled} spatial={s.SpatialAudioEnabled}");
            Console.WriteLine($"Current keyboard: {s.CurrentKeyboardId}; mouse: {s.CurrentMouseId}");
            using (var core = new AppCore())
            {
                Console.WriteLine($"Loaded keyboard pack: {core.KeyboardPack?.Name} ({core.Engine.LoadedSoundCount} sounds, errors {core.Engine.LoadErrors.Count})");
                foreach (var err in core.Engine.LoadErrors) Console.WriteLine("  err: " + err);
                Console.WriteLine($"Loaded mouse pack: {core.MousePack?.Name}");
                bool installed = core.Hook.Install();
                Console.WriteLine($"Keyboard hook installed: {installed}");
                await Task.Delay(50);
                core.Hook.Dispose();
                Console.WriteLine("Hook disposed: OK");
            }
            Console.WriteLine("Log file: " + Log.FilePath);
            string logTail = Log.Tail(10);
            if (!string.IsNullOrEmpty(logTail))
            {
                Console.WriteLine("--- last log lines ---");
                Console.WriteLine(logTail);
            }
            return 0;
        }
    }
}
