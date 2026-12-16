using System.Text.RegularExpressions;

namespace ERTextEditor.Core;

public readonly record struct LanguageInfo(string Code, string DisplayName);

public static class TextMetadata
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

    private static readonly Dictionary<string, (string En, string Ru)> FmgLabels =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["WeaponName.fmg"] = ("Weapons — Names", "Оружие — названия"),
            ["WeaponInfo.fmg"] = ("Weapons — Short Info", "Оружие — краткое инфо"),
            ["WeaponCaption.fmg"] = ("Weapons — Descriptions", "Оружие — описания"),
            ["WeaponEffect.fmg"] = ("Weapons — Effects", "Оружие — эффекты"),
            ["ProtectorName.fmg"] = ("Armor — Names", "Броня — названия"),
            ["ProtectorInfo.fmg"] = ("Armor — Short Info", "Броня — краткое инфо"),
            ["ProtectorCaption.fmg"] = ("Armor — Descriptions", "Броня — описания"),
            ["AccessoryName.fmg"] = ("Talismans — Names", "Талисманы — названия"),
            ["AccessoryInfo.fmg"] = ("Talismans — Short Info", "Талисманы — краткое инфо"),
            ["AccessoryCaption.fmg"] = ("Talismans — Descriptions", "Талисманы — описания"),
            ["GoodsName.fmg"] = ("Items — Names", "Предметы — названия"),
            ["GoodsInfo.fmg"] = ("Items — Short Info", "Предметы — краткое инфо"),
            ["GoodsInfo2.fmg"] = ("Items — Extra Info", "Предметы — доп. инфо"),
            ["GoodsCaption.fmg"] = ("Items — Descriptions", "Предметы — описания"),
            ["GoodsDialog.fmg"] = ("Items — Dialogs", "Предметы — диалоги"),
            ["MagicName.fmg"] = ("Spells — Names", "Заклинания — названия"),
            ["MagicInfo.fmg"] = ("Spells — Short Info", "Заклинания — краткое инфо"),
            ["MagicCaption.fmg"] = ("Spells — Descriptions", "Заклинания — описания"),
            ["GemName.fmg"] = ("Ashes of War — Names", "Пеплы войны — названия"),
            ["GemInfo.fmg"] = ("Ashes of War — Short Info", "Пеплы войны — краткое инфо"),
            ["GemCaption.fmg"] = ("Ashes of War — Descriptions", "Пеплы войны — описания"),
            ["GemEffect.fmg"] = ("Ashes of War — Effects", "Пеплы войны — эффекты"),
            ["ArtsName.fmg"] = ("Skills — Names", "Навыки — названия"),
            ["ArtsCaption.fmg"] = ("Skills — Descriptions", "Навыки — описания"),
            ["NpcName.fmg"] = ("Bosses & NPCs — Names", "Боссы и NPC — имена"),
            ["PlaceName.fmg"] = ("Locations — Names", "Локации — названия"),
            ["TalkMsg.fmg"] = ("NPC Dialogue (Main)", "Реплики NPC (основные)"),
            ["TalkMsg_FemalePC_Alt.fmg"] = ("NPC Dialogue (Female PC)", "Реплики NPC (жен. персонаж)"),
            ["EventTextForTalk.fmg"] = ("Event Dialogues & Subtitles", "Диалоги и субтитры событий"),
            ["EventTextForMap.fmg"] = ("Map Banners (YOU DIED, etc.)", "Надписи мира (ВЫ ПОГИБЛИ и др.)"),
            ["GR_MenuText.fmg"] = ("Menus & UI", "Меню и интерфейс"),
            ["GR_LineHelp.fmg"] = ("Bottom Line Help", "Подсказки внизу экрана"),
            ["GR_KeyGuide.fmg"] = ("Key Prompts", "Подсказки клавиш"),
            ["GR_System_Message_win64.fmg"] = ("System Messages", "Системные сообщения"),
            ["GR_Dialogues.fmg"] = ("Confirmation Prompts", "Окна подтверждения"),
            ["ActionButtonText.fmg"] = ("Action Buttons", "Кнопки действий"),
            ["LoadingTitle.fmg"] = ("Loading Screen — Titles", "Экраны загрузки — заголовки"),
            ["LoadingText.fmg"] = ("Loading Screen — Descriptions", "Экраны загрузки — тексты"),
            ["TutorialTitle.fmg"] = ("Tutorials — Titles", "Обучение — заголовки"),
            ["TutorialBody.fmg"] = ("Tutorials — Body", "Обучение — тексты"),
            ["BloodMsg.fmg"] = ("Message Templates", "Шаблоны сообщений на земле"),
            ["NetworkMessage.fmg"] = ("Network Notifications", "Сетевые уведомления"),
            ["MovieSubtitle.fmg"] = ("Cutscene Subtitles", "Субтитры роликов"),
            ["TextEmbedImageName_win64.fmg"] = ("Embedded Text Icons", "Встроенные иконки текста"),
            ["ToS_win64.fmg"] = ("Terms of Service", "Пользовательское соглашение"),
        };

    public static readonly IReadOnlyList<string> FmgSortOrder = FmgLabels.Keys.ToList();

    private static readonly Dictionary<string, int> FmgSortIndex =
        FmgSortOrder.Select((name, idx) => (name, idx)).ToDictionary(x => x.name, x => x.idx, StringComparer.OrdinalIgnoreCase);

    public sealed record PairedFamily(string NameFmg, (string Fmg, string EnTab, string RuTab)[] Tabs);

    public static readonly Dictionary<string, PairedFamily> PairedFamilies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Weapon"] = new("WeaponName.fmg", new[]
        {
            ("WeaponName.fmg", "Name", "Название"),
            ("WeaponInfo.fmg", "Info", "Инфо"),
            ("WeaponCaption.fmg", "Description", "Описание"),
        }),
        ["Goods"] = new("GoodsName.fmg", new[]
        {
            ("GoodsName.fmg", "Name", "Название"),
            ("GoodsInfo.fmg", "Info", "Инфо"),
            ("GoodsInfo2.fmg", "Info 2", "Инфо 2"),
            ("GoodsCaption.fmg", "Description", "Описание"),
            ("GoodsDialog.fmg", "Dialog", "Диалог"),
        }),
        ["Protector"] = new("ProtectorName.fmg", new[]
        {
            ("ProtectorName.fmg", "Name", "Название"),
            ("ProtectorInfo.fmg", "Info", "Инфо"),
            ("ProtectorCaption.fmg", "Description", "Описание"),
        }),
        ["Accessory"] = new("AccessoryName.fmg", new[]
        {
            ("AccessoryName.fmg", "Name", "Название"),
            ("AccessoryInfo.fmg", "Info", "Инфо"),
            ("AccessoryCaption.fmg", "Description", "Описание"),
        }),
        ["Gem"] = new("GemName.fmg", new[]
        {
            ("GemName.fmg", "Name", "Название"),
            ("GemInfo.fmg", "Info", "Инфо"),
            ("GemCaption.fmg", "Description", "Описание"),
        }),
        ["Arts"] = new("ArtsName.fmg", new[]
        {
            ("ArtsName.fmg", "Name", "Название"),
            ("ArtsCaption.fmg", "Description", "Описание"),
        }),
        ["Magic"] = new("MagicName.fmg", new[]
        {
            ("MagicName.fmg", "Name", "Название"),
            ("MagicInfo.fmg", "Info", "Инфо"),
            ("MagicCaption.fmg", "Description", "Описание"),
        }),
    };

    private static readonly Dictionary<string, string> FamilyLookup =
        PairedFamilies
            .SelectMany(kv => kv.Value.Tabs.Select(t => (t.Fmg, Family: kv.Key)))
            .ToDictionary(x => x.Fmg, x => x.Family, StringComparer.OrdinalIgnoreCase);

    private static readonly Regex TagRegex = new(@"<\?[^?>]*\?>|<[^<>]+>", RegexOptions.Compiled);
    private static readonly Regex MultiSpaceRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly HashSet<string> PlaceholderExact = new(StringComparer.OrdinalIgnoreCase)
    {
        "[error]", "error", "dummy", "(dummytext)", "<?null?>", "%null%",
    };

    public static string GetFmgLabel(string fmgName, string uiLang)
    {
        if (FmgLabels.TryGetValue(fmgName, out var pair))
            return uiLang == "ru" ? pair.Ru : pair.En;
        return fmgName;
    }

    public static int GetFmgOrder(string fmgName)
    {
        return FmgSortIndex.TryGetValue(fmgName, out int idx) ? idx : FmgSortOrder.Count;
    }

    public static string? GetFamilyForFmg(string fmgName)
    {
        return FamilyLookup.TryGetValue(fmgName, out string? fam) ? fam : null;
    }

    public static string NormalizeSearch(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        string s = text.Replace('\u00A0', ' ').Replace("\r\n", " ").Replace('\n', ' ');
        s = s.ToLowerInvariant().Replace('ё', 'е');
        return MultiSpaceRegex.Replace(s, " ").Trim();
    }

    public static List<string> ExtractTags(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return new List<string>();
        return TagRegex.Matches(text).Select(m => m.Value).ToList();
    }

    public static bool IsPlaceholderText(string? text)
    {
        string s = (text ?? "").Trim();
        if (s.Length == 0)
            return true;
        return PlaceholderExact.Contains(s) ||
               s.StartsWith("[ERROR]", StringComparison.OrdinalIgnoreCase);
    }
}
