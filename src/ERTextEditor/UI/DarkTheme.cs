using System.Runtime.InteropServices;

namespace ERTextEditor.UI;

public static class DarkTheme
{
    // Ocean Solitude × Chromatic Prism Dark Token System (all body text >= 4.5:1 WCAG AA)
    public static readonly Color BgMain = Color.FromArgb(7, 17, 31);           // #07111F Deep Prussian abyssal shell
    public static readonly Color BgStatus = Color.FromArgb(6, 14, 26);         // #060E1A Footer bar
    public static readonly Color BgPanel = Color.FromArgb(13, 27, 46);         // #0D1B2E Elevated card surface
    public static readonly Color BgPanelAlt = Color.FromArgb(16, 34, 58);      // #10223A Secondary header/banner surface
    public static readonly Color BgInput = Color.FromArgb(9, 20, 36);          // #091424 Inset input recess
    public static readonly Color BgRowAlt = Color.FromArgb(11, 23, 40);        // #0B1728 Subtle zebra row / table header
    public static readonly Color BgRowSelected = Color.FromArgb(26, 53, 84);   // #1A3554 Selected row Prussian glow
    public static readonly Color BgButton = Color.FromArgb(19, 38, 64);        // #132640 Secondary button
    public static readonly Color BgButtonHover = Color.FromArgb(27, 53, 88);   // #1B3558
    public static readonly Color BgButtonPress = Color.FromArgb(14, 30, 51);   // #0E1E33
    public static readonly Color BgAccent = Color.FromArgb(36, 74, 115);       // #244A73 Primary CTA Prussian Blue
    public static readonly Color BgAccentHover = Color.FromArgb(46, 93, 144);  // #2E5D90
    public static readonly Color BgAccentPress = Color.FromArgb(27, 57, 90);   // #1B395A

    public static readonly Color FgText = Color.FromArgb(234, 243, 245);       // #EAF3F5 Ocean Solitude Ice Mist
    public static readonly Color FgMuted = Color.FromArgb(138, 165, 184);      // #8AA5B8 High-legibility slate cyan
    public static readonly Color FgAccent = Color.FromArgb(120, 176, 190);     // #78B0BE Ocean Solitude Glacial Cyan
    public static readonly Color FgWarn = Color.FromArgb(240, 198, 116);       // #F0C674 Warm refraction gold
    public static readonly Color FgConflict = Color.FromArgb(240, 168, 104);   // #F0A868 Prismatic amber
    public static readonly Color FgError = Color.FromArgb(244, 135, 135);      // #F48787 Luminous coral
    public static readonly Color FgDeleted = Color.FromArgb(200, 138, 148);    // #C88A94 Soft rose
    public static readonly Color FgEdited = Color.FromArgb(126, 231, 184);     // #7EE7B8 Seafoam mint

    public static readonly Color Border = Color.FromArgb(30, 58, 90);          // #1E3A5A Subtle Prussian border
    public static readonly Color BorderGlow = Color.FromArgb(47, 92, 135);     // #2F5C87 Card top sheen / active rim
    public static readonly Color PrismWarm = Color.FromArgb(232, 168, 124);    // #E8A87C Prismatic fringe
    public static readonly Color PrismViolet = Color.FromArgb(125, 99, 184);   // #7D63B8 Chromatic violet fringe

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(nint hwnd, string? pszSubAppName, string? pszSubIdList);

