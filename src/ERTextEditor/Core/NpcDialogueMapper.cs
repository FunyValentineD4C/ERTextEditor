using System.Collections.Frozen;

namespace ERTextEditor.Core;

public readonly record struct NpcSpeakerInfo(
    string SpeakerKey,
    string DisplayName,
    string SearchAliases,
    int PrimaryNpcNameId,
    bool IsGenericGroup);

/// <summary>
/// Automatically maps Elden Ring TalkMsg / TalkMsg_FemalePC_Alt dialogue IDs to their speaking NPC
/// using FromSoftware's numeric speaker-block convention and NpcName.fmg live lookup.
/// </summary>
public static class NpcDialogueMapper
{
    private sealed record SpeakerSpec(
        string SpeakerKey,
        int PrimaryNpcNameId,
        int[] AliasNpcNameIds,
        string FallbackEnName,
        string ExtraEnAliases,
        bool IsGenericGroup = false);

    private static readonly int[] FormulaOffsets = { 0, 1, 2, 10 };

    private static readonly SpeakerSpec IrinaSpec = new(
        "npc:310_irina",
        131000,
        Array.Empty<int>(),
        "Irina of Morne",
        "Irina",
        false);

    private static readonly SpeakerSpec HyettaSpec = new(
        "npc:310_hyetta",
        131010,
        new[] { 131011 },
        "Lightseeker Hyetta",
        "Hyetta",
        false);

    private static readonly SpeakerSpec YuraSpec = new(
        "npc:318_yura",
        131800,
        Array.Empty<int>(),
        "Yura, Hunter of Bloody Fingers",
        "Yura",
        false);

    private static readonly SpeakerSpec ShabririSpec = new(
        "npc:318_shabriri",
        131801,
        new[] { 131802 },
        "Shabriri",
        "Shabriri",
        false);

    private static readonly SpeakerSpec BaseGhostsSpec = new(
        "npc:ghosts",
        0,
        Array.Empty<int>(),
        "Wandering Ghost / Spirit",
        "Ghost Spirit",
        true);

    private static readonly SpeakerSpec PlayerVoiceSpec = new(
        "npc:player_voice",
        0,
        Array.Empty<int>(),
        "Player Voice",
        "Player Voice",
        true);

    private static readonly SpeakerSpec NarratorCutSpec = new(
        "npc:cut_narrator",
        0,
        Array.Empty<int>(),
        "Narrator / Intro",
        "Narrator Intro",
        true);

    private static readonly SpeakerSpec BaseCutSpec = new(
        "npc:cut_base",
        0,
        Array.Empty<int>(),
        "Cutscene (Base Game)",
        "Cutscene",
        true);

    private static readonly SpeakerSpec DlcCutSpec = new(
        "npc:cut_dlc",
        0,
        Array.Empty<int>(),
        "Cutscene (DLC)",
        "Cutscene DLC",
        true);

