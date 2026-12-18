using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ERTextEditor.Core;

public sealed class UiLocaleData
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("game_lang")]
    public string GameLang { get; set; } = "engus";

    [JsonPropertyName("ui")]
    public Dictionary<string, string> Ui { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("fmg")]
    public Dictionary<string, string> Fmg { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("tabs")]
    public Dictionary<string, string> Tabs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public readonly record struct UiLocaleInfo(string Code, string Name, string GameLang);

public static class Localization
{
    private static readonly string[] PreferredOrder =
    {
        "en", "ru", "zh-CN", "zh-TW", "ja", "de", "fr", "it", "ko", "pl", "pt-BR", "es-419", "es", "th", "ar",
    };

    private static readonly FrozenDictionary<string, UiLocaleData> LocaleMap;
    public static IReadOnlyList<UiLocaleInfo> Locales { get; }

    static Localization()
    {
        var rawMap = new Dictionary<string, UiLocaleData>(StringComparer.OrdinalIgnoreCase);
        Assembly asm = Assembly.GetExecutingAssembly();
        foreach (string resName in asm.GetManifestResourceNames())
        {
            if (!resName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                !resName.Contains(".Localization.", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using Stream? stream = asm.GetManifestResourceStream(resName);
            if (stream is null) continue;
            var data = JsonSerializer.Deserialize<UiLocaleData>(stream);
            if (data is null || string.IsNullOrWhiteSpace(data.Code)) continue;
            data.Ui = new Dictionary<string, string>(data.Ui, StringComparer.Ordinal);
            data.Fmg = new Dictionary<string, string>(data.Fmg, StringComparer.OrdinalIgnoreCase);
            data.Tabs = new Dictionary<string, string>(data.Tabs, StringComparer.OrdinalIgnoreCase);
            rawMap[data.Code] = data;
        }

        LocaleMap = rawMap.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        var ordered = new List<UiLocaleInfo>(PreferredOrder.Length);
        foreach (string code in PreferredOrder)
        {
            if (LocaleMap.TryGetValue(code, out var loc))
                ordered.Add(new UiLocaleInfo(loc.Code, loc.Name, loc.GameLang));
        }
        foreach (var kv in LocaleMap.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (ordered.All(x => !string.Equals(x.Code, kv.Value.Code, StringComparison.OrdinalIgnoreCase)))
                ordered.Add(new UiLocaleInfo(kv.Value.Code, kv.Value.Name, kv.Value.GameLang));
        }
        Locales = ordered;
    }

    public static string NormalizeLocaleCode(string? code)
    {
        if (!string.IsNullOrWhiteSpace(code) && LocaleMap.TryGetValue(code.Trim(), out var loc))
            return loc.Code;
        return "en";
    }

    public static (string UiCode, string GameLang) DetectSystemLocale()
    {
        CultureInfo ci = CultureInfo.CurrentUICulture;
        string full = ci.Name;
        string two = ci.TwoLetterISOLanguageName.ToLowerInvariant();

        string uiCode = two switch
        {
            "ru" => "ru",
            "ja" => "ja",
            "de" => "de",
            "fr" => "fr",
            "it" => "it",
            "ko" => "ko",
            "pl" => "pl",
            "pt" => "pt-BR",
            "th" => "th",
            "ar" => "ar",
            "zh" => full.Contains("TW", StringComparison.OrdinalIgnoreCase) ||
                   full.Contains("HK", StringComparison.OrdinalIgnoreCase) ||
                   full.Contains("MO", StringComparison.OrdinalIgnoreCase) ||
                   full.Contains("Hant", StringComparison.OrdinalIgnoreCase)
                ? "zh-TW"
                : "zh-CN",
            "es" => full.Equals("es-ES", StringComparison.OrdinalIgnoreCase) ? "es" : "es-419",
            _ => "en",
        };

        string norm = NormalizeLocaleCode(uiCode);
        string gameLang = LocaleMap.TryGetValue(norm, out var data) ? data.GameLang : "engus";
        return (norm, gameLang);
    }

    public static string GetUi(string? uiLang, string key)
    {
        string code = NormalizeLocaleCode(uiLang);
        if (LocaleMap.TryGetValue(code, out var loc) && loc.Ui.TryGetValue(key, out string? val))
            return val;
        if (LocaleMap.TryGetValue("en", out var en) && en.Ui.TryGetValue(key, out string? fallback))
            return fallback;
        return key;
    }

    public static string GetFmg(string fmgName, string? uiLang)
    {
        string code = NormalizeLocaleCode(uiLang);
        if (LocaleMap.TryGetValue(code, out var loc) && loc.Fmg.TryGetValue(fmgName, out string? val))
            return val;
        if (LocaleMap.TryGetValue("en", out var en) && en.Fmg.TryGetValue(fmgName, out string? fallback))
            return fallback;
        return fmgName;
    }

    public static string GetTab(string tabKey, string? uiLang)
    {
        string code = NormalizeLocaleCode(uiLang);
        if (LocaleMap.TryGetValue(code, out var loc) && loc.Tabs.TryGetValue(tabKey, out string? val))
            return val;
        if (LocaleMap.TryGetValue("en", out var en) && en.Tabs.TryGetValue(tabKey, out string? fallback))
            return fallback;
        return tabKey;
    }

    public static UiLocaleData? GetRawLocale(string code)
    {
        return LocaleMap.TryGetValue(code, out var loc) ? loc : null;
    }
}
