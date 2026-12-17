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

    [JsonPropertyName("seamless_coop_dir")]
    public string SeamlessCoopDir { get; set; } = "";

    [JsonPropertyName("check_updates_on_startup")]
    public bool CheckUpdatesOnStartup { get; set; } = true;
}

public sealed class OverridesDocument
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("item")]
    public Dictionary<string, Dictionary<string, string>> Item { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("menu")]
    public Dictionary<string, Dictionary<string, string>> Menu { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("seamless_coop")]
    public Dictionary<string, Dictionary<string, string>> SeamlessCoop { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, Dictionary<string, string>> GetArchiveMap(string archiveKey)
    {
        return archiveKey switch
        {
            "item" => Item,
            SeamlessCoopLocale.ArchiveKey => SeamlessCoop,
            _ => Menu,
        };
    }

    public int CountAll()
    {
        return Item.Values.Sum(d => d.Count) +
               Menu.Values.Sum(d => d.Count) +
               SeamlessCoop.Values.Sum(d => d.Count);
    }
}

public sealed record ArchiveSource(byte[] RawBytes, string FileName, string OriginDescription);

public sealed record BuildArchiveSummary(
    string ArchiveKey,
    string OutputPath,
    int AppliedCount,
    string SourceAlgo,
    string OutputAlgo,
    int ByteSize,
    int MergedLayerCount = 1);

public sealed record MergeConflict(
    string ArchiveKey,
    string FmgName,
    int Tid,
    string? VanillaText,
    string PreviousMod,
    string PreviousText,
    string WinnerMod,
    string WinnerText);

public sealed class MergedArchive
{
    public required string ArchiveKey { get; init; }
    public required string OutputFileName { get; init; }
    public required byte[] TemplateRawBytes { get; init; }
    public required string TemplateAlgo { get; init; }
    public required Dictionary<string, Dictionary<int, string>> Fmgs { get; init; }
    public required Dictionary<string, Dictionary<int, string>> ChangedFromTemplate { get; init; }
    public required Dictionary<(string FmgName, int Tid), string> EntrySources { get; init; }
    public required Dictionary<(string FmgName, int Tid), MergeConflict> Conflicts { get; init; }
    public required List<string> ActiveLayers { get; init; }
}

