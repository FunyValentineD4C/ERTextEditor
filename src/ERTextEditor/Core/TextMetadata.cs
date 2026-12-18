using System.Buffers;
using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ERTextEditor.Core;

public readonly record struct LanguageInfo(string Code, string DisplayName);

public static partial class TextMetadata
{
    public static readonly IReadOnlyList<LanguageInfo> Languages = new[]
    {
        new LanguageInfo("engus", "engus — English"),
        new LanguageInfo("rusru", "rusru — Русский (Russian)"),
        new LanguageInfo("zhocn", "zhocn — 简体中文 (Chinese Simplified)"),
        new LanguageInfo("zhotw", "zhotw — 繁體中文 (Chinese Traditional)"),
        new LanguageInfo("jpnjp", "jpnjp — 日本語 (Japanese)"),
        new LanguageInfo("deude", "deude — Deutsch (German)"),
        new LanguageInfo("frafr", "frafr — Français (French)"),
        new LanguageInfo("itait", "itait — Italiano (Italian)"),
        new LanguageInfo("korkr", "korkr — 한국어 (Korean)"),
        new LanguageInfo("polpl", "polpl — Polski (Polish)"),
        new LanguageInfo("porbr", "porbr — Português do Brasil"),
        new LanguageInfo("spaar", "spaar — Español (LatAm)"),
        new LanguageInfo("spaes", "spaes — Español (España)"),
        new LanguageInfo("thath", "thath — ไทย (Thai)"),
        new LanguageInfo("araae", "araae — العربية (Arabic)"),
    };

    public static readonly IReadOnlyList<string> FmgSortOrder = new[]
    {
        "WeaponName.fmg",
        "WeaponInfo.fmg",
        "WeaponCaption.fmg",
        "WeaponEffect.fmg",
        "ProtectorName.fmg",
        "ProtectorInfo.fmg",
        "ProtectorCaption.fmg",
        "AccessoryName.fmg",
        "AccessoryInfo.fmg",
        "AccessoryCaption.fmg",
        "GoodsName.fmg",
        "GoodsInfo.fmg",
        "GoodsInfo2.fmg",
        "GoodsCaption.fmg",
        "GoodsDialog.fmg",
        "MagicName.fmg",
        "MagicInfo.fmg",
        "MagicCaption.fmg",
        "GemName.fmg",
        "GemInfo.fmg",
        "GemCaption.fmg",
        "GemEffect.fmg",
        "ArtsName.fmg",
        "ArtsCaption.fmg",
        "NpcName.fmg",
        "PlaceName.fmg",
        "TalkMsg.fmg",
        "TalkMsg_FemalePC_Alt.fmg",
        "EventTextForTalk.fmg",
        "EventTextForMap.fmg",
        "GR_MenuText.fmg",
        "GR_LineHelp.fmg",
        "GR_KeyGuide.fmg",
        "GR_System_Message_win64.fmg",
        "GR_Dialogues.fmg",
        "ActionButtonText.fmg",
        "LoadingTitle.fmg",
        "LoadingText.fmg",
        "TutorialTitle.fmg",
        "TutorialBody.fmg",
        "BloodMsg.fmg",
        "NetworkMessage.fmg",
        "MovieSubtitle.fmg",
        "TextEmbedImageName_win64.fmg",
        "ToS_win64.fmg",
        SeamlessCoopLocale.ItemsCategory,
        SeamlessCoopLocale.MessagesCategory,
    };

    private static readonly FrozenDictionary<string, int> FmgSortIndex =
        FmgSortOrder.Select((name, idx) => (name, idx)).ToFrozenDictionary(x => x.name, x => x.idx, StringComparer.OrdinalIgnoreCase);

    public sealed record PairedFamily(string NameFmg, (string Fmg, string TabKey)[] Tabs);

