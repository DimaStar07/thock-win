using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ThockWin.Core
{
    public sealed class RegistryMetadata
    {
        public string Name { get; set; } = "";
        public string Brand { get; set; } = "";
        public string Author { get; set; } = "";
        public bool SupportsKeyUp { get; set; }
        public string Category { get; set; } = "keyboard";
    }

    public sealed class RegistryContent { public string Path { get; set; } = ""; }
    public sealed class RegistryDownload { public string Url { get; set; } = ""; public long Size { get; set; } }

    public sealed class RegistryEntry
    {
        public string Id { get; set; } = "";
        public RegistryMetadata Metadata { get; set; } = new RegistryMetadata();
        public RegistryContent Content { get; set; } = new RegistryContent();
        public RegistryDownload Download { get; set; } = new RegistryDownload();
        public SoundpackLicense License { get; set; } = new SoundpackLicense();
        public string Category { get; set; } = "keyboard";
    }

    public sealed class RegistryManifest
    {
        public string Version { get; set; } = "";
        public string LastUpdated { get; set; } = "";
        public List<RegistryEntry> Keyboard { get; set; } = new List<RegistryEntry>();
        public List<RegistryEntry> Mouse { get; set; } = new List<RegistryEntry>();
    }

    /// <summary>
    /// Thock soundpack registry: manifest at
    /// https://raw.githubusercontent.com/kamillobinski/thock-soundpacks/refs/heads/main/manifest.json
    /// </summary>
    public sealed class SoundpackRegistry
    {
        public const string ManifestUrl = "https://raw.githubusercontent.com/kamillobinski/thock-soundpacks/refs/heads/main/manifest.json";

        private static readonly HttpClient Http = CreateClient();
        private static HttpClient CreateClient()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("ThockWin/1.0");
            return c;
        }

        public RegistryManifest Manifest { get; private set; }
        public bool IsOfflineCopy { get; private set; }
        public DateTime? CacheSavedAt { get; private set; }

        public static RegistryManifest ParseManifest(string json)
        {
            var doc = JsonDocument.Parse(json);
            var m = new RegistryManifest();
            if (doc.RootElement.TryGetProperty("version", out var v)) m.Version = v.GetString() ?? "";
            if (doc.RootElement.TryGetProperty("lastUpdated", out var lu)) m.LastUpdated = lu.GetString() ?? "";
            if (doc.RootElement.TryGetProperty("soundpacks", out var sp))
            {
                if (sp.TryGetProperty("keyboard", out var kb))
                {
                    foreach (var e in kb.EnumerateArray())
                    {
                        var entry = ParseEntry(e);
                        if (entry != null) { entry.Category = "keyboard"; m.Keyboard.Add(entry); }
                    }
                }
                if (sp.TryGetProperty("mouse", out var ms))
                {
                    foreach (var e in ms.EnumerateArray())
                    {
                        var entry = ParseEntry(e);
                        if (entry != null) { entry.Category = "mouse"; m.Mouse.Add(entry); }
                    }
                }
            }
            return m;
        }

        public static string CachePath => Path.Combine(Settings.Dir, "registry-cache.json");

        public static bool TryLoadCached(out RegistryManifest manifest, out DateTime savedAt)
        {
            manifest = null;
            savedAt = default;
            
            if (!File.Exists(CachePath))
                return false;
            
            try
            {
                string json = File.ReadAllText(CachePath);
                manifest = ParseManifest(json);
                savedAt = File.GetLastWriteTime(CachePath);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void SaveCache(string json)
        {
            try
            {
                string dir = Path.GetDirectoryName(CachePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                
                File.WriteAllText(CachePath, json);
            }
            catch
            {
                // Ignore write errors
            }
        }

        private static RegistryEntry ParseEntry(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.Object) return null;
            string id = e.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            if (string.IsNullOrEmpty(id)) return null;
            var entry = new RegistryEntry { Id = id };
            if (e.TryGetProperty("metadata", out var md) && md.ValueKind == JsonValueKind.Object)
            {
                entry.Metadata.Name = md.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                entry.Metadata.Brand = md.TryGetProperty("brand", out var b) ? b.GetString() ?? "" : "";
                entry.Metadata.Author = md.TryGetProperty("author", out var a) ? a.GetString() ?? "" : "";
                entry.Metadata.SupportsKeyUp = md.TryGetProperty("supportsKeyUp", out var u) && u.ValueKind == JsonValueKind.True;
            }
            if (e.TryGetProperty("content", out var ct) && ct.ValueKind == JsonValueKind.Object)
                entry.Content.Path = ct.TryGetProperty("path", out var p) ? p.GetString() ?? "" : "";
            if (e.TryGetProperty("download", out var dl) && dl.ValueKind == JsonValueKind.Object)
            {
                entry.Download.Url = dl.TryGetProperty("url", out var u2) ? u2.GetString() ?? "" : "";
                if (dl.TryGetProperty("size", out var s))
                {
                    long sz = 0;
                    if (s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out sz)) entry.Download.Size = sz;
                    else if (s.ValueKind == JsonValueKind.String && long.TryParse(s.GetString(), out sz)) entry.Download.Size = sz;
                }
            }
            if (e.TryGetProperty("license", out var lic) && lic.ValueKind == JsonValueKind.Object)
            {
                entry.License.Type = lic.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
                entry.License.Url = lic.TryGetProperty("url", out var l) ? l.GetString() ?? "" : "";
            }
            return entry;
        }

        public async Task<RegistryManifest> FetchAsync(CancellationToken ct = default)
        {
            try
            {
                string json = await Http.GetStringAsync(ManifestUrl, ct).ConfigureAwait(false);
                Manifest = ParseManifest(json);
                IsOfflineCopy = false;
                CacheSavedAt = null;
                
                // Save to cache
                SaveCache(json);
                
                return Manifest;
            }
            catch (Exception ex)
            {
                // Try to load from cache on network/parse error
                if (TryLoadCached(out var cachedManifest, out var savedAt))
                {
                    Manifest = cachedManifest;
                    IsOfflineCopy = true;
                    CacheSavedAt = savedAt;
                    return Manifest;
                }
                
                // If no cache available, rethrow original exception
                throw ex;
            }
        }

        public IEnumerable<RegistryEntry> AllEntries()
        {
            if (Manifest == null) yield break;
            foreach (var e in Manifest.Keyboard) yield return e;
            foreach (var e in Manifest.Mouse) yield return e;
        }

        public bool IsInstalled(RegistryEntry entry)
        {
            var lib = SoundpackLibrary.Load();
            return lib.GetById(entry.Id) != null;
        }

        /// <summary>Downloads and extracts a registry zip into Soundpacks\&lt;id&gt;\ (mirrors RegistryService.install).</summary>
        public async Task<Soundpack> InstallAsync(RegistryEntry entry, IProgress<int> progress = null, CancellationToken ct = default)
        {
            string root = SoundpackLibrary.EnsureRoot();
            string dest = Path.Combine(root, entry.Id);
            string temp = Path.Combine(Path.GetTempPath(), "thockwin-" + entry.Id + ".zip");
            using (var resp = await Http.GetAsync(entry.Download.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                using (var fs = new FileStream(temp, FileMode.Create, FileAccess.Write))
                {
                    using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    var buf = new byte[81920];
                    long total = 0; int read;
                    while ((read = await stream.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                    {
                        await fs.WriteAsync(buf, 0, read, ct).ConfigureAwait(false);
                        total += read;
                        if (entry.Download.Size > 0) progress?.Report((int)Math.Min(100, total * 100 / entry.Download.Size));
                    }
                }
            }
            if (Directory.Exists(dest)) Directory.Delete(dest, true);
            Directory.CreateDirectory(dest);
            ZipFile.ExtractToDirectory(temp, dest);
            try { File.Delete(temp); } catch (Exception) { }

            // If the archive extracted one top-level folder, move config up.
            FlattenIfNested(dest);

            var lib = SoundpackLibrary.Load();
            return lib.GetById(entry.Id) ?? lib.GetForCategory(entry.Category).FirstOrDefault(p => p.FolderName == entry.Id);
        }

        public static void FlattenIfNested(string dest)
        {
            if (File.Exists(Path.Combine(dest, "config.json"))) return;
            var dirs = Directory.GetDirectories(dest);
            if (dirs.Length == 1 && File.Exists(Path.Combine(dirs[0], "config.json")))
            {
                foreach (var f in Directory.GetFiles(dirs[0])) File.Move(f, Path.Combine(dest, Path.GetFileName(f)));
                foreach (var d in Directory.GetDirectories(dirs[0]))
                {
                    string target = Path.Combine(dest, Path.GetFileName(d));
                    if (!Directory.Exists(target)) Directory.Move(d, target);
                }
                Directory.Delete(dirs[0], true);
            }
        }

        public static bool Uninstall(string id)
        {
            string root = SoundpackLibrary.SoundpacksRoot;
            string dir = Path.Combine(root, id);
            if (!Directory.Exists(dir)) return false;
            try { Directory.Delete(dir, true); return true; } catch (Exception) { return false; }
        }

        /// <summary>Imports a local folder or zip as a custom soundpack. Returns the installed pack.</summary>
        public static Soundpack Import(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || (!Directory.Exists(path) && !File.Exists(path)))
                throw new FileNotFoundException("Path not found: " + path);

            string root = SoundpackLibrary.EnsureRoot();
            string srcDir;
            string tempExtract = null;
            try
            {
                if (File.Exists(path))
                {
                    if (Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        // config.json passed directly: use its folder
                        srcDir = Path.GetDirectoryName(Path.GetFullPath(path));
                    }
                    else
                    {
                        tempExtract = Path.Combine(Path.GetTempPath(), "thockwin-import-" + Guid.NewGuid().ToString("N"));
                        Directory.CreateDirectory(tempExtract);
                        ZipFile.ExtractToDirectory(path, tempExtract);
                        FlattenIfNested(tempExtract);
                        srcDir = tempExtract;
                    }
                }
                else
                {
                    srcDir = path;
                }

                string cfgPath = Path.Combine(srcDir, "config.json");
                if (!File.Exists(cfgPath))
                {
                    // search one level down
                    var sub = Directory.Exists(srcDir) ? Directory.GetDirectories(srcDir) : Array.Empty<string>();
                    string found = sub.FirstOrDefault(d => File.Exists(Path.Combine(d, "config.json")));
                    if (found == null) throw new InvalidDataException("No config.json in " + srcDir);
                    srcDir = found;
                    cfgPath = Path.Combine(srcDir, "config.json");
                }

                var cfg = SoundpackConfigParser.Load(cfgPath);
                if (cfg == null) throw new InvalidDataException("Invalid config.json in " + srcDir);
                cfg.Id = string.IsNullOrWhiteSpace(cfg.Id) ? Soundpack.StableId((cfg.Metadata.Name + "|" + cfg.Metadata.Author).ToLowerInvariant()) : cfg.Id.Trim();

                // Every pack in fresh folder named by id
                string dest = Path.Combine(root, cfg.Id);
                if (Path.GetFullPath(srcDir).TrimEnd('\\') != Path.GetFullPath(dest).TrimEnd('\\'))
                {
                    if (Directory.Exists(dest)) Directory.Delete(dest, true);
                    CopyDirectory(srcDir, dest);
                }
                var lib = SoundpackLibrary.Load();
                var pack = lib.GetById(cfg.Id);
                return pack;
            }
            finally
            {
                if (tempExtract != null)
                {
                    try { Directory.Delete(tempExtract, true); } catch (Exception) { }
                }
            }
        }

        private static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(src, f);
                string target = Path.Combine(dst, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(f, target, true);
            }
        }
    }
}
