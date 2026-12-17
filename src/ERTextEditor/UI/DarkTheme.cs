using System.Runtime.InteropServices;

namespace ERTextEditor.UI;

public static class DarkTheme
{
    public static readonly Color BgMain = Color.FromArgb(24, 26, 32);
    public static readonly Color BgPanel = Color.FromArgb(32, 35, 43);
    public static readonly Color BgInput = Color.FromArgb(20, 22, 27);
    public static readonly Color BgButton = Color.FromArgb(44, 49, 60);
    public static readonly Color BgAccent = Color.FromArgb(45, 95, 158);
    public static readonly Color FgText = Color.FromArgb(230, 233, 239);
    public static readonly Color FgMuted = Color.FromArgb(154, 163, 178);
    public static readonly Color FgAccent = Color.FromArgb(110, 181, 255);
    public static readonly Color FgWarn = Color.FromArgb(245, 196, 81);
    public static readonly Color FgConflict = Color.FromArgb(255, 179, 92);
    public static readonly Color FgError = Color.FromArgb(255, 118, 118);
    public static readonly Color FgEdited = Color.FromArgb(126, 231, 135);
    public static readonly Color Border = Color.FromArgb(52, 58, 72);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    public static void EnableDarkTitleBar(Form form)
    {
        try
        {
            int useDark = 1;
            _ = DwmSetWindowAttribute(form.Handle, 20, ref useDark, sizeof(int));
        }
        catch
        {
        }
    }

    public static void StyleButton(Button btn, bool accent = false)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = accent ? Color.FromArgb(72, 130, 204) : Border;
        btn.BackColor = accent ? BgAccent : BgButton;
        btn.ForeColor = Color.White;
        btn.Cursor = Cursors.Hand;
    }

    public static void StyleTextBox(TextBox tb)
    {
        tb.BackColor = BgInput;
        tb.ForeColor = FgText;
        tb.BorderStyle = BorderStyle.FixedSingle;
    }

    public static void StyleCombo(ComboBox cb)
    {
        cb.BackColor = BgInput;
        cb.ForeColor = FgText;
        cb.FlatStyle = FlatStyle.Flat;
    }
}
