using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ERTextEditor.Core;

public sealed class LoadedSeamlessLocale
{
    public required string LocaleDir { get; init; }
    public required string TargetFileName { get; init; }
    public required string SourceFilePath { get; init; }
    public required List<string> KeyOrder { get; init; }
    public required Dictionary<string, string> Entries { get; init; }
}

public static class SeamlessCoopLocale
{
    public const string ArchiveKey = "ersc";
    public const string ItemsCategory = "SeamlessCoop_Items.json";
    public const string MessagesCategory = "SeamlessCoop_Messages.json";

    private static readonly JsonDocumentOptions LenientJsonDocOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly JsonSerializerOptions WriteJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string ErLangToSteamName(string? erLang)
    {
        string safe = (erLang ?? "engus").Trim().ToLowerInvariant();
        return safe switch
        {
            "engus" => "english",
            "rusru" => "russian",
            "zhocn" => "schinese",
            "zhotw" => "tchinese",
            "jpnjp" => "japanese",
            "deude" => "german",
            "frafr" => "french",
            "itait" => "italian",
            "korkr" => "koreana",
            "polpl" => "polish",
            "porbr" => "brazilian",
            "spaar" => "latam",
            "spaes" => "spanish",
            "thath" => "thai",
            "araae" => "arabic",
            _ => "english",
        };
    }

