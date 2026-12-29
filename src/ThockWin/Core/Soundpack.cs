using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace ThockWin.Core
{
    /// <summary>Mirrors Thock's Soundpack struct + SoundpackDatabase.loadInstalled.</summary>
    public sealed class Soundpack
    {
        public string Id { get; set; }
        public string Name { get; set; } = "";
        public string Brand { get; set; } = "";
        public string Author { get; set; } = "";
        public string Category { get; set; } = "keyboard";
        public bool SupportsKeyUp { get; set; }
        public string FolderPath { get; set; } = ""; // absolute folder containing config.json
        public string FolderName => Path.GetFileName(FolderPath ?? "");
        public bool IsCustom { get; set; }       // installed from local folder / zip, not registry
        public string LicenseType { get; set; } = "";
        public string LicenseUrl { get; set; } = "";
        public SoundpackConfig Config { get; set; }

        public override string ToString() => $"{Name} ({Brand}) by {Author}";

        public static string StableId(string seed)
        {
            using (var sha = SHA1.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(seed ?? ""));
                var bytes = new byte[16];
                Array.Copy(hash, bytes, 16);
                // RFC 4122 v5-like variant
                bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
                bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
                return new Guid(bytes).ToString();
            }
        }
    }

    /// <summary>Loads installed soundpacks from %APPDATA%\ThockWin\Soundpacks\&lt;folder&gt;\config.json.</summary>
    public sealed class SoundpackLibrary
    {
        public List<Soundpack> Packs { get; private set; } = new List<Soundpack>();
        public List<string> Errors { get; private set; } = new List<string>();

        public static string SoundpacksRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ThockWin", "Soundpacks");

        public static string EnsureRoot()
        {
            string root = SoundpacksRoot;
            Directory.CreateDirectory(root);
            return root;
        }

        public static SoundpackLibrary Load()
        {
            var lib = new SoundpackLibrary();
            string root = SoundpacksRoot;
            if (!Directory.Exists(root)) return lib;

            foreach (string folder in Directory.GetDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                string dir = folder;
                string cfgPath = Path.Combine(dir, "config.json");
                if (!File.Exists(cfgPath))
                {
                    // Allow one level of nesting (zip extracted into a subfolder)
                    string nested = null;
                    foreach (var sub in Directory.GetDirectories(dir))
                    {
                        if (File.Exists(Path.Combine(sub, "config.json"))) { nested = sub; break; }
                    }
                    if (nested == null)
                    {
                        lib.Errors.Add($"{Path.GetFileName(dir)}: no config.json");
                        continue;
                    }
                    dir = nested;
                    cfgPath = Path.Combine(dir, "config.json");
                }
                var cfg = SoundpackConfigParser.Load(cfgPath);
                if (cfg == null)
                {
                    lib.Errors.Add($"{Path.GetFileName(dir)}: invalid config.json");
                    continue;
                }
                string id = cfg.Id;
                if (string.IsNullOrWhiteSpace(id))
                {
                    id = Soundpack.StableId(Path.GetFileName(dir).ToLowerInvariant());
                }
                var pack = new Soundpack
                {
                    Id = id.Trim(),
                    Name = cfg.Metadata.Name ?? "",
                    Brand = cfg.Metadata.Brand ?? "",
                    Author = cfg.Metadata.Author ?? "",
                    Category = string.IsNullOrEmpty(cfg.Metadata.Category) ? "keyboard" : cfg.Metadata.Category.ToLowerInvariant(),
                    SupportsKeyUp = cfg.Metadata.SupportsKeyUp,
                    FolderPath = dir,
                    Config = cfg,
                    LicenseType = cfg.License?.Type ?? "",
                    LicenseUrl = cfg.License?.Url ?? "",
                };
                lib.Packs.Add(pack);
            }
            return lib;
        }

        public Soundpack GetById(string id) =>
            Packs.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

        public List<Soundpack> GetForCategory(string category) =>
            Packs.Where(p => string.Equals(p.Category, category, StringComparison.OrdinalIgnoreCase)).ToList();

        /// <summary>Finds a pack by exact id, exact name (case-insensitive), or name prefix; optional brand/author filter.</summary>
        public Soundpack Resolve(string query, string category = null, string brand = null, string author = null)
        {
            if (string.IsNullOrWhiteSpace(query)) return null;
            var pool = Packs.AsEnumerable();
            if (category != null) pool = pool.Where(p => string.Equals(p.Category, category, StringComparison.OrdinalIgnoreCase));
            if (brand != null) pool = pool.Where(p => string.Equals(p.Brand, brand, StringComparison.OrdinalIgnoreCase));
            if (author != null) pool = pool.Where(p => string.Equals(p.Author, author, StringComparison.OrdinalIgnoreCase));
            var list = pool.ToList();
            var byId = list.FirstOrDefault(p => string.Equals(p.Id, query.Trim(), StringComparison.OrdinalIgnoreCase));
            if (byId != null) return byId;
            var exact = list.Where(p => string.Equals(p.Name, query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (exact.Count == 1) return exact[0];
            if (exact.Count > 1)
            {
                // Several registry packs share a name (e.g. "Unknown" — Topre tplai vs webdevcody).
                // Prefer the one that is currently selected; otherwise report ambiguity.
                var s = Settings.Load();
                var selectedId = category == "mouse" ? s.CurrentMouseId : s.CurrentKeyboardId;
                var current = exact.FirstOrDefault(p => p.Id == selectedId);
                if (current != null) return current;
                throw new InvalidOperationException($"Ambiguous soundpack name '{query}': matches {exact.Count} packs. Use --brand or --author, or the pack UUID.");
            }
            var prefix = list.Where(p => p.Name.StartsWith(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (prefix.Count == 1) return prefix[0];
            return null;
        }
    }
}