    public static readonly Dictionary<string, PairedFamily> PairedFamilies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Weapon"] = new("WeaponName.fmg", new[]
        {
            ("WeaponName.fmg", "Name"),
            ("WeaponInfo.fmg", "Info"),
            ("WeaponCaption.fmg", "Description"),
        }),
        ["Goods"] = new("GoodsName.fmg", new[]
        {
            ("GoodsName.fmg", "Name"),
            ("GoodsInfo.fmg", "Info"),
            ("GoodsInfo2.fmg", "Info2"),
            ("GoodsCaption.fmg", "Description"),
            ("GoodsDialog.fmg", "Dialog"),
        }),
        ["Protector"] = new("ProtectorName.fmg", new[]
        {
            ("ProtectorName.fmg", "Name"),
            ("ProtectorInfo.fmg", "Info"),
            ("ProtectorCaption.fmg", "Description"),
        }),
        ["Accessory"] = new("AccessoryName.fmg", new[]
        {
            ("AccessoryName.fmg", "Name"),
            ("AccessoryInfo.fmg", "Info"),
            ("AccessoryCaption.fmg", "Description"),
        }),
        ["Gem"] = new("GemName.fmg", new[]
        {
            ("GemName.fmg", "Name"),
            ("GemInfo.fmg", "Info"),
            ("GemCaption.fmg", "Description"),
        }),
        ["Arts"] = new("ArtsName.fmg", new[]
        {
            ("ArtsName.fmg", "Name"),
            ("ArtsCaption.fmg", "Description"),
        }),
        ["Magic"] = new("MagicName.fmg", new[]
        {
            ("MagicName.fmg", "Name"),
            ("MagicInfo.fmg", "Info"),
            ("MagicCaption.fmg", "Description"),
        }),
    };

    private static readonly FrozenDictionary<string, string> FamilyLookup =
        PairedFamilies
            .SelectMany(kv => kv.Value.Tabs.Select(t => (t.Fmg, Family: kv.Key)))
            .ToFrozenDictionary(x => x.Fmg, x => x.Family, StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"<\?[^?>]*\?>|<[^<>]+>")]
    private static partial Regex TagRegex();

    private static readonly FrozenSet<string> PlaceholderExact = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "[error]", "error", "dummy", "(dummytext)", "<?null?>", "%null%",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public static (string BaseName, string DlcSuffix) SplitDlcSuffix(string fmgName)
    {
        if (fmgName.EndsWith("_dlc01.fmg", StringComparison.OrdinalIgnoreCase))
            return (fmgName[..^10] + ".fmg", "_dlc01");
        if (fmgName.EndsWith("_dlc02.fmg", StringComparison.OrdinalIgnoreCase))
            return (fmgName[..^10] + ".fmg", "_dlc02");
        return (fmgName, "");
    }

    public static string ApplyDlcSuffix(string baseFmgName, string dlcSuffix)
    {
        if (string.IsNullOrEmpty(dlcSuffix) || !baseFmgName.EndsWith(".fmg", StringComparison.OrdinalIgnoreCase))
            return baseFmgName;
        return baseFmgName[..^4] + dlcSuffix + ".fmg";
    }

    public static string GetFmgLabel(string fmgName, string uiLang)
    {
        string direct = Localization.GetFmg(fmgName, uiLang);
        if (!string.Equals(direct, fmgName, StringComparison.OrdinalIgnoreCase))
            return direct;

        var (baseName, dlcSuffix) = SplitDlcSuffix(fmgName);
        if (string.IsNullOrEmpty(dlcSuffix))
            return fmgName;

        string baseLabel = Localization.GetFmg(baseName, uiLang);
        string tag = dlcSuffix.Equals("_dlc01", StringComparison.OrdinalIgnoreCase) ? " [DLC1]" : " [DLC2]";
        return baseLabel + tag;
    }

    public static int GetFmgOrder(string fmgName)
    {
        var (baseName, dlcSuffix) = SplitDlcSuffix(fmgName);
        int baseIdx = FmgSortIndex.TryGetValue(baseName, out int idx) ? idx : FmgSortOrder.Count;
        int dlcRank = dlcSuffix switch
        {
            "_dlc01" => 1,
            "_dlc02" => 2,
            _ => 0,
        };
        return baseIdx * 4 + dlcRank;
    }

    public static string? GetFamilyForFmg(string fmgName)
    {
        var (baseName, _) = SplitDlcSuffix(fmgName);
        return FamilyLookup.TryGetValue(baseName, out string? fam) ? fam : null;
    }

    public static bool IsWeaponCopyFmg(string fmgName)
    {
        var (baseName, _) = SplitDlcSuffix(fmgName);
        return string.Equals(baseName, "WeaponCaption.fmg", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(baseName, "WeaponInfo.fmg", StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeSearch(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return "";

        char[]? rented = null;
        Span<char> buf = text.Length <= 512
            ? stackalloc char[text.Length]
            : (rented = ArrayPool<char>.Shared.Rent(text.Length)).AsSpan(0, text.Length);

        try
        {
            int len = 0;
            bool prevSpace = false;
            foreach (char ch in text)
            {
                if (char.IsWhiteSpace(ch))
                {
                    if (len > 0 && !prevSpace)
                    {
                        buf[len++] = ' ';
                        prevSpace = true;
                    }
                }
                else
                {
                    char lower = char.ToLowerInvariant(ch);
                    if (lower == 'ё')
                        lower = 'е';
                    buf[len++] = lower;
                    prevSpace = false;
                }
            }
            if (len > 0 && buf[len - 1] == ' ')
                len--;
            return len == 0 ? "" : new string(buf[..len]);
        }
        finally
        {
            if (rented is not null)
                ArrayPool<char>.Shared.Return(rented);
        }
    }

    public static List<string> ExtractTags(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return new List<string>();
        return TagRegex().Matches(text).Select(m => m.Value).ToList();
    }

    public static bool IsPlaceholderText(string? text, int? tid = null)
    {
        if (tid == int.MaxValue)
            return true;
        string s = (text ?? "").Trim();
        if (s.Length == 0)
            return true;
        return PlaceholderExact.Contains(s) ||
               string.Equals(s, "err dummy", StringComparison.OrdinalIgnoreCase) ||
               s.StartsWith("[ERROR]", StringComparison.OrdinalIgnoreCase);
    }
}
