namespace ERTextEditor.Core;

public sealed record MissingIdCandidate(string ArchiveKey, string FmgName, int Tid, string EnglishText);

public static class TranslationHelper
{
    public static List<MissingIdCandidate> FindMissingIdsFromLanguage(
        AppConfig cfg,
        Bhd5Reader? bhd5,
        OodleNative? oodle,
        string sourceLang,
        Dictionary<string, MergedArchive> targetMerged,
        OverridesDocument targetOverrides)
    {
        var results = new List<MissingIdCandidate>();
        foreach (string archiveKey in new[] { "item", "menu" })
        {
            if (!targetMerged.TryGetValue(archiveKey, out var dstMerged))
                continue;

            MergedArchive? srcMerged = ModProject.LoadMergedArchive(cfg, bhd5, oodle, sourceLang, archiveKey);
            if (srcMerged is null)
                continue;

            var ovArch = targetOverrides.GetArchiveMap(archiveKey);
            foreach (var (fmgName, srcMap) in srcMerged.Fmgs)
            {
                if (!dstMerged.Fmgs.TryGetValue(fmgName, out var dstMap))
                    continue;

                ovArch.TryGetValue(fmgName, out var ovMap);
                foreach (var (tid, srcTxt) in srcMap.OrderBy(kv => kv.Key))
                {
                    if (dstMap.ContainsKey(tid))
                        continue;
                    if (ovMap is not null && ovMap.ContainsKey(tid.ToString()))
                        continue;
                    if (TextMetadata.IsPlaceholderText(srcTxt, tid))
                        continue;

                    results.Add(new MissingIdCandidate(archiveKey, fmgName, tid, srcTxt));
                }
            }
        }
        return results;
    }

    public static Dictionary<(string Archive, string FmgName, string IdKey), string> LoadReferenceMap(
        AppConfig cfg,
        Bhd5Reader? bhd5,
        OodleNative? oodle,
        string refLang,
        string? resolvedGameDir)
    {
        var map = new Dictionary<(string Archive, string FmgName, string IdKey), string>();
        if (string.IsNullOrWhiteSpace(refLang))
            return map;

        foreach (string archiveKey in new[] { "item", "menu" })
        {
            MergedArchive? merged = ModProject.LoadMergedArchive(cfg, bhd5, oodle, refLang, archiveKey);
            if (merged is null)
                continue;

            foreach (var (fmgName, idMap) in merged.Fmgs)
            {
                foreach (var (tid, txt) in idMap)
                {
                    map[(archiveKey, fmgName, tid.ToString())] = txt;
                }
            }
        }

        string? seamlessDir = SeamlessCoopLocale.FindLocaleDirectory(cfg.SeamlessCoopDir, resolvedGameDir, cfg.ModOverlayDir);
        if (seamlessDir is not null)
        {
            LoadedSeamlessLocale? sc = SeamlessCoopLocale.Load(seamlessDir, refLang);
            if (sc is not null)
            {
                foreach (var (key, val) in sc.Entries)
                {
                    map[(SeamlessCoopLocale.ArchiveKey, SeamlessCoopLocale.GetCategoryForKey(key), key)] = val;
                }
            }
        }

        return map;
    }
}
