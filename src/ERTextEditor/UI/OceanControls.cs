using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ERTextEditor.UI;

internal static class OceanDraw
{
    public static GraphicsPath CreateRoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Max(1f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height)));
        float x = r.X, y = r.Y, w = r.Width, h = r.Height;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void DrawStarlightEmblem(Graphics g, Rectangle bounds)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = bounds.X + bounds.Width / 2f;
        float cy = bounds.Y + bounds.Height / 2f;
        float rOuter = Math.Min(bounds.Width, bounds.Height) * 0.44f;
        float rInner = rOuter * 0.24f;

        // Soft prismatic glow halo behind starlight
        using var haloPath = new GraphicsPath();
        haloPath.AddEllipse(cx - rOuter * 1.15f, cy - rOuter * 1.15f, rOuter * 2.3f, rOuter * 2.3f);
        using (var pgb = new PathGradientBrush(haloPath))
        {
            pgb.CenterColor = Color.FromArgb(95, DarkTheme.FgAccent);
            pgb.SurroundColors = new[] { Color.FromArgb(0, DarkTheme.BgMain) };
            g.FillPath(pgb, haloPath);
        }

        // Crisp 4-point star flare
        var pts = new PointF[8];
        for (int i = 0; i < 8; i++)
        {
            double ang = i * Math.PI / 4.0 - Math.PI / 2.0;
            float r = (i % 2 == 0) ? rOuter : rInner;
            pts[i] = new PointF(cx + (float)(Math.Cos(ang) * r), cy + (float)(Math.Sin(ang) * r));
        }

        using var starBrush = new SolidBrush(DarkTheme.FgText);
        g.FillPolygon(starBrush, pts);
    }
}

/// <summary>
/// Deep Prussian header bar with subtle atmospheric bloom and a 2px chromatic prism horizon border.
/// </summary>
public sealed class AtmosphericHeaderPanel : Panel
{
    public AtmosphericHeaderPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = DarkTheme.BgMain;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        int w = Math.Max(1, Width);
        int h = Math.Max(1, Height);
        var rect = new Rectangle(0, 0, w, h);

        using (var baseBrush = new LinearGradientBrush(
            rect,
            Color.FromArgb(14, 34, 58),
            DarkTheme.BgMain,
            LinearGradientMode.Horizontal))
        {
            g.FillRectangle(baseBrush, rect);
        }

        // Soft upper-left cyan/ocean bloom reminiscent of the atmospheric reference
        using var bloomPath = new GraphicsPath();
        bloomPath.AddEllipse(-60, -70, 380, 210);
        using (var bloom = new PathGradientBrush(bloomPath))
        {
            bloom.CenterColor = Color.FromArgb(46, 120, 176, 190);
            bloom.SurroundColors = new[] { Color.FromArgb(0, DarkTheme.BgMain) };
            g.FillPath(bloom, bloomPath);
        }

        // Warm-to-cool chromatic prism horizon accent along the bottom edge (2px)
        if (h >= 3 && w > 8)
        {
            var lineRect = new Rectangle(0, h - 2, w, 2);
            using var prism = new LinearGradientBrush(lineRect, DarkTheme.BgMain, DarkTheme.BgMain, LinearGradientMode.Horizontal);
            prism.InterpolationColors = new ColorBlend
            {
                Positions = new[] { 0.0f, 0.14f, 0.36f, 0.50f, 0.64f, 0.84f, 1.0f },
                Colors = new[]
                {
                    Color.FromArgb(30, 58, 90),
                    DarkTheme.BgAccent,
                    DarkTheme.FgAccent,
                    DarkTheme.FgText,
                    DarkTheme.PrismWarm,
                    DarkTheme.PrismViolet,
                    Color.FromArgb(30, 58, 90),
                },
            };
            g.FillRectangle(prism, lineRect);
        }
    }
}

