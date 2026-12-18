using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ERTextEditor.UI;

public static class DarkTheme
{
    public static readonly Font FontUi = new("Segoe UI", 9.5f);
    public static readonly Font FontUiSmall = new("Segoe UI", 8.75f);
    public static readonly Font FontUiSemibold = new("Segoe UI Semibold", 9.5f);
    public static readonly Font FontHeader = new("Segoe UI Semibold", 10.5f);
    public static readonly Font FontBrand = new("Segoe UI Semibold", 11f);
    public static readonly Font FontList = new("Segoe UI", 9.25f);
    public static readonly Font FontMono = new("Consolas", 8.75f);
    public static readonly Font FontMonoDialog = new("Consolas", 9.5f);
    public static readonly Font FontColHeader = new("Segoe UI Semibold", 8.5f);

    // Classic Dark Charcoal Token System
    public static readonly Color BgMain = Color.FromArgb(24, 26, 32);           // #181A20 Main charcoal shell
    public static readonly Color BgStatus = Color.FromArgb(18, 20, 25);         // #121419 Footer bar
    public static readonly Color BgPanel = Color.FromArgb(32, 35, 43);          // #20232B Card / panel surface
    public static readonly Color BgPanelAlt = Color.FromArgb(38, 42, 52);       // #262A34 Secondary banner surface
    public static readonly Color BgInput = Color.FromArgb(20, 22, 27);          // #14161B Inset input / list recess
    public static readonly Color BgRowAlt = Color.FromArgb(24, 26, 32);         // #181A20 Subtle zebra row / table header
    public static readonly Color BgRowSelected = Color.FromArgb(46, 50, 60);    // #2E323C Selected row neutral slate gray
    public static readonly Color BgButton = Color.FromArgb(44, 49, 60);         // #2C313C Secondary button
    public static readonly Color BgButtonHover = Color.FromArgb(56, 62, 76);    // #383E4C
    public static readonly Color BgButtonPress = Color.FromArgb(34, 38, 47);    // #22262F
    public static readonly Color BgAccent = Color.FromArgb(45, 95, 158);        // #2D5F9E Primary CTA classic blue
    public static readonly Color BgAccentHover = Color.FromArgb(57, 114, 186);  // #3972BA
    public static readonly Color BgAccentPress = Color.FromArgb(36, 78, 130);   // #244E82

    public static readonly Color FgText = Color.FromArgb(230, 233, 239);        // #E6E9EF Crisp light gray
    public static readonly Color FgMuted = Color.FromArgb(154, 163, 178);       // #9AA3B2 Muted slate
    public static readonly Color FgAccent = Color.FromArgb(110, 181, 255);      // #6EB5FF Classic sky blue accent
    public static readonly Color FgWarn = Color.FromArgb(245, 196, 81);         // #F5C451 Warning gold
    public static readonly Color FgConflict = Color.FromArgb(255, 179, 92);     // #FFB35C Conflict amber
    public static readonly Color FgError = Color.FromArgb(255, 118, 118);       // #FF7676 Crash-risk coral
    public static readonly Color FgDeleted = Color.FromArgb(196, 128, 128);     // #C48080 Soft rose
    public static readonly Color FgEdited = Color.FromArgb(126, 231, 135);      // #7EE787 Edited mint

    public static readonly Color Border = Color.FromArgb(52, 58, 72);           // #343A48 Subtle neutral border
    public static readonly Color BorderGlow = Color.FromArgb(72, 130, 204);     // #4882CC Active rim / focus blue

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(nint hwnd, string? pszSubAppName, string? pszSubIdList);

    [DllImport("uxtheme.dll", EntryPoint = "#135", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern int SetPreferredAppMode(int preferredAppMode);

    [DllImport("uxtheme.dll", EntryPoint = "#136", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern void FlushMenuThemes();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern nint SendMessage(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ShowScrollBar(nint hWnd, int wBar, [MarshalAs(UnmanagedType.Bool)] bool bShow);

    private static readonly ConditionalWeakTable<ListView, DarkHeaderWindow> HeaderWindows = new();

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
                        if (HeaderWindows.TryGetValue(lv, out var prevHdr))
                            prevHdr.Detach();
                        var win = new DarkHeaderWindow(lv, hdr);
                        HeaderWindows.AddOrUpdate(lv, win);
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
        if (form.IsHandleCreated)
            ApplyDarkTitleBar(form);
        form.HandleCreated += (_, _) => ApplyDarkTitleBar(form);
    }

    private static void ApplyDarkTitleBar(Form form)
    {
        try
        {
            if (!form.IsHandleCreated || form.IsDisposed)
                return;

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
        btn.FlatAppearance.BorderColor = accent ? BorderGlow : Border;
        btn.FlatAppearance.MouseOverBackColor = accent ? BgAccentHover : BgButtonHover;
        btn.FlatAppearance.MouseDownBackColor = accent ? BgAccentPress : BgButtonPress;
        btn.BackColor = accent ? BgAccent : BgButton;
        btn.ForeColor = accent ? Color.White : FgText;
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
    /// Renders dark charcoal column headers on standard (non-virtual or non-custom-row) ListViews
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
        using var sepPen = new Pen(Color.FromArgb(44, 49, 62));
        e.Graphics.DrawLine(sepPen, e.Bounds.Right - 1, e.Bounds.Top + 5, e.Bounds.Right - 1, e.Bounds.Bottom - 6);

        var textRect = Rectangle.Inflate(e.Bounds, -8, 0);
        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        if (e.Header?.TextAlign == HorizontalAlignment.Right)
            flags |= TextFormatFlags.Right;
        else if (e.Header?.TextAlign == HorizontalAlignment.Center)
            flags |= TextFormatFlags.HorizontalCenter;
        else
            flags |= TextFormatFlags.Left;

        TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", FontColHeader, textRect, FgMuted, flags);
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColorTable()) { }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is MenuStrip)
            {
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
            e.ArrowColor = FgMuted;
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
        public override Color MenuItemBorder => BorderGlow;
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
        private const int WM_NCDESTROY = 0x0082;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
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
        private readonly EventHandler _destroyedHandler;

        public DarkHeaderWindow(ListView lv, nint hdrHandle)
        {
            _lv = lv;
            _destroyedHandler = (_, _) => Detach();
            lv.HandleDestroyed += _destroyedHandler;
            AssignHandle(hdrHandle);
        }

        public void Detach()
        {
            _lv.HandleDestroyed -= _destroyedHandler;
            if (Handle != 0)
                ReleaseHandle();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCDESTROY)
            {
                base.WndProc(ref m);
                Detach();
                return;
            }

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