    private static readonly FrozenDictionary<int, SpeakerSpec> BaseOverrides =
        new Dictionary<int, SpeakerSpec>
        {
            [101] = new("npc:101", 175000, new[] { 175001 }, "Finger Reader Crone", "Finger Reader Crone"),
            [106] = new("npc:106", 110600, new[] { 110610 }, "Ranni the Witch", "Ranni Renna"),
            [201] = new("npc:201", 0, new[] { 120000 }, "Juvenile Scholars (Rennala)", "Sweetings Juvenile Scholars Rennala", true),
            [202] = new("npc:202", 120200, new[] { 902110001 }, "Gurranq / Maliketh", "Gurranq Maliketh Beast Clergyman"),
            [203] = new("npc:203", 902120000, new[] { 902120001 }, "Malenia, Blade of Miquella", "Malenia"),
            [204] = new("npc:204", 902130002, new[] { 902130000, 902130003 }, "Morgott / Margit", "Morgott Margit"),
            [206] = new("npc:206", 904720000, new[] { 904720001, 904720002 }, "Godfrey / Hoarah Loux", "Godfrey Hoarah Loux"),
            [207] = new("npc:207", 904750000, Array.Empty<int>(), "Godrick the Grafted", "Godrick"),
            [209] = new("npc:209", 904800000, new[] { 904800002 }, "Mohg, Lord of Blood", "Mohg"),
            [214] = new("npc:214", 904710001, Array.Empty<int>(), "Rykard, Lord of Blasphemy", "Rykard"),
            [221] = new("npc:221", 0, Array.Empty<int>(), "Misc NPC (221)", "", true),
            [227] = new("npc:227", 0, Array.Empty<int>(), "Spirit Jellyfish Aurelia", "Aurelia Jellyfish"),
            [303] = new("npc:303", 0, Array.Empty<int>(), "Cut NPC (303)", "", true),
            [313] = new("npc:313", 131300, new[] { 131310 }, "Rya / Zorayas", "Rya Zorayas"),
            [319] = new("npc:319", 131900, new[] { 131901, 131910 }, "D, Hunter of the Dead", "D Hunter of the Dead Beholder"),
            [320] = new("npc:320", 132001, new[] { 132002, 132000 }, "Roderika", "Roderika"),
            [332] = new("npc:332", 0, Array.Empty<int>(), "Volcano Manor Ghost", "Ghost Rykard", true),
            [337] = new("npc:337", 0, Array.Empty<int>(), "Cut NPC (Shanehaight)", "Shanehaight", true),
            [801] = new("npc:801", 180101, new[] { 180102, 180103 }, "Nomadic Merchant", "Nomadic Merchant"),
            [917] = new("npc:917", 0, Array.Empty<int>(), "Spirit / Colosseum Voice", "Voice", true),
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<int, SpeakerSpec> DlcOverrides =
        new Dictionary<int, SpeakerSpec>
        {
            [101] = new("npc:dlc101", 905130000, new[] { 905130001 }, "Messmer the Impaler", "Messmer"),
            [104] = new("npc:dlc104", 905051000, Array.Empty<int>(), "Midra, Lord of Frenzied Flame", "Midra"),
            [106] = new("npc:dlc106", 140600, new[] { 140601 }, "Dragon Communion Priestess", "Dragon Communion Priestess Florissax"),
            [107] = new("npc:dlc107", 905220001, new[] { 905220000 }, "Miquella / Promised Consort Radahn", "Miquella Radahn"),
            [113] = new("npc:dlc113", 141300, new[] { 141301, 141302 }, "Fire Knight Queelign", "Queelign"),
            [150] = new("npc:dlc_ghosts", 0, Array.Empty<int>(), "Wandering Ghost (DLC)", "Ghost Spirit DLC", true),
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<int, string> BaseEnAliases =
        new Dictionary<int, string>
        {
            [100] = "Melina",
            [102] = "Enia Finger Reader",
            [112] = "Goldmask",
            [200] = "Rennala",
            [213] = "Hewg",
            [216] = "Blaidd",
            [218] = "Asimi",
            [219] = "Albus",
            [220] = "Alexander",
            [223] = "Boc",
            [224] = "Iji",
            [226] = "Jar-Bairn",
            [228] = "Latenna",
            [300] = "Tanith",
            [301] = "Varre Varré",
            [302] = "Gostoc",
            [307] = "Seluvis",
            [309] = "Patches",
            [311] = "Edgar",
            [312] = "Jerren",
            [314] = "Diallos",
            [316] = "Sellen",
            [321] = "Kenneth Haight",
            [322] = "Fia",
            [323] = "Dung Eater",
            [324] = "Gideon Ofnir",
            [325] = "Rogier",
            [326] = "Bernahl",
            [330] = "Miriel",
            [331] = "Blackguard Boggart",
            [333] = "Thops",
            [334] = "Nepheli Loux",
            [335] = "Rico",
            [348] = "Millicent",
            [349] = "Gowry",
            [351] = "Corhyn",
            [800] = "Kale Kalé Merchant",
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<int, string> DlcEnAliases =
        new Dictionary<int, string>
        {
            [102] = "Hornsent Grandam",
            [103] = "Igon",
            [105] = "St. Trina",
            [109] = "Jolan Jolán",
            [114] = "Hornsent",
            [115] = "Moore",
            [116] = "Ansbach",
            [117] = "Freyja",
            [118] = "Leda",
            [119] = "Thiollier",
            [120] = "Ymir",
            [125] = "Dryleaf Dane",
        }.ToFrozenDictionary();

    private static readonly FrozenDictionary<int, string> ReverseNpcIdMap =
        new Dictionary<int, string>
        {
            [175000] = "npc:101",
            [175001] = "npc:101",
            [175002] = "npc:101",
            [175003] = "npc:101",
            [175004] = "npc:101",
            [110600] = "npc:106",
            [110610] = "npc:106",
            [902030000] = "npc:200",
            [902030001] = "npc:200",
            [120200] = "npc:202",
            [902110001] = "npc:202",
            [902120000] = "npc:203",
            [902120001] = "npc:203",
            [902130000] = "npc:204",
            [902130002] = "npc:204",
            [902130003] = "npc:204",
            [904720000] = "npc:206",
            [904720001] = "npc:206",
            [904720002] = "npc:206",
            [904750000] = "npc:207",
            [904800000] = "npc:209",
            [904800002] = "npc:209",
            [904710001] = "npc:214",
            [131000] = "npc:310_irina",
            [131010] = "npc:310_hyetta",
            [131011] = "npc:310_hyetta",
            [131800] = "npc:318_yura",
            [131801] = "npc:318_shabriri",
            [131802] = "npc:318_shabriri",
            [132000] = "npc:320",
            [132001] = "npc:320",
            [132002] = "npc:320",
            [180101] = "npc:801",
            [180102] = "npc:801",
            [180103] = "npc:801",
            [905130000] = "npc:dlc101",
            [905130001] = "npc:dlc101",
            [905051000] = "npc:dlc104",
            [905220000] = "npc:dlc107",
            [905220001] = "npc:dlc107",
        }.ToFrozenDictionary();

    public static bool IsTalkMsgFmg(string fmgName)
    {
        var (baseName, _) = TextMetadata.SplitDlcSuffix(fmgName);
        return string.Equals(baseName, "TalkMsg.fmg", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(baseName, "TalkMsg_FemalePC_Alt.fmg", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsNpcNameFmg(string fmgName)
    {
        var (baseName, _) = TextMetadata.SplitDlcSuffix(fmgName);
        return string.Equals(baseName, "NpcName.fmg", StringComparison.OrdinalIgnoreCase);
    }

    public static NpcSpeakerInfo? ResolveSpeaker(int tid, Func<int, string?> lookupNpcName)
    {
        if (tid <= 0 || tid == int.MaxValue)
            return null;

        // Shared speaker blocks that split cleanly by dialogue sub-range
        if (tid >= 310_000_000 && tid <= 310_999_999)
            return BuildFromSpec(tid < 310_010_000 ? IrinaSpec : HyettaSpec, lookupNpcName);

        if (tid >= 318_000_000 && tid <= 318_999_999)
            return BuildFromSpec(tid < 318_080_000 ? YuraSpec : ShabririSpec, lookupNpcName);

        // DLC TalkMsg IDs (1_000_000_000+)
        if (tid >= 1_000_000_000)
        {
            int dlcCode = tid / 10_000_000;
            if (DlcOverrides.TryGetValue(dlcCode, out var dlcSpec))
                return BuildFromSpec(dlcSpec, lookupNpcName);

            int baseNpcId = 140_000 + (dlcCode - 100) * 100;
            DlcEnAliases.TryGetValue(dlcCode, out string? extraEn);
            return BuildFromFormula($"npc:dlc{dlcCode}", baseNpcId, $"DLC NPC #{dlcCode}", extraEn, lookupNpcName);
        }

        // Base Game NPC TalkMsg IDs (100_000_000..999_999_999)
        if (tid >= 100_000_000)
        {
            int code = tid / 1_000_000;
            if (code >= 700 && code <= 749)
                return BuildFromSpec(BaseGhostsSpec, lookupNpcName);
            if (code >= 900 && code <= 915)
                return BuildFromSpec(PlayerVoiceSpec, lookupNpcName);
            if (BaseOverrides.TryGetValue(code, out var baseSpec))
                return BuildFromSpec(baseSpec, lookupNpcName);

            if (code >= 100 && code <= 899)
            {
                int baseNpcId = 100_000 + code * 100;
                BaseEnAliases.TryGetValue(code, out string? extraEn);
                return BuildFromFormula($"npc:{code}", baseNpcId, $"NPC #{code}", extraEn, lookupNpcName);
            }
            return null;
        }

        // Intro / Narrator / Cutscenes (< 100_000_000)
        int cutCode = tid / 1_000_000;
        if (cutCode >= 10 && cutCode <= 16)
            return BuildFromSpec(NarratorCutSpec, lookupNpcName);
        if (cutCode == 20)
            return BuildFromSpec(BaseCutSpec, lookupNpcName);
        if (cutCode == 21)
            return BuildFromSpec(DlcCutSpec, lookupNpcName);

        return null;
    }

    public static string? TryGetSpeakerKeyForNpcNameId(int npcNameId)
    {
        if (npcNameId <= 0)
            return null;

        if (ReverseNpcIdMap.TryGetValue(npcNameId, out string? explicitKey))
            return explicitKey;

        // Avoid known ID collisions that point to non-speaking entities or custom mod objects
        if (npcNameId >= 110_100 && npcNameId <= 110_199)
            return null; // Torrent
        if (npcNameId >= 140_700 && npcNameId <= 140_799)
            return null; // Ancient Dragon-Man (DLC talk 107 is Miquella/Radahn)
        if (npcNameId >= 170_000 && npcNameId <= 174_999)
            return null; // World object / ERR Altar collisions

        if (npcNameId >= 140_000 && npcNameId < 145_000)
        {
            int dlcCode = 100 + (npcNameId - 140_000) / 100;
            return $"npc:dlc{dlcCode}";
        }

        if (npcNameId >= 110_000 && npcNameId < 190_000)
        {
            int code = (npcNameId - 100_000) / 100;
            return $"npc:{code}";
        }

        return null;
    }

    private static string? LookupCleanNpcName(int npcId, Func<int, string?> lookupNpcName)
    {
        if (npcId <= 0)
            return null;
        string? raw = lookupNpcName(npcId);
        if (string.IsNullOrWhiteSpace(raw) || TextMetadata.IsPlaceholderText(raw, npcId))
            return null;
        return raw.Trim();
    }

    private static NpcSpeakerInfo BuildFromSpec(SpeakerSpec spec, Func<int, string?> lookupNpcName)
    {
        string? primary = LookupCleanNpcName(spec.PrimaryNpcNameId, lookupNpcName);
        int resolvedPrimaryId = spec.PrimaryNpcNameId;
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (primary is null && spec.AliasNpcNameIds.Length > 0)
        {
            foreach (int altId in spec.AliasNpcNameIds)
            {
                string? cand = LookupCleanNpcName(altId, lookupNpcName);
                if (cand is not null)
                {
                    primary ??= cand;
                    if (resolvedPrimaryId <= 0)
                        resolvedPrimaryId = altId;
                    aliases.Add(cand);
                }
            }
        }
        else
        {
            foreach (int altId in spec.AliasNpcNameIds)
            {
                string? cand = LookupCleanNpcName(altId, lookupNpcName);
                if (cand is not null)
                    aliases.Add(cand);
            }
        }

        string displayName = primary ?? spec.FallbackEnName;
        if (!string.IsNullOrWhiteSpace(spec.ExtraEnAliases))
            aliases.Add(spec.ExtraEnAliases);
        aliases.Remove(displayName);

        return new NpcSpeakerInfo(
            spec.SpeakerKey,
            displayName,
            aliases.Count > 0 ? string.Join(' ', aliases) : "",
            resolvedPrimaryId > 0 ? resolvedPrimaryId : spec.PrimaryNpcNameId,
            spec.IsGenericGroup);
    }

    private static NpcSpeakerInfo BuildFromFormula(
        string speakerKey,
        int baseNpcId,
        string fallbackEnName,
        string? extraEnAliases,
        Func<int, string?> lookupNpcName)
    {
        string? primary = null;
        int primaryNpcId = 0;
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (int offset in FormulaOffsets)
        {
            int candidateId = baseNpcId + offset;
            string? cand = LookupCleanNpcName(candidateId, lookupNpcName);
            if (cand is null)
                continue;
            if (primary is null)
            {
                primary = cand;
                primaryNpcId = candidateId;
            }
            else
            {
                aliases.Add(cand);
            }
        }

        bool isGeneric = primary is null;
        string displayName = primary ?? fallbackEnName;
        if (!string.IsNullOrWhiteSpace(extraEnAliases))
            aliases.Add(extraEnAliases);
        aliases.Remove(displayName);

        return new NpcSpeakerInfo(
            speakerKey,
            displayName,
            aliases.Count > 0 ? string.Join(' ', aliases) : "",
            primaryNpcId,
            isGeneric);
    }
}