/// <summary>
/// Frosted Prussian card container with rounded corners, subtle top sheen, and optional focus glow.
/// </summary>
public class GlassCardPanel : Panel
{
    private bool _highlightFocused;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 10;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color FillColor { get; set; } = DarkTheme.BgPanel;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color CardBorderColor { get; set; } = DarkTheme.Border;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool HighlightFocused
    {
        get => _highlightFocused;
        set
        {
            if (_highlightFocused == value) return;
            _highlightFocused = value;
            Invalidate();
        }
    }

    public GlassCardPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        BackColor = DarkTheme.BgMain;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var mainBrush = new SolidBrush(DarkTheme.BgMain);
        g.FillRectangle(mainBrush, ClientRectangle);

        if (Width < 4 || Height < 4)
            return;

        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var cardPath = OceanDraw.CreateRoundedRect(bounds, CornerRadius);
        using (var fill = new SolidBrush(FillColor))
            g.FillPath(fill, cardPath);

        // Subtle atmospheric top sheen line inside card
        using (var sheenPen = new Pen(Color.FromArgb(40, 120, 176, 190)))
            g.DrawLine(sheenPen, CornerRadius, 1.5f, Width - CornerRadius, 1.5f);

        Color border = _highlightFocused ? DarkTheme.FgAccent : CardBorderColor;
        using var borderPen = new Pen(border, _highlightFocused ? 1.4f : 1f);
        g.DrawPath(borderPen, cardPath);
    }
}

/// <summary>
/// Inset dark input frame that wraps a borderless TextBox with comfortable inner padding and focus halo.
/// </summary>
public sealed class InsetInputHost : GlassCardPanel
{
    [DllImport("user32.dll")]
    private static extern bool ShowScrollBar(nint hWnd, int wBar, bool bShow);

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hWnd, int msg, nint wParam, nint lParam);

    private const int SB_VERT = 1;
    private const int EM_GETLINECOUNT = 0x00BA;
    private TextBox? _hosted;

    public InsetInputHost()
    {
        CornerRadius = 7;
        FillColor = DarkTheme.BgInput;
        CardBorderColor = DarkTheme.Border;
        Padding = new Padding(10, 7, 10, 7);
    }

    public void HostTextBox(TextBox tb, Padding? innerPadding = null)
    {
        _hosted = tb;
        tb.BorderStyle = BorderStyle.None;
        tb.BackColor = DarkTheme.BgInput;
        tb.ForeColor = DarkTheme.FgText;
        tb.Dock = DockStyle.Fill;
        if (innerPadding is not null)
            Padding = innerPadding.Value;

        DarkTheme.EnableDarkScrollBars(tb);
        if (tb.Multiline)
        {
            void UpdateVerticalScrollBar()
            {
                if (!tb.IsHandleCreated || tb.IsDisposed || !tb.Multiline)
                    return;
                try
                {
                    int lineCount = (int)SendMessage(tb.Handle, EM_GETLINECOUNT, 0, 0);
                    int visibleLines = Math.Max(1, tb.ClientSize.Height / Math.Max(1, tb.Font.Height));
                    ShowScrollBar(tb.Handle, SB_VERT, lineCount > visibleLines);
                }
                catch
                {
                }
            }

            tb.TextChanged += (_, _) =>
            {
                UpdateVerticalScrollBar();
                if (tb.IsHandleCreated && !tb.IsDisposed)
                    tb.BeginInvoke(UpdateVerticalScrollBar);
            };
            tb.SizeChanged += (_, _) => UpdateVerticalScrollBar();
            tb.HandleCreated += (_, _) => UpdateVerticalScrollBar();
        }

        tb.GotFocus += (_, _) => HighlightFocused = true;
        tb.LostFocus += (_, _) => HighlightFocused = false;
        Controls.Add(tb);
    }

    public override Size GetPreferredSize(Size proposedSize) => new(48, 36);

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _hosted?.Focus();
    }
}

/// <summary>
/// Native DropDownList ComboBox with dark Ocean Solitude owner-drawn items, dark border, and dark chevron button.
/// </summary>
public sealed class OceanComboBox : ComboBox
{
    private const int WM_PAINT = 0x000F;
    private const int ButtonWidth = 22;
    private bool _hovered;

