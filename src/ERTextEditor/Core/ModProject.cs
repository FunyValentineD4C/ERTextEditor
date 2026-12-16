using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ERTextEditor.Core;

public sealed class AppConfig
{
    [JsonPropertyName("game_dir")]
    public string GameDir { get; set; } = "";

    [JsonPropertyName("mod_overlay_dir")]
    public string ModOverlayDir { get; set; } = "";

    [JsonPropertyName("output_dir")]
    public string OutputDir { get; set; } = "build";

    [JsonPropertyName("language")]
    public string Language { get; set; } = "engus";

    [JsonPropertyName("ui_language")]
    public string UiLanguage { get; set; } = "en";

    [JsonPropertyName("compression")]
    public string Compression { get; set; } = "krak";
}

public sealed class OverridesDocument
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("item")]
    public Dictionary<string, Dictionary<string, string>> Item { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("menu")]
    public Dictionary<string, Dictionary<string, string>> Menu { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, Dictionary<string, string>> GetArchiveMap(string archiveKey)
    {
        return archiveKey == "item" ? Item : Menu;
    }

    public int CountAll()
    {
        return Item.Values.Sum(d => d.Count) + Menu.Values.Sum(d => d.Count);
    }
}

public sealed record ArchiveSource(byte[] RawBytes, string FileName, string OriginDescription);

public sealed record BuildArchiveSummary(string ArchiveKey, string OutputPath, int AppliedCount, string SourceAlgo, string OutputAlgo, int ByteSize);

public static class ModProject
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "config.json");

    public static string GetOverridesPath(string lang)
    {
        string safe = string.IsNullOrWhiteSpace(lang) ? "engus" : lang.Trim().ToLowerInvariant();
        return Path.Combine(AppContext.BaseDirectory, $"overrides_{safe}.json");
    }

    public static string ResolveOutputDir(AppConfig cfg)
    {
        string raw = string.IsNullOrWhiteSpace(cfg.OutputDir) ? "build" : cfg.OutputDir;
        return Path.IsPathRooted(raw) ? raw : Path.Combine(AppContext.BaseDirectory, raw);
    }

    public static AppConfig LoadConfig()
    {
        if (File.Exists(ConfigPath))
        {
            try
            {
                var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigPath), JsonOptions);
                if (cfg is not null)
                    return cfg;
            }
            catch
            {
            }
        }

        var fresh = new AppConfig
        {
            GameDir = GameLocator.FindGameDirectory() ?? "",
            Language = DetectDefaultGameLang(),
            UiLanguage = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase)
                ? "ru"
                : "en",
        };
        return fresh;
    }

    public static void SaveConfig(AppConfig cfg)
    {
        WriteAtomicText(ConfigPath, JsonSerializer.Serialize(cfg, JsonOptions) + Environment.NewLine);
    }

    public static OverridesDocument LoadOverrides(string lang)
    {
        string path = GetOverridesPath(lang);
        if (!File.Exists(path))
            return new OverridesDocument();

        try
        {
            var doc = JsonSerializer.Deserialize<OverridesDocument>(File.ReadAllText(path), JsonOptions);
            if (doc is not null)
            {
                doc.Item = new Dictionary<string, Dictionary<string, string>>(doc.Item, StringComparer.OrdinalIgnoreCase);
                doc.Menu = new Dictionary<string, Dictionary<string, string>>(doc.Menu, StringComparer.OrdinalIgnoreCase);
                return doc;
            }
        }
        catch
        {
        }
        return new OverridesDocument();
    }

    public static void SaveOverrides(string lang, OverridesDocument doc)
    {
        WriteAtomicText(GetOverridesPath(lang), JsonSerializer.Serialize(doc, JsonOptions) + Environment.NewLine);
    }

    public static ArchiveSource? ResolveArchiveSource(
        AppConfig cfg,
        Bhd5Reader? bhd5,
        string lang,
        string archiveKey)
    {
        // 1. Check mod overlay folder(s) (semicolon-separated; later entries win).
        if (!string.IsNullOrWhiteSpace(cfg.ModOverlayDir))
        {
            string[] dirs = cfg.ModOverlayDir
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            for (int i = dirs.Length - 1; i >= 0; i--)
            {
                string modRoot = dirs[i];
                foreach (string suffix in new[] { "_dlc02", "_dlc01", "" })
                {
                    string fileName = $"{archiveKey}{suffix}.msgbnd.dcx";
                    string candidate = Path.Combine(modRoot, "msg", lang, fileName);
                    if (File.Exists(candidate))
                    {
                        return new ArchiveSource(File.ReadAllBytes(candidate), fileName, candidate);
                    }
                }
            }
        }

        // 2. Fallback to Vanilla Data0.bhd / Data0.bdt
        if (bhd5 is not null && bhd5.TryReadMsgArchive(lang, archiveKey, out byte[] raw, out string resolvedName))
        {
            return new ArchiveSource(raw, resolvedName, $"Data0.bdt (/msg/{lang}/{resolvedName})");
        }

        return null;
    }

    public static List<BuildArchiveSummary> BuildMod(
        AppConfig cfg,
        OverridesDocument overrides,
        Bhd5Reader? bhd5,
        OodleNative? oodle,
        string? outputDirOverride = null)
    {
        string outRoot = outputDirOverride ?? ResolveOutputDir(cfg);
        string msgOutDir = Path.Combine(outRoot, "msg", cfg.Language);
        Directory.CreateDirectory(msgOutDir);

        bool preferKrak = !string.Equals(cfg.Compression, "zstd", StringComparison.OrdinalIgnoreCase);
        var summaries = new List<BuildArchiveSummary>();

        foreach (string archiveKey in new[] { "item", "menu" })
        {
            ArchiveSource? src = ResolveArchiveSource(cfg, bhd5, cfg.Language, archiveKey);
            if (src is null)
                continue;

            var fmgOverrides = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (fmgName, idMap) in overrides.GetArchiveMap(archiveKey))
            {
                if (idMap.Count == 0) continue;
                var intMap = new Dictionary<int, string>(idMap.Count);
                foreach (var (k, v) in idMap)
                {
                    if (int.TryParse(k, out int tid))
                        intMap[tid] = v;
                }
                if (intMap.Count > 0)
                    fmgOverrides[fmgName] = intMap;
            }

            var patchRes = Bnd4Fmg.PatchMsgBnd(src.RawBytes, fmgOverrides, oodle, preferKrak);
            string dstPath = Path.Combine(msgOutDir, src.FileName);
            WriteAtomicBytes(dstPath, patchRes.OutputBytes);

            summaries.Add(new BuildArchiveSummary(
                archiveKey,
                dstPath,
                patchRes.AppliedCount,
                patchRes.SourceAlgo,
                patchRes.OutputAlgo,
                patchRes.OutputBytes.Length));
        }

        if (summaries.Count == 0)
        {
            throw new FileNotFoundException(
                $"No source archives found for language '{cfg.Language}'. Check Game Folder or Mod Overlay in Settings.");
        }

        return summaries;
    }

    private static string DetectDefaultGameLang()
    {
        return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase)
            ? "rusru"
            : "engus";
    }

    private static void WriteAtomicText(string path, string content)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, content, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tmp, path, overwrite: true);
    }

    private static void WriteAtomicBytes(string path, byte[] bytes)
    {
        string tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, overwrite: true);
    }
}