    public static string? FindLocaleDirectory(string? configuredDir, string? gameDir, string? modOverlayDir)
    {
        if (!string.IsNullOrWhiteSpace(configuredDir))
        {
            string? norm = TryNormalizeLocaleDir(configuredDir.Trim());
            if (norm is not null)
                return norm;
        }

        if (!string.IsNullOrWhiteSpace(modOverlayDir))
        {
            string[] dirs = modOverlayDir.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (string rawRoot in dirs)
            {
                string trimmed = rawRoot.TrimEnd('\\', '/');
                string? direct = TryNormalizeLocaleDir(trimmed);
                if (direct is not null)
                    return direct;

                string? parent = Directory.GetParent(trimmed)?.FullName;
                if (parent is not null)
                {
                    foreach (string rel in new[]
                    {
                        Path.Combine("dll", "offline", "locale"),
                        Path.Combine("dll", "online", "locale"),
                        Path.Combine("SeamlessCoop", "locale"),
                    })
                    {
                        string? cand = TryNormalizeLocaleDir(Path.Combine(parent, rel));
                        if (cand is not null)
                            return cand;
                    }
                }
                // Check one level higher if mod folder is e.g. addons\foo
                string? grandParent = parent is not null ? Directory.GetParent(parent)?.FullName : null;
                if (grandParent is not null)
                {
                    foreach (string rel in new[]
                    {
                        Path.Combine("dll", "offline", "locale"),
                        Path.Combine("dll", "online", "locale"),
                        Path.Combine("SeamlessCoop", "locale"),
                    })
                    {
                        string? cand = TryNormalizeLocaleDir(Path.Combine(grandParent, rel));
                        if (cand is not null)
                            return cand;
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(gameDir))
        {
            foreach (string rel in new[]
            {
                Path.Combine("SeamlessCoop", "locale"),
                Path.Combine("dll", "offline", "locale"),
            })
            {
                string? cand = TryNormalizeLocaleDir(Path.Combine(gameDir, rel));
                if (cand is not null)
                    return cand;
            }
        }

        return null;
    }

    private static string? TryNormalizeLocaleDir(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir))
            return null;

        foreach (string candidate in new[]
        {
            dir,
            Path.Combine(dir, "locale"),
            Path.Combine(dir, "SeamlessCoop", "locale"),
        })
        {
            if (File.Exists(Path.Combine(candidate, "english.json")) ||
                File.Exists(Path.Combine(candidate, "english.json.orig")))
            {
                return candidate;
            }
        }
        return null;
    }

    public static bool IsItemKey(string key)
    {
        return key.StartsWith("MODGOODSNAME_", StringComparison.OrdinalIgnoreCase) ||
               key.StartsWith("MODGOODSINFO_", StringComparison.OrdinalIgnoreCase) ||
               key.StartsWith("MODGOODSDESC_", StringComparison.OrdinalIgnoreCase);
    }

    public static (string? ItemStem, string? TabKey) ParseItemKey(string key)
    {
        if (key.StartsWith("MODGOODSNAME_", StringComparison.OrdinalIgnoreCase))
            return (key["MODGOODSNAME_".Length..], "Name");
        if (key.StartsWith("MODGOODSINFO_", StringComparison.OrdinalIgnoreCase))
            return (key["MODGOODSINFO_".Length..], "Info");
        if (key.StartsWith("MODGOODSDESC_", StringComparison.OrdinalIgnoreCase))
            return (key["MODGOODSDESC_".Length..], "Description");
        return (null, null);
    }

    public static string GetCategoryForKey(string key)
    {
        return IsItemKey(key) ? ItemsCategory : MessagesCategory;
    }

    public static LoadedSeamlessLocale? Load(string localeDir, string erLang)
    {
        if (string.IsNullOrWhiteSpace(localeDir) || !Directory.Exists(localeDir))
            return null;

        string targetFileName = $"{ErLangToSteamName(erLang)}.json";
        string targetPath = Path.Combine(localeDir, targetFileName);
        string targetOrigPath = targetPath + ".orig";

        string englishOrigPath = Path.Combine(localeDir, "english.json.orig");
        string englishPath = File.Exists(englishOrigPath)
            ? englishOrigPath
            : Path.Combine(localeDir, "english.json");

        var refOrder = new List<string>();
        var refEntries = new Dictionary<string, string>(StringComparer.Ordinal);
        if (File.Exists(englishPath) && !TryParseLocaleJson(englishPath, refOrder, refEntries) && File.Exists(englishOrigPath))
        {
            string fallbackEn = Path.Combine(localeDir, "english.json");
            if (File.Exists(fallbackEn))
            {
                englishPath = fallbackEn;
                TryParseLocaleJson(fallbackEn, refOrder, refEntries);
            }
        }

        string sourcePath = "";
        var baseOrder = new List<string>();
        var baseEntries = new Dictionary<string, string>(StringComparer.Ordinal);

        bool loadedTarget = false;
        if (File.Exists(targetOrigPath) && TryParseLocaleJson(targetOrigPath, baseOrder, baseEntries))
        {
            sourcePath = targetOrigPath;
            loadedTarget = true;
        }
        if (!loadedTarget && File.Exists(targetPath) && TryParseLocaleJson(targetPath, baseOrder, baseEntries))
        {
            sourcePath = targetPath;
            loadedTarget = true;
        }
        if (!loadedTarget)
        {
            if (refEntries.Count > 0)
            {
                sourcePath = englishPath;
                baseOrder.AddRange(refOrder);
                foreach (var kv in refEntries)
                    baseEntries[kv.Key] = kv.Value;
            }
            else
            {
                return null;
            }
        }

        // Fill any missing keys from English reference so every key can be edited.
        var mergedOrder = new List<string>(Math.Max(refOrder.Count, baseOrder.Count));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var mergedEntries = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (string k in refOrder)
        {
            if (!seen.Add(k)) continue;
            mergedOrder.Add(k);
            mergedEntries[k] = baseEntries.TryGetValue(k, out string? v) ? v : refEntries[k];
        }
        foreach (string k in baseOrder)
        {
            if (!seen.Add(k)) continue;
            mergedOrder.Add(k);
            mergedEntries[k] = baseEntries[k];
        }

        if (mergedOrder.Count == 0)
            return null;

        return new LoadedSeamlessLocale
        {
            LocaleDir = localeDir,
            TargetFileName = targetFileName,
            SourceFilePath = sourcePath,
            KeyOrder = mergedOrder,
            Entries = mergedEntries,
        };
    }

    public static BuildArchiveSummary? BuildLocaleFile(
        LoadedSeamlessLocale loaded,
        Dictionary<string, Dictionary<string, string>> erscOverrides,
        string? outputLocaleDirOverride = null)
    {
        var flatOv = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (_, idMap) in erscOverrides)
        {
            foreach (var (key, val) in idMap)
            {
                flatOv[key] = val;
            }
        }

        string destDir = string.IsNullOrWhiteSpace(outputLocaleDirOverride) ? loaded.LocaleDir : outputLocaleDirOverride;
        string destPath = Path.Combine(destDir, loaded.TargetFileName);
        string destOrigPath = destPath + ".orig";

        if (flatOv.Count == 0 && !File.Exists(destOrigPath))
            return null;

        Directory.CreateDirectory(destDir);
        if (!File.Exists(destOrigPath))
        {
            if (File.Exists(destPath))
            {
                File.Copy(destPath, destOrigPath, overwrite: false);
            }
            else
            {
                // Preserve untouched baseline so future editor sessions keep true Original text & Reset works cleanly
                var baselineOut = new Dictionary<string, string>(loaded.KeyOrder.Count, StringComparer.Ordinal);
                foreach (string key in loaded.KeyOrder)
                    baselineOut[key] = loaded.Entries[key];
                string origJson = JsonSerializer.Serialize(baselineOut, WriteJsonOptions) + Environment.NewLine;
                ModProject.WriteAtomicText(destOrigPath, origJson);
            }
        }

        var orderedOut = new Dictionary<string, string>(loaded.KeyOrder.Count + flatOv.Count, StringComparer.Ordinal);
        foreach (string key in loaded.KeyOrder)
        {
            orderedOut[key] = flatOv.TryGetValue(key, out string? ovVal)
                ? ovVal
                : loaded.Entries[key];
        }
        foreach (var (key, val) in flatOv)
        {
            if (!orderedOut.ContainsKey(key))
                orderedOut[key] = val;
        }

        string jsonText = JsonSerializer.Serialize(orderedOut, WriteJsonOptions) + Environment.NewLine;
        ModProject.WriteAtomicText(destPath, jsonText);

        // Immediate round-trip check
        using (var doc = JsonDocument.Parse(File.ReadAllText(destPath), LenientJsonDocOptions))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException($"Invalid Seamless Co-op JSON written to {destPath}.");
            foreach (var (key, expected) in flatOv)
            {
                if (!doc.RootElement.TryGetProperty(key, out var prop) || prop.GetString() != expected)
                    throw new InvalidDataException($"Round-trip verification failed for Seamless Co-op key '{key}'.");
            }
        }

        int byteSize = (int)new FileInfo(destPath).Length;
        return new BuildArchiveSummary(ArchiveKey, destPath, flatOv.Count, "JSON", "JSON", byteSize, 1);
    }

    private static bool TryParseLocaleJson(string path, List<string> order, Dictionary<string, string> entries)
    {
        try
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            using JsonDocument doc = JsonDocument.Parse(text, LenientJsonDocOptions);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return false;

            foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.String)
                    continue;
                string? val = prop.Value.GetString();
                if (val is null)
                    continue;
                if (!entries.ContainsKey(prop.Name))
                    order.Add(prop.Name);
                entries[prop.Name] = val;
            }
            return entries.Count > 0;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            DiagnosticLogger.Warn("SeamlessCoop", $"Failed to parse Seamless Co-op locale '{path}': {ex.Message}");
            order.Clear();
            entries.Clear();
            return false;
        }
    }
}