    public OceanComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 20;
        BackColor = DarkTheme.BgInput;
        ForeColor = DarkTheme.FgText;
        Cursor = Cursors.Hand;
        DarkTheme.EnableDarkScrollBars(this);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnDropDown(EventArgs e) { Invalidate(); base.OnDropDown(e); }
    protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count)
        {
            using var clr = new SolidBrush(DarkTheme.BgInput);
            e.Graphics.FillRectangle(clr, e.Bounds);
            return;
        }

        bool isEditBox = (e.State & DrawItemState.ComboBoxEdit) != 0;
        bool isSelected = !isEditBox && (e.State & DrawItemState.Selected) != 0;
        Color bg = isSelected ? DarkTheme.BgRowSelected : DarkTheme.BgInput;
        using (var bgBrush = new SolidBrush(bg))
            e.Graphics.FillRectangle(bgBrush, e.Bounds);

        string txt = GetItemText(Items[e.Index]) ?? "";
        var textBounds = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, Math.Max(1, e.Bounds.Width - 6), e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            txt,
            Font,
            textBounds,
            DarkTheme.FgText,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != WM_PAINT || Width < 10 || Height < 10 || !IsHandleCreated)
            return;

        using var g = Graphics.FromHwnd(Handle);
        // Repaint dark inner rim so Win32 flat white borders are hidden without touching text
        using (var rimBrush = new SolidBrush(DarkTheme.BgInput))
        {
            g.FillRectangle(rimBrush, 1, 1, Math.Max(1, Width - ButtonWidth - 2), 2);
            g.FillRectangle(rimBrush, 1, Height - 3, Math.Max(1, Width - ButtonWidth - 2), 2);
            g.FillRectangle(rimBrush, 1, 1, 2, Height - 2);
        }

        var btnRect = new Rectangle(Width - ButtonWidth - 1, 1, ButtonWidth, Height - 2);
        Color btnBg = (DroppedDown || _hovered) ? DarkTheme.BgButtonHover : DarkTheme.BgButton;
        using (var btnBrush = new SolidBrush(btnBg))
            g.FillRectangle(btnBrush, btnRect);
        using (var sepPen = new Pen(DarkTheme.Border))
            g.DrawLine(sepPen, btnRect.Left, 1, btnRect.Left, Height - 2);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cx = btnRect.Left + btnRect.Width / 2f;
        float cy = btnRect.Top + btnRect.Height / 2f + 0.5f;
        using (var chevPen = new Pen(DarkTheme.FgAccent, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLines(chevPen, new[]
            {
                new PointF(cx - 4f, cy - 2f),
                new PointF(cx, cy + 2.2f),
                new PointF(cx + 4f, cy - 2f),
            });
        }

        Color borderCol = (Focused || DroppedDown || _hovered) ? DarkTheme.FgAccent : DarkTheme.Border;
        using var borderPen = new Pen(borderCol, 1f);
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
    }
}

public enum PillVariant
{
    Primary,
    Secondary,
    Ghost,
    TabChip,
}