    [DllImport("uxtheme.dll", EntryPoint = "#135", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int SetPreferredAppMode(int preferredAppMode);

    [DllImport("uxtheme.dll", EntryPoint = "#136", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern void FlushMenuThemes();

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool ShowScrollBar(nint hWnd, int wBar, bool bShow);

    public static void EnableProcessDarkMode()
    {
        try
        {
            _ = SetPreferredAppMode(2); // ForceDark
            FlushMenuThemes();
        }
        catch
        {
        }
    }

    public static void SetScrollBarVisible(Control ctrl, bool vertical, bool visible)
    {
        try
        {
            if (ctrl.IsHandleCreated && !ctrl.IsDisposed)
                _ = ShowScrollBar(ctrl.Handle, vertical ? 1 : 0, visible);
        }
        catch
        {
        }
    }

    public static void EnableDarkScrollBars(Control ctrl)
    {
        void Apply()
        {
            try
            {
                if (!ctrl.IsHandleCreated)
                    return;
                _ = SetWindowTheme(ctrl.Handle, "DarkMode_Explorer", null);
                if (ctrl is ListView lv)
                {
                    nint hdr = SendMessage(lv.Handle, 0x101F, 0, 0); // LVM_GETHEADER
                    if (hdr != 0)
                    {
                        _ = SetWindowTheme(hdr, "DarkMode_Explorer", null);
                        _ = new DarkHeaderWindow(lv, hdr);
                    }
                }
            }
            catch
            {
            }
        }

        if (ctrl.IsHandleCreated)
            Apply();
        ctrl.HandleCreated += (_, _) => Apply();
    }

    public static void EnableDarkTitleBar(Form form)
    {
        try
        {
            int useDark = 1;
            _ = DwmSetWindowAttribute(form.Handle, 20, ref useDark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE

            int captionColor = ColorTranslator.ToWin32(BgMain);
            _ = DwmSetWindowAttribute(form.Handle, 35, ref captionColor, sizeof(int)); // DWMWA_CAPTION_COLOR

            int borderColor = ColorTranslator.ToWin32(Border);
            _ = DwmSetWindowAttribute(form.Handle, 34, ref borderColor, sizeof(int)); // DWMWA_BORDER_COLOR

            int textColor = ColorTranslator.ToWin32(FgText);
            _ = DwmSetWindowAttribute(form.Handle, 36, ref textColor, sizeof(int)); // DWMWA_TEXT_COLOR
        }
        catch
        {
        }
    }

    public static void StyleButton(Button btn, bool accent = false)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = accent ? FgAccent : Border;
        btn.FlatAppearance.MouseOverBackColor = accent ? BgAccentHover : BgButtonHover;
        btn.FlatAppearance.MouseDownBackColor = accent ? BgAccentPress : BgButtonPress;
        btn.BackColor = accent ? BgAccent : BgButton;
        btn.ForeColor = FgText;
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
        menu.BackColor = Color.Transparent;
        menu.ForeColor = FgText;
        menu.Renderer = new DarkMenuRenderer();
        menu.Padding = new Padding(4, 2, 0, 2);
    }

    /// <summary>
    /// Renders dark Ocean Solitude column headers on standard (non-virtual or non-custom-row) ListViews
    /// so modal dialogs match the main shell without white Windows column headers.
    /// </summary>
    public static void EnableDarkListViewHeader(ListView lv)
    {
        lv.BackColor = BgInput;
        lv.ForeColor = FgText;
        lv.BorderStyle = BorderStyle.FixedSingle;
        lv.OwnerDraw = true;
        EnableDarkScrollBars(lv);
        lv.DrawColumnHeader += DrawDarkColumnHeader;
        lv.DrawItem += (_, e) => e.DrawDefault = true;
        lv.DrawSubItem += (_, e) => e.DrawDefault = true;
    }

    public static void DrawDarkColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        using var bgBrush = new SolidBrush(BgRowAlt);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        using var bottomPen = new Pen(Border);
        e.Graphics.DrawLine(bottomPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        using var sepPen = new Pen(Color.FromArgb(24, 46, 72));
        e.Graphics.DrawLine(sepPen, e.Bounds.Right - 1, e.Bounds.Top + 5, e.Bounds.Right - 1, e.Bounds.Bottom - 6);

        var textRect = Rectangle.Inflate(e.Bounds, -8, 0);
        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        if (e.Header?.TextAlign == HorizontalAlignment.Right)
            flags |= TextFormatFlags.Right;
        else if (e.Header?.TextAlign == HorizontalAlignment.Center)
            flags |= TextFormatFlags.HorizontalCenter;
        else
            flags |= TextFormatFlags.Left;

        using var hdrFont = new Font("Segoe UI Semibold", 8.5f);
        TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", hdrFont, textRect, FgAccent, flags);
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColorTable()) { }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is MenuStrip)
            {
                // Let AtmosphericHeaderPanel gradient show through the top MenuStrip cleanly
                return;
            }
            base.OnRenderToolStripBackground(e);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? FgText : FgMuted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = FgAccent;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            using var brush = new SolidBrush(FgAccent);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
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
        public override Color MenuItemPressedGradientBegin => BgPanelAlt;
        public override Color MenuItemPressedGradientEnd => BgPanelAlt;
        public override Color MenuItemBorder => FgAccent;
        public override Color MenuBorder => Border;
        public override Color ToolStripDropDownBackground => BgPanel;
        public override Color ImageMarginGradientBegin => BgPanel;
        public override Color ImageMarginGradientMiddle => BgPanel;
        public override Color ImageMarginGradientEnd => BgPanel;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Border;
        public override Color CheckBackground => BgAccent;
        public override Color CheckSelectedBackground => BgAccentHover;
        public override Color CheckPressedBackground => BgAccentPress;
    }

    private sealed class DarkHeaderWindow : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_ERASEBKGND = 0x0014;

        [DllImport("user32.dll")]
        private static extern bool GetClientRect(nint hWnd, out RECT lpRect);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private readonly ListView _lv;

        public DarkHeaderWindow(ListView lv, nint hdrHandle)
        {
            _lv = lv;
            AssignHandle(hdrHandle);
            lv.HandleDestroyed += (_, _) =>
            {
                if (Handle != 0)
                    ReleaseHandle();
            };
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_ERASEBKGND && m.WParam != 0)
            {
                if (GetClientRect(Handle, out RECT rc))
                {
                    using var g = Graphics.FromHdc(m.WParam);
                    using var bg = new SolidBrush(BgRowAlt);
                    g.FillRectangle(bg, 0, 0, rc.Right, rc.Bottom);
                    using var pen = new Pen(Border);
                    g.DrawLine(pen, 0, rc.Bottom - 1, rc.Right, rc.Bottom - 1);
                }
                m.Result = (nint)1;
                return;
            }

            base.WndProc(ref m);

            if (m.Msg == WM_PAINT && GetClientRect(Handle, out RECT rcPaint))
            {
                int colsW = 0;
                foreach (ColumnHeader ch in _lv.Columns)
                    colsW += ch.Width;
                if (rcPaint.Right > colsW)
                {
                    using var g = Graphics.FromHwnd(Handle);
                    using var bg = new SolidBrush(BgRowAlt);
                    g.FillRectangle(bg, colsW, 0, rcPaint.Right - colsW, rcPaint.Bottom);
                    using var pen = new Pen(Border);
                    g.DrawLine(pen, colsW, rcPaint.Bottom - 1, rcPaint.Right, rcPaint.Bottom - 1);
                }
            }
        }
    }
}