public static class ModProject
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private sealed record ModArchiveFile(string ModName, string FullPath, string FileName, int VersionRank);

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
                {
                    cfg.UiLanguage = Localization.NormalizeLocaleCode(cfg.UiLanguage);
                    return cfg;
                }
            }
            catch
            {
            }
        }

        (string uiLang, string gameLang) = Localization.DetectSystemLocale();
        var fresh = new AppConfig
        {
            GameDir = GameLocator.FindGameDirectory() ?? "",
            Language = gameLang,
            UiLanguage = uiLang,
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
                doc.Item = new Dictionary<string, Dictionary<string, string>>(doc.Item ?? new(), StringComparer.OrdinalIgnoreCase);
                doc.Menu = new Dictionary<string, Dictionary<string, string>>(doc.Menu ?? new(), StringComparer.OrdinalIgnoreCase);
                doc.SeamlessCoop = new Dictionary<string, Dictionary<string, string>>(doc.SeamlessCoop ?? new(), StringComparer.OrdinalIgnoreCase);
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
        // Backward-compatible highest-priority single archive lookup
        var modFiles = FindAllModArchiveFiles(cfg.ModOverlayDir, lang, archiveKey);
        if (modFiles.Count > 0)
        {
            var last = modFiles[^1];
            return new ArchiveSource(File.ReadAllBytes(last.FullPath), last.FileName, last.FullPath);
        }

        if (bhd5 is not null && bhd5.TryReadMsgArchive(lang, archiveKey, out byte[] raw, out string resolvedName))
        {
            return new ArchiveSource(raw, resolvedName, $"Data0.bdt (/msg/{lang}/{resolvedName})");
        }

        return null;
    }

    public static MergedArchive? LoadMergedArchive(
        AppConfig cfg,
        Bhd5Reader? bhd5,
        OodleNative? oodle,
        string lang,
        string archiveKey)
    {
        byte[]? vanillaBytes = null;
        string? vanillaFileName = null;
        int vanillaRank = -1;
        Dictionary<string, Dictionary<int, string>>? vanillaFmgs = null;

        if (bhd5 is not null && bhd5.TryReadMsgArchive(lang, archiveKey, out byte[] vRaw, out string vName))
        {
            vanillaBytes = vRaw;
            vanillaFileName = vName;
            vanillaRank = GetArchiveVersionRank(vName);
            vanillaFmgs = Bnd4Fmg.LoadArchiveFmgs(vRaw, oodle);
        }

        var modFiles = FindAllModArchiveFiles(cfg.ModOverlayDir, lang, archiveKey);
        var entrySources = new Dictionary<(string FmgName, int Tid), string>();
        var conflicts = new Dictionary<(string FmgName, int Tid), MergeConflict>();
        var changedFromTemplate = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);

        // Case 0: Vanilla only
        if (modFiles.Count == 0)
        {
            if (vanillaBytes is null || vanillaFmgs is null || vanillaFileName is null)
                return null;

            DcxCodec.Decompress(vanillaBytes, oodle, out string vAlgo);
            return new MergedArchive
            {
                ArchiveKey = archiveKey,
                OutputFileName = vanillaFileName,
                TemplateRawBytes = vanillaBytes,
                TemplateAlgo = vAlgo,
                Fmgs = CloneFmgDictionary(vanillaFmgs),
                ChangedFromTemplate = changedFromTemplate,
                EntrySources = entrySources,
                Conflicts = conflicts,
                ActiveLayers = new List<string> { "Vanilla Data0.bdt" },
            };
        }

        // Case 1 & 2: Establish base from first mod layer (or migrate legacy mod onto Vanilla DLC02 template)
        var activeLayers = new List<string>();
        if (vanillaBytes is not null)
            activeLayers.Add("Vanilla");

        ModArchiveFile layer0 = modFiles[0];
        byte[] layer0Bytes = File.ReadAllBytes(layer0.FullPath);
        DcxCodec.Decompress(layer0Bytes, oodle, out string layer0Algo);
        var layer0Fmgs = Bnd4Fmg.LoadArchiveFmgs(layer0Bytes, oodle);
        activeLayers.Add(layer0.ModName);

        byte[] templateBytes;
        string outputFileName;
        string templateAlgo;
        Dictionary<string, Dictionary<int, string>> mergedFmgs;

        if (vanillaBytes is not null && vanillaFmgs is not null && vanillaFileName is not null && layer0.VersionRank < vanillaRank)
        {
            // Legacy pre-1.12 mod on 1.12+ game: upgrade onto Vanilla _dlc02 template so DLC strings stay intact and mod edits load in ER 1.12+
            templateBytes = vanillaBytes;
            outputFileName = vanillaFileName;
            DcxCodec.Decompress(vanillaBytes, oodle, out templateAlgo);
            mergedFmgs = CloneFmgDictionary(vanillaFmgs);
            ApplyDiffLayer(
                layerName: layer0.ModName,
                archiveKey: archiveKey,
                layerFmgs: layer0Fmgs,
                vanillaFmgs: vanillaFmgs,
                mergedFmgs: mergedFmgs,
                changedFromTemplate: changedFromTemplate,
                entrySources: entrySources,
                conflicts: conflicts,
                detectConflicts: false);
        }
        else
        {
            // Same or newer version mod archive (e.g. Reforged *_dlc02.msgbnd.dcx): use it as template verbatim
            templateBytes = layer0Bytes;
            outputFileName = EnsureDcxOutputName(layer0.FileName);
            templateAlgo = layer0Algo;
            mergedFmgs = CloneFmgDictionary(layer0Fmgs);

            // Tag entries that come from or were changed by layer0 relative to Vanilla
            if (vanillaFmgs is not null)
            {
                TagModOriginsAgainstVanilla(layer0.ModName, mergedFmgs, vanillaFmgs, entrySources);
            }
            else
            {
                foreach (var (fmgName, idMap) in mergedFmgs)
                {
                    foreach (int tid in idMap.Keys)
                        entrySources[(fmgName, tid)] = layer0.ModName;
                }
            }
        }

        // Subsequent mod layers: true 3-way merge relative to Vanilla baseline
        for (int i = 1; i < modFiles.Count; i++)
        {
            ModArchiveFile layer = modFiles[i];
            byte[] lBytes = File.ReadAllBytes(layer.FullPath);
            var lFmgs = Bnd4Fmg.LoadArchiveFmgs(lBytes, oodle);
            activeLayers.Add(layer.ModName);

            ApplyDiffLayer(
                layerName: layer.ModName,
                archiveKey: archiveKey,
                layerFmgs: lFmgs,
                vanillaFmgs: vanillaFmgs,
                mergedFmgs: mergedFmgs,
                changedFromTemplate: changedFromTemplate,
                entrySources: entrySources,
                conflicts: conflicts,
                detectConflicts: true);
        }

        return new MergedArchive
        {
            ArchiveKey = archiveKey,
            OutputFileName = outputFileName,
            TemplateRawBytes = templateBytes,
            TemplateAlgo = templateAlgo,
            Fmgs = mergedFmgs,
            ChangedFromTemplate = changedFromTemplate,
            EntrySources = entrySources,
            Conflicts = conflicts,
            ActiveLayers = activeLayers,
        };
    }

    public static List<BuildArchiveSummary> BuildMod(
        AppConfig cfg,
        OverridesDocument overrides,
        Bhd5Reader? bhd5,
        OodleNative? oodle,
        string? outputDirOverride = null,
        Dictionary<string, MergedArchive>? preloadedMerged = null,
        LoadedSeamlessLocale? preloadedSeamless = null,
        string? seamlessOutDirOverride = null)
    {
        string outRoot = outputDirOverride ?? ResolveOutputDir(cfg);
        string msgOutDir = Path.Combine(outRoot, "msg", cfg.Language);
        Directory.CreateDirectory(msgOutDir);

        bool preferKrak = !string.Equals(cfg.Compression, "zstd", StringComparison.OrdinalIgnoreCase);
        var summaries = new List<BuildArchiveSummary>();

        foreach (string archiveKey in new[] { "item", "menu" })
        {
            MergedArchive? merged = null;
            if (preloadedMerged is not null)
                preloadedMerged.TryGetValue(archiveKey, out merged);
            merged ??= LoadMergedArchive(cfg, bhd5, oodle, cfg.Language, archiveKey);
            if (merged is null)
                continue;

            var combinedPatch = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (fmgName, idMap) in merged.ChangedFromTemplate)
            {
                if (idMap.Count > 0)
                    combinedPatch[fmgName] = new Dictionary<int, string>(idMap);
            }

            int userEditCount = 0;
            foreach (var (fmgName, idMap) in overrides.GetArchiveMap(archiveKey))
            {
                if (idMap.Count == 0) continue;
                if (!combinedPatch.TryGetValue(fmgName, out var targetMap))
                {
                    targetMap = new Dictionary<int, string>();
                    combinedPatch[fmgName] = targetMap;
                }
                foreach (var (k, v) in idMap)
                {
                    if (int.TryParse(k, out int tid))
                    {
                        targetMap[tid] = v;
                        userEditCount++;
                    }
                }
            }

            var patchRes = Bnd4Fmg.PatchMsgBnd(merged.TemplateRawBytes, combinedPatch, oodle, preferKrak);
            string dstPath = Path.Combine(msgOutDir, merged.OutputFileName);
            WriteAtomicBytes(dstPath, patchRes.OutputBytes);

            summaries.Add(new BuildArchiveSummary(
                archiveKey,
                dstPath,
                userEditCount,
                patchRes.SourceAlgo,
                patchRes.OutputAlgo,
                patchRes.OutputBytes.Length,
                merged.ActiveLayers.Count));
        }

        LoadedSeamlessLocale? seamless = preloadedSeamless;
        if (seamless is null)
        {
            string? resolvedGameDir = GameLocator.FindGameDirectory(cfg.GameDir);
            string? localeDir = SeamlessCoopLocale.FindLocaleDirectory(cfg.SeamlessCoopDir, resolvedGameDir, cfg.ModOverlayDir);
            if (localeDir is not null)
                seamless = SeamlessCoopLocale.Load(localeDir, cfg.Language);
        }
        if (seamless is not null)
        {
            var seamlessSummary = SeamlessCoopLocale.BuildLocaleFile(
                seamless,
                overrides.SeamlessCoop,
                seamlessOutDirOverride);
            if (seamlessSummary is not null)
                summaries.Add(seamlessSummary);
        }

        if (summaries.Count == 0)
        {
            throw new FileNotFoundException(
                $"No source archives found for language '{cfg.Language}'. Check Game Folder or Mod Overlay in Settings.");
        }

        return summaries;
    }

    private static List<ModArchiveFile> FindAllModArchiveFiles(string modOverlayDir, string lang, string archiveKey)
    {
        var result = new List<ModArchiveFile>();
        if (string.IsNullOrWhiteSpace(modOverlayDir))
            return result;

        string[] dirs = modOverlayDir.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string rawRoot in dirs)
        {
            string modRoot = rawRoot.TrimEnd('\\', '/');
            string modName = Path.GetFileName(modRoot);
            if (string.IsNullOrWhiteSpace(modName))
                modName = modRoot;

            foreach (string candidateName in new[]
            {
                $"{archiveKey}_dlc02.msgbnd.dcx",
                $"{archiveKey}_dlc02.msgbnd",
                $"{archiveKey}_dlc01.msgbnd.dcx",
                $"{archiveKey}_dlc01.msgbnd",
                $"{archiveKey}.msgbnd.dcx",
                $"{archiveKey}.msgbnd",
            })
            {
                string candidate = Path.Combine(modRoot, "msg", lang, candidateName);
                if (File.Exists(candidate))
                {
                    result.Add(new ModArchiveFile(modName, candidate, candidateName, GetArchiveVersionRank(candidateName)));
                    break;
                }
            }
        }
        return result;
    }

    private static int GetArchiveVersionRank(string fileName)
    {
        if (fileName.Contains("_dlc02", StringComparison.OrdinalIgnoreCase)) return 2;
        if (fileName.Contains("_dlc01", StringComparison.OrdinalIgnoreCase)) return 1;
        return 0;
    }

    private static string EnsureDcxOutputName(string fileName)
    {
        return fileName.EndsWith(".dcx", StringComparison.OrdinalIgnoreCase) ? fileName : fileName + ".dcx";
    }

    private static void TagModOriginsAgainstVanilla(
        string modName,
        Dictionary<string, Dictionary<int, string>> modFmgs,
        Dictionary<string, Dictionary<int, string>> vanillaFmgs,
        Dictionary<(string FmgName, int Tid), string> entrySources)
    {
        foreach (var (fmgName, idMap) in modFmgs)
        {
            foreach (var (tid, txt) in idMap)
            {
                if (tid == int.MaxValue && TextMetadata.IsPlaceholderText(txt, tid))
                    continue;

                if (!TryGetVanillaBaseline(vanillaFmgs, fmgName, tid, out string? vTxt) || vTxt != txt)
                    entrySources[(fmgName, tid)] = modName;
            }
        }
    }

    private static void ApplyDiffLayer(
        string layerName,
        string archiveKey,
        Dictionary<string, Dictionary<int, string>> layerFmgs,
        Dictionary<string, Dictionary<int, string>>? vanillaFmgs,
        Dictionary<string, Dictionary<int, string>> mergedFmgs,
        Dictionary<string, Dictionary<int, string>> changedFromTemplate,
        Dictionary<(string FmgName, int Tid), string> entrySources,
        Dictionary<(string FmgName, int Tid), MergeConflict> conflicts,
        bool detectConflicts)
    {
        foreach (var (fmgName, idMap) in layerFmgs)
        {
            if (!mergedFmgs.TryGetValue(fmgName, out var targetFmg))
                continue;

            // Preserve intentional DLC consolidation (e.g., ERR sets *_dlc01/*_dlc02 FMGs to {2147483647: "ERR dummy"})
            var (_, dlcSuffix) = TextMetadata.SplitDlcSuffix(fmgName);
            if (!string.IsNullOrEmpty(dlcSuffix) && IsConsolidatedDummyFmg(targetFmg))
                continue;

            foreach (var (tid, txt) in idMap)
            {
                if (tid == int.MaxValue && TextMetadata.IsPlaceholderText(txt, tid))
                    continue;

                bool hasVanilla = false;
                string? vanillaVal = null;
                if (vanillaFmgs is not null)
                    hasVanilla = TryGetVanillaBaseline(vanillaFmgs, fmgName, tid, out vanillaVal);

                bool isModifiedByLayer = vanillaFmgs is not null
                    ? (!hasVanilla || txt != vanillaVal)
                    : (!targetFmg.TryGetValue(tid, out string? existingNoVan) || existingNoVan != txt);

                if (!isModifiedByLayer)
                    continue;

                if (detectConflicts &&
                    targetFmg.TryGetValue(tid, out string? existing) &&
                    existing != txt &&
                    entrySources.TryGetValue((fmgName, tid), out string? prevMod) &&
                    !string.Equals(prevMod, layerName, StringComparison.OrdinalIgnoreCase))
                {
                    conflicts[(fmgName, tid)] = new MergeConflict(
                        archiveKey,
                        fmgName,
                        tid,
                        hasVanilla ? vanillaVal : null,
                        prevMod,
                        existing,
                        layerName,
                        txt);
                }

                targetFmg[tid] = txt;
                if (!changedFromTemplate.TryGetValue(fmgName, out var chMap))
                {
                    chMap = new Dictionary<int, string>();
                    changedFromTemplate[fmgName] = chMap;
                }
                chMap[tid] = txt;
                entrySources[(fmgName, tid)] = layerName;
            }
        }
    }

    private static bool IsConsolidatedDummyFmg(Dictionary<int, string> fmg)
    {
        return fmg.Count == 0 ||
               (fmg.Count == 1 && fmg.TryGetValue(int.MaxValue, out string? val) && TextMetadata.IsPlaceholderText(val, int.MaxValue));
    }

    private static bool TryGetVanillaBaseline(
        Dictionary<string, Dictionary<int, string>> vanillaFmgs,
        string fmgName,
        int tid,
        out string? value)
    {
        if (vanillaFmgs.TryGetValue(fmgName, out var exactMap) && exactMap.TryGetValue(tid, out value))
            return true;

        // If a mod consolidated *_dlc01/*_dlc02 entries into base FMG, check all DLC siblings in Vanilla
        var (baseName, _) = TextMetadata.SplitDlcSuffix(fmgName);
        foreach (string suffix in new[] { "", "_dlc01", "_dlc02" })
        {
            string candidateFmg = TextMetadata.ApplyDlcSuffix(baseName, suffix);
            if (!string.Equals(candidateFmg, fmgName, StringComparison.OrdinalIgnoreCase) &&
                vanillaFmgs.TryGetValue(candidateFmg, out var sibMap) &&
                sibMap.TryGetValue(tid, out value))
            {
                return true;
            }
        }

        value = null;
        return false;
    }

    private static Dictionary<string, Dictionary<int, string>> CloneFmgDictionary(
        Dictionary<string, Dictionary<int, string>> src)
    {
        var copy = new Dictionary<string, Dictionary<int, string>>(src.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in src)
            copy[k] = new Dictionary<int, string>(v);
        return copy;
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