/// <summary>
/// Native-compatible owner-drawn rounded button with consistent Ocean Solitude states and focus ring.
/// </summary>
public sealed class PillButton : Button
{
    private bool _hovered;
    private bool _pressed;
    private PillVariant _variant = PillVariant.Secondary;
    private bool _selectedChip;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PillVariant Variant
    {
        get => _variant;
        set { _variant = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsSelectedChip
    {
        get => _selectedChip;
        set { _selectedChip = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius { get; set; } = 7;

    public PillButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        UseMnemonic = false;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = DarkTheme.BgPanel;
        ForeColor = DarkTheme.FgText;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Size textSz = TextRenderer.MeasureText(Text, Font, new Size(600, 32), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        int w = Math.Max(MinimumSize.Width, textSz.Width + Padding.Horizontal + 8);
        int h = Math.Max(MinimumSize.Height, textSz.Height + Padding.Vertical + 8);
        return new Size(w, h);
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs mevent) { if (mevent.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(mevent); }
    protected override void OnMouseUp(MouseEventArgs mevent) { _pressed = false; Invalidate(); base.OnMouseUp(mevent); }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Color parentBg = Parent?.BackColor ?? DarkTheme.BgPanel;
        if (parentBg.A < 255)
            parentBg = DarkTheme.BgMain;
        using (var clr = new SolidBrush(parentBg))
            g.FillRectangle(clr, ClientRectangle);

        var rect = new RectangleF(1f, 1f, Math.Max(4, Width - 2.5f), Math.Max(4, Height - 2.5f));
        Color bg;
        Color border;
        Color fg = Enabled ? DarkTheme.FgText : DarkTheme.FgMuted;

        switch (_variant)
        {
            case PillVariant.Primary:
                bg = !Enabled ? DarkTheme.BgButton : _pressed ? DarkTheme.BgAccentPress : _hovered ? DarkTheme.BgAccentHover : DarkTheme.BgAccent;
                border = Enabled ? DarkTheme.FgAccent : DarkTheme.Border;
                break;

            case PillVariant.TabChip:
                if (_selectedChip)
                {
                    bg = _hovered ? DarkTheme.BgAccentHover : DarkTheme.BgAccent;
                    border = DarkTheme.FgAccent;
                }
                else
                {
                    bg = _pressed ? DarkTheme.BgButtonPress : _hovered ? DarkTheme.BgButtonHover : DarkTheme.BgRowAlt;
                    border = DarkTheme.Border;
                    fg = _hovered ? DarkTheme.FgText : DarkTheme.FgMuted;
                }
                break;

            case PillVariant.Ghost:
                bg = _pressed ? DarkTheme.BgButtonPress : _hovered ? DarkTheme.BgButton : Color.FromArgb(0, DarkTheme.BgPanel);
                border = _hovered ? DarkTheme.Border : Color.FromArgb(0, DarkTheme.Border);
                fg = Enabled ? (_hovered ? DarkTheme.FgText : DarkTheme.FgMuted) : DarkTheme.BorderGlow;
                break;

            default:
                bg = !Enabled ? DarkTheme.BgRowAlt : _pressed ? DarkTheme.BgButtonPress : _hovered ? DarkTheme.BgButtonHover : DarkTheme.BgButton;
                border = _hovered && Enabled ? DarkTheme.BorderGlow : DarkTheme.Border;
                break;
        }

        using var path = OceanDraw.CreateRoundedRect(rect, CornerRadius);
        if (bg.A > 0)
        {
            using var b = new SolidBrush(bg);
            g.FillPath(b, path);
        }
        if (border.A > 0)
        {
            using var p = new Pen(border, 1f);
            g.DrawPath(p, path);
        }

        if (Focused && ShowFocusCues)
        {
            var focusRect = RectangleF.Inflate(rect, -1.5f, -1.5f);
            using var fp = OceanDraw.CreateRoundedRect(focusRect, Math.Max(2, CornerRadius - 1));
            using var focusPen = new Pen(DarkTheme.FgAccent, 1f) { DashStyle = DashStyle.Dot };
            g.DrawPath(focusPen, fp);
        }

        TextRenderer.DrawText(
            g,
            Text,
            Font,
            Rectangle.Round(rect),
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Capsule toggle chip inheriting CheckBox for 100% native accessibility and Win32 BM_CLICK compatibility.
/// </summary>
public sealed class PillToggleChip : CheckBox
{
    private bool _hovered;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color ActiveAccent { get; set; } = DarkTheme.FgAccent;

    public PillToggleChip()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        UseMnemonic = false;
        AutoSize = false;
        Cursor = Cursors.Hand;
        Height = 25;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Size textSz = TextRenderer.MeasureText(Text, Font, new Size(600, 24), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        return new Size(textSz.Width + 28, 25);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Width = GetPreferredSize(Size.Empty).Width;
    }

    protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Color parentBg = Parent?.BackColor ?? DarkTheme.BgPanel;
        if (parentBg.A < 255) parentBg = DarkTheme.BgPanel;
        using (var clr = new SolidBrush(parentBg))
            g.FillRectangle(clr, ClientRectangle);

        var rect = new RectangleF(0.5f, 0.5f, Math.Max(4, Width - 1.5f), Math.Max(4, Height - 1.5f));
        Color bg = Checked
            ? Color.FromArgb(42, ActiveAccent.R, ActiveAccent.G, ActiveAccent.B)
            : (_hovered ? DarkTheme.BgButton : DarkTheme.BgInput);
        Color border = Checked
            ? ActiveAccent
            : (_hovered ? DarkTheme.BorderGlow : DarkTheme.Border);
        Color fg = Checked ? DarkTheme.FgText : (_hovered ? DarkTheme.FgText : DarkTheme.FgMuted);

        using var pill = OceanDraw.CreateRoundedRect(rect, 11.5f);
        using (var b = new SolidBrush(bg))
            g.FillPath(b, pill);
        using (var p = new Pen(border, 1f))
            g.DrawPath(p, pill);

        // Vector status dot (solid when active, subtle ring when off)
        var dotRect = new RectangleF(8f, (Height - 7f) / 2f, 7f, 7f);
        if (Checked)
        {
            using var dotBrush = new SolidBrush(ActiveAccent);
            g.FillEllipse(dotBrush, dotRect);
        }
        else
        {
            using var ringPen = new Pen(DarkTheme.FgMuted, 1.2f);
            g.DrawEllipse(ringPen, dotRect);
        }

        if (Focused && ShowFocusCues)
        {
            using var focusPen = new Pen(ActiveAccent, 1f) { DashStyle = DashStyle.Dot };
            var fr = RectangleF.Inflate(rect, -1.5f, -1.5f);
            using var fp = OceanDraw.CreateRoundedRect(fr, 10f);
            g.DrawPath(focusPen, fp);
        }

        var textBounds = new Rectangle(19, 0, Math.Max(1, Width - 25), Height);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textBounds,
            fg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Slim tinted banner with a 3px left semantic bar for param hints, merge conflicts, and crash warnings.
/// </summary>
public sealed class AccentBannerPanel : Panel
{
    private readonly Label _label = new();
    private Color _accentColor = DarkTheme.FgAccent;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BannerText
    {
        get => _label.Text;
        set
        {
            _label.Text = value;
            Invalidate();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color AccentColor
    {
        get => _accentColor;
        set
        {
            _accentColor = value;
            _label.ForeColor = value;
            Invalidate();
        }
    }

    public AccentBannerPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        DoubleBuffered = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12, 5, 10, 5);
        BackColor = DarkTheme.BgMain;

        _label.AutoSize = true;
        _label.UseMnemonic = false;
        _label.Dock = DockStyle.Fill;
        _label.BackColor = Color.Transparent;
        _label.ForeColor = _accentColor;
        _label.MaximumSize = new Size(560, 0);
        Controls.Add(_label);
    }

    public void SetMaxTextWidth(int maxWidth)
    {
        _label.MaximumSize = new Size(Math.Max(200, maxWidth), 0);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var clr = new SolidBrush(DarkTheme.BgMain))
            g.FillRectangle(clr, ClientRectangle);

        if (Width < 6 || Height < 6)
            return;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = OceanDraw.CreateRoundedRect(rect, 6);
        using (var fill = new SolidBrush(Color.FromArgb(26, _accentColor.R, _accentColor.G, _accentColor.B)))
            g.FillPath(fill, path);
        using (var borderPen = new Pen(Color.FromArgb(75, _accentColor.R, _accentColor.G, _accentColor.B), 1f))
            g.DrawPath(borderPen, path);

        // 3px vertical semantic accent bar on left
        using var barPath = OceanDraw.CreateRoundedRect(new RectangleF(1f, 3f, 3.5f, Math.Max(4, Height - 6f)), 1.5f);
        using var barBrush = new SolidBrush(_accentColor);
        g.FillPath(barBrush, barPath);
    }
}
