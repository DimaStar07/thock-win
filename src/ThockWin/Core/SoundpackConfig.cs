using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ThockWin.Core
{
    /// <summary>
    /// Thock soundpack config.json model (matches SoundpackConfig.swift):
    /// { id, metadata: { name, brand, author, category, supportsKeyUp },
    ///   license: { type, url }, sounds: { key: { down: [...], up: [...] } } }
    /// </summary>
    public sealed class SoundpackConfig
    {
        public string Id { get; set; }
        public SoundpackMetadata Metadata { get; set; } = new SoundpackMetadata();
        public SoundpackLicense License { get; set; } = new SoundpackLicense();
        [System.Text.Json.Serialization.JsonPropertyName("sounds")]
        public Dictionary<string, KeySound> Sounds { get; set; } = new Dictionary<string, KeySound>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class SoundpackMetadata
    {
        public string Name { get; set; } = "";
        public string Brand { get; set; } = "";
        public string Author { get; set; } = "";
        public string Category { get; set; } = "keyboard";
        public bool SupportsKeyUp { get; set; } = false;
    }

    public sealed class SoundpackLicense
    {
        public string Type { get; set; } = "";
        public string Url { get; set; } = "";
    }

    public sealed class KeySound
    {
        public List<string> Down { get; set; } = new List<string>();
        public List<string> Up { get; set; } = new List<string>();
    }

    public static class SoundpackConfigParser
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
        };

        /// <summary>Parses config.json text. Returns null when it is not valid JSON or has no metadata/sounds.</summary>
        public static SoundpackConfig Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                if (json[0] == '\uFEFF') json = json.Substring(1);
                var cfg = JsonSerializer.Deserialize<SoundpackConfig>(json, Options);
                if (cfg == null) return null;
                cfg.Metadata ??= new SoundpackMetadata();
                cfg.License ??= new SoundpackLicense();
                cfg.Sounds ??= new Dictionary<string, KeySound>(StringComparer.OrdinalIgnoreCase);
                // Normalise: dictionary comparer doesn't survive deserialisation, rebuild it
                var ci = new Dictionary<string, KeySound>(StringComparer.OrdinalIgnoreCase);
                var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in cfg.Sounds)
                {
                    if (kv.Key == null) continue;
                    var ks = kv.Value ?? new KeySound();
                    ks.Down ??= new List<string>();
                    ks.Up ??= new List<string>();
                    ks.Down.RemoveAll(string.IsNullOrWhiteSpace);
                    ks.Up.RemoveAll(string.IsNullOrWhiteSpace);
                    ci[kv.Key] = ks;
                }
                cfg.Sounds = ci;
                // Defaults from SoundpackConfig.swift
                if (string.IsNullOrEmpty(cfg.Metadata.Category)) cfg.Metadata.Category = "keyboard";
                if (string.IsNullOrEmpty(cfg.Metadata.Name))
                {
                    cfg.Metadata.Name = "Unnamed";
                }
                return cfg;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static SoundpackConfig Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                string text = File.ReadAllText(path, System.Text.Encoding.UTF8);
                return Parse(text);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
