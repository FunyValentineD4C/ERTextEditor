using ERTextEditor.Core;

namespace ERTextEditor.UI;

public static class UiStrings
{
    public static string T(string uiLang, string key) => Localization.GetUi(uiLang, key);

    public static string GetTabLabel(string tabKey, string uiLang) => Localization.GetTab(tabKey, uiLang);
}
