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
    public static readonly Color FgDeleted = Color.FromArgb(196, 128, 128);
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

    public static void StyleMenuStrip(MenuStrip menu)
    {
        menu.BackColor = BgMain;
        menu.ForeColor = FgText;
        menu.Renderer = new DarkMenuRenderer();
        menu.Padding = new Padding(6, 2, 0, 2);
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColorTable()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? FgText : FgMuted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = FgText;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            using var brush = new SolidBrush(FgAccent);
            e.Graphics.FillEllipse(brush, e.ImageRectangle.Left + 4, e.ImageRectangle.Top + 4, 8, 8);
        }
    }

    private sealed class DarkMenuColorTable : ProfessionalColorTable
    {
        public override Color MenuStripGradientBegin => BgMain;
        public override Color MenuStripGradientEnd => BgMain;
        public override Color MenuItemSelected => BgAccent;
        public override Color MenuItemSelectedGradientBegin => BgAccent;
        public override Color MenuItemSelectedGradientEnd => BgAccent;
        public override Color MenuItemPressedGradientBegin => BgPanel;
        public override Color MenuItemPressedGradientEnd => BgPanel;
        public override Color MenuItemBorder => Border;
        public override Color MenuBorder => Border;
        public override Color ToolStripDropDownBackground => BgPanel;
        public override Color ImageMarginGradientBegin => BgPanel;
        public override Color ImageMarginGradientMiddle => BgPanel;
        public override Color ImageMarginGradientEnd => BgPanel;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Border;
        public override Color CheckBackground => BgAccent;
        public override Color CheckSelectedBackground => BgAccent;
        public override Color CheckPressedBackground => BgAccent;
    }
}
