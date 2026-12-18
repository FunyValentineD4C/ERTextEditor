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

    [JsonPropertyName("reference_language")]
    public string ReferenceLanguage { get; set; } = "";

    [JsonPropertyName("check_updates_on_startup")]
    public bool CheckUpdatesOnStartup { get; set; } = true;

    [JsonPropertyName("active_profile")]
    public string ActiveProfile { get; set; } = ProfileManager.DefaultProfileId;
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

    [JsonPropertyName("deleted")]
    public Dictionary<string, Dictionary<string, List<string>>> Deleted { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, Dictionary<string, string>> GetArchiveMap(string archiveKey)
    {
        return archiveKey switch
        {
            "item" => Item,
            SeamlessCoopLocale.ArchiveKey => SeamlessCoop,
            _ => Menu,
        };
    }

    public bool IsDeleted(string archiveKey, string fmgName, string idKey)
    {
        return Deleted.TryGetValue(archiveKey, out var fmgMap) &&
               fmgMap.TryGetValue(fmgName, out var list) &&
               list.Contains(idKey, StringComparer.OrdinalIgnoreCase);
    }

    public void SetDeleted(string archiveKey, string fmgName, string idKey, bool deleted)
    {
        if (deleted)
        {
            if (!Deleted.TryGetValue(archiveKey, out var fmgMap))
            {
                fmgMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                Deleted[archiveKey] = fmgMap;
            }
            if (!fmgMap.TryGetValue(fmgName, out var list))
            {
                list = new List<string>();
                fmgMap[fmgName] = list;
            }
            if (!list.Contains(idKey, StringComparer.OrdinalIgnoreCase))
                list.Add(idKey);
        }
        else if (Deleted.TryGetValue(archiveKey, out var fmgMap) && fmgMap.TryGetValue(fmgName, out var list))
        {
            list.RemoveAll(x => string.Equals(x, idKey, StringComparison.OrdinalIgnoreCase));
            if (list.Count == 0)
                fmgMap.Remove(fmgName);
            if (fmgMap.Count == 0)
                Deleted.Remove(archiveKey);
        }
    }

    public int CountDeleted()
    {
        return Deleted.Values.Sum(fmgMap => fmgMap.Values.Sum(l => l.Count));
    }

    public int CountAll()
    {
        return Item.Values.Sum(d => d.Count) +
               Menu.Values.Sum(d => d.Count) +
               SeamlessCoop.Values.Sum(d => d.Count) +
               CountDeleted();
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

    public static string SanitizeLangCode(string? lang)
    {
        string raw = string.IsNullOrWhiteSpace(lang) ? "engus" : lang.Trim().ToLowerInvariant();
        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (char ch in raw)
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch == '_' || ch == '-')
                sb.Append(ch);
        }
        return sb.Length > 0 ? sb.ToString() : "engus";
    }

    public static string GetOverridesPath(string lang, string? profileId = null, string? baseDirOverride = null)
    {
        string safe = SanitizeLangCode(lang);
        string pid = string.IsNullOrWhiteSpace(profileId)
            ? ProfileManager.GetActiveProfile(baseDirOverride).Id
            : profileId;
        return Path.Combine(ProfileManager.GetProfileDir(pid, baseDirOverride), $"overrides_{safe}.json");
    }

    public static string ResolveOutputDir(AppConfig cfg)
    {
        string raw = string.IsNullOrWhiteSpace(cfg.OutputDir) ? "build" : cfg.OutputDir;
        return Path.IsPathRooted(raw) ? raw : Path.Combine(AppContext.BaseDirectory, raw);
    }

    public static AppConfig LoadConfig()
    {
        AppConfig? cfg = null;
        if (File.Exists(ConfigPath))
        {
            try
            {
                cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigPath), JsonOptions);
                if (cfg is not null)
                {
                    cfg.UiLanguage = Localization.NormalizeLocaleCode(cfg.UiLanguage);
                }
            }
            catch
            {
                cfg = null;
            }
        }

        if (cfg is null)
        {
            (string uiLang, string gameLang) = Localization.DetectSystemLocale();
            cfg = new AppConfig
            {
                GameDir = GameLocator.FindGameDirectory() ?? "",
                Language = gameLang,
                UiLanguage = uiLang,
            };
        }

        var manifest = ProfileManager.InitializeAndMigrate(cfg.ActiveProfile);
        cfg.ActiveProfile = manifest.ActiveProfile;
        return cfg;
    }

    public static void SaveConfig(AppConfig cfg)
    {
        WriteAtomicText(ConfigPath, JsonSerializer.Serialize(cfg, JsonOptions) + Environment.NewLine);
    }

    public static OverridesDocument LoadOverrides(string lang, string? profileId = null, string? baseDirOverride = null)
    {
        string path = GetOverridesPath(lang, profileId, baseDirOverride);
        if (!File.Exists(path))
            return new OverridesDocument();

        string? json = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                json = File.ReadAllText(path);
                break;
            }
            catch (IOException) when (attempt < 2)
            {
                Thread.Sleep(100);
            }
        }

        if (json is null)
            return new OverridesDocument();

        try
        {
            var doc = JsonSerializer.Deserialize<OverridesDocument>(json, JsonOptions);
            if (doc is not null)
            {
                doc.Item = NormalizeArchiveDict(doc.Item);
                doc.Menu = NormalizeArchiveDict(doc.Menu);
                doc.SeamlessCoop = NormalizeArchiveDict(doc.SeamlessCoop);
                doc.Deleted = NormalizeDeletedDict(doc.Deleted);
                return doc;
            }
        }
        catch (JsonException ex)
        {
            DiagnosticLogger.Error("Overrides", $"Corrupt overrides JSON at '{path}'; preserving backup.", ex);
            TryBackupCorruptFile(path);
            return new OverridesDocument();
        }

        DiagnosticLogger.Warn("Overrides", $"Overrides JSON deserialized as null at '{path}'; preserving backup.");
        TryBackupCorruptFile(path);
        return new OverridesDocument();
    }

    public static void SaveOverrides(string lang, OverridesDocument doc, string? profileId = null, string? baseDirOverride = null)
    {
        string path = GetOverridesPath(lang, profileId, baseDirOverride);
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        WriteAtomicText(path, JsonSerializer.Serialize(doc, JsonOptions) + Environment.NewLine);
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
            {
                DiagnosticLogger.Info("Merge", $"LoadMergedArchive({lang}/{archiveKey}): no vanilla and no mod files found.");
                return null;
            }

            string vAlgo = DcxCodec.PeekAlgorithm(vanillaBytes);
            DiagnosticLogger.Info("Merge", $"LoadMergedArchive({lang}/{archiveKey}): Vanilla only ({vanillaFileName}, {vAlgo}, fmgs={vanillaFmgs.Count})");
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
        string layer0Algo = DcxCodec.PeekAlgorithm(layer0Bytes);
        var layer0Fmgs = Bnd4Fmg.LoadArchiveFmgs(layer0Bytes, oodle);
        activeLayers.Add(layer0.ModName);
        DiagnosticLogger.Info("Merge", $"LoadMergedArchive({lang}/{archiveKey}): vanilla={(vanillaFileName ?? "none")}, layer0={layer0.ModName} ({layer0.FileName}, {layer0Bytes.Length:N0}B, {layer0Algo})");

        byte[] templateBytes;
        string outputFileName;
        string templateAlgo;
        Dictionary<string, Dictionary<int, string>> mergedFmgs;

        if (vanillaBytes is not null && vanillaFmgs is not null && vanillaFileName is not null && layer0.VersionRank < vanillaRank)
        {
            // Legacy pre-1.12 mod on 1.12+ game: upgrade onto Vanilla _dlc02 template so DLC strings stay intact and mod edits load in ER 1.12+
            DiagnosticLogger.Info("Merge", $"Migrating legacy archive {layer0.FileName} (rank {layer0.VersionRank}) onto {vanillaFileName} (rank {vanillaRank}).");
            templateBytes = vanillaBytes;
            outputFileName = vanillaFileName;
            templateAlgo = DcxCodec.PeekAlgorithm(vanillaBytes);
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
            DiagnosticLogger.Info("Merge", $"LoadMergedArchive({lang}/{archiveKey}): layer{i}={layer.ModName} ({layer.FileName}, {lBytes.Length:N0}B)");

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

        DiagnosticLogger.Info("Merge", $"Merged({lang}/{archiveKey}): out={outputFileName}, layers=[{string.Join(", ", activeLayers)}], fmgs={mergedFmgs.Count}, conflicts={conflicts.Count}");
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
        string safeLang = SanitizeLangCode(cfg.Language);
        string outRoot = outputDirOverride ?? ResolveOutputDir(cfg);
        string msgOutDir = Path.Combine(outRoot, "msg", safeLang);
        Directory.CreateDirectory(msgOutDir);

        bool preferKrak = !string.Equals(cfg.Compression, "zstd", StringComparison.OrdinalIgnoreCase);
        DiagnosticLogger.Info("Build", $"BuildMod start: lang={safeLang}, comp={cfg.Compression}, out={outRoot}, edits={overrides.CountAll()}, deleted={overrides.CountDeleted()}");
        var summaries = new List<BuildArchiveSummary>();

        foreach (string archiveKey in new[] { "item", "menu" })
        {
            MergedArchive? merged = null;
            if (preloadedMerged is not null)
                preloadedMerged.TryGetValue(archiveKey, out merged);
            merged ??= LoadMergedArchive(cfg, bhd5, oodle, safeLang, archiveKey);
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

            var fmgDeletions = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            if (overrides.Deleted.TryGetValue(archiveKey, out var delArchiveMap))
            {
                foreach (var (fmgName, delKeys) in delArchiveMap)
                {
                    var delSet = new HashSet<int>();
                    foreach (string dk in delKeys)
                    {
                        if (int.TryParse(dk, out int delTid))
                            delSet.Add(delTid);
                    }
                    if (delSet.Count > 0)
                    {
                        fmgDeletions[fmgName] = delSet;
                        userEditCount += delSet.Count;
                    }
                }
            }

            var patchRes = Bnd4Fmg.PatchMsgBnd(merged.TemplateRawBytes, combinedPatch, oodle, preferKrak, ignoreMissingFmgs: true, fmgDeletions: fmgDeletions);
            var skippedFmgs = combinedPatch.Keys
                .Concat(fmgDeletions.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(k => !patchRes.TouchedFmgs.Contains(k, StringComparer.OrdinalIgnoreCase))
                .ToList();
            if (skippedFmgs.Count > 0)
                DiagnosticLogger.Warn("Build", $"Skipped {skippedFmgs.Count} override FMG table(s) not present in {archiveKey} archive: {string.Join(", ", skippedFmgs)}");
            string dstPath = Path.Combine(msgOutDir, merged.OutputFileName);
            WriteAtomicBytes(dstPath, patchRes.OutputBytes);
            DiagnosticLogger.Info("Build", $"Built {archiveKey}: {patchRes.SourceAlgo} -> {patchRes.OutputAlgo}, edits={userEditCount}, bytes={patchRes.OutputBytes.Length:N0}, path={dstPath}");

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

        var usedNames = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string[] dirs = modOverlayDir.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string rawRoot in dirs)
        {
            string modRoot = rawRoot.TrimEnd('\\', '/');
            string baseName = Path.GetFileName(modRoot);
            if (string.IsNullOrWhiteSpace(baseName))
                baseName = modRoot;
            int seen = usedNames.GetValueOrDefault(baseName) + 1;
            usedNames[baseName] = seen;
            string modName = seen == 1 ? baseName : $"{baseName} #{seen}";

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

    private static Dictionary<string, Dictionary<string, string>> NormalizeArchiveDict(
        Dictionary<string, Dictionary<string, string>>? raw)
    {
        var norm = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        if (raw is null) return norm;
        foreach (var (k, v) in raw)
            norm[k] = new Dictionary<string, string>(v ?? new(), StringComparer.Ordinal);
        return norm;
    }

    private static Dictionary<string, Dictionary<string, List<string>>> NormalizeDeletedDict(
        Dictionary<string, Dictionary<string, List<string>>>? raw)
    {
        var norm = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
        if (raw is null) return norm;
        foreach (var (arch, fmgMap) in raw)
        {
            var inner = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (fmgMap is not null)
            {
                foreach (var (fn, ids) in fmgMap)
                    inner[fn] = ids?.Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
            }
            norm[arch] = inner;
        }
        return norm;
    }

    internal static void WriteAtomicText(string path, string content)
    {
        byte[] bytes = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content);
        WriteAtomicBytes(path, bytes);
    }

    internal static void WriteAtomicBytes(string path, byte[] bytes)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        string tmp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            throw;
        }
    }

    internal static void TryBackupCorruptFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                string bak = $"{path}.corrupt_{DateTime.UtcNow:yyyyMMddHHmmss}.bak";
                File.Copy(path, bak, overwrite: true);
            }
        }
        catch
        {
        }
    }
}
