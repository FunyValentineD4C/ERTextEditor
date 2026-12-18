using ERTextEditor.Core;

namespace ERTextEditor.UI;

public sealed record DiffEntryItem(
    string ChangeType,
    string Archive,
    string FmgName,
    string IdKey,
    string OriginalText,
    string EditedText,
    bool IsDeleted);

public sealed class DiffReviewDialog : Form
{
    private readonly string _uiLang;
    private readonly Func<List<DiffEntryItem>> _itemsProvider;
    private readonly Action<DiffEntryItem> _onRevert;
    private readonly ListView _list = new();
    private readonly RichTextBox _diffBox = new();
    private List<DiffEntryItem> _items = new();

    public DiffEntryItem? JumpTarget { get; private set; }

    public DiffReviewDialog(
        Func<List<DiffEntryItem>> itemsProvider,
        Action<DiffEntryItem> onRevert,
        string uiLang)
    {
        _itemsProvider = itemsProvider;
        _onRevert = onRevert;
        _uiLang = uiLang;

        Text = UiStrings.T(uiLang, "DiffTitle");
        Width = 960;
        Height = 620;
        MinimumSize = new Size(760, 460);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = DarkTheme.BgPanel;
        ForeColor = DarkTheme.FgText;
        Font = new Font("Segoe UI", 9.5f);
        DarkTheme.EnableDarkTitleBar(this);

        BuildLayout();
        RefreshItems();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 1,
            RowCount = 3,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = false;
        _list.BackColor = DarkTheme.BgInput;
        _list.ForeColor = DarkTheme.FgText;
        _list.BorderStyle = BorderStyle.FixedSingle;
        DarkTheme.EnableDarkListViewHeader(_list);
        _list.Columns.Add(UiStrings.T(_uiLang, "DiffColType"), 90);
        _list.Columns.Add(UiStrings.T(_uiLang, "ColCategory"), 200);
        _list.Columns.Add(UiStrings.T(_uiLang, "ColId"), 120, HorizontalAlignment.Right);
        _list.Columns.Add(UiStrings.T(_uiLang, "DiffColBefore"), 240);
        _list.Columns.Add(UiStrings.T(_uiLang, "DiffColAfter"), 240);
        _list.SelectedIndexChanged += (_, _) => ShowSelectedDiff();
        _list.DoubleClick += (_, _) => GoToSelected();

        _diffBox.Dock = DockStyle.Fill;
        _diffBox.ReadOnly = true;
        _diffBox.BackColor = DarkTheme.BgInput;
        _diffBox.ForeColor = DarkTheme.FgText;
        _diffBox.BorderStyle = BorderStyle.FixedSingle;
        _diffBox.Font = new Font("Consolas", 9.5f);
        _diffBox.Margin = new Padding(0, 8, 0, 0);

        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0, 10, 0, 0),
        };

        var closeBtn = new Button { Text = UiStrings.T(_uiLang, "CloseBtn"), UseMnemonic = false, AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        DarkTheme.StyleButton(closeBtn);
        closeBtn.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        var goBtn = new Button { Text = UiStrings.T(_uiLang, "GoToEntryBtn"), UseMnemonic = false, AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        DarkTheme.StyleButton(goBtn, accent: true);
        goBtn.Click += (_, _) => GoToSelected();

        var revertBtn = new Button { Text = UiStrings.T(_uiLang, "RevertSelectedBtn"), UseMnemonic = false, AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        DarkTheme.StyleButton(revertBtn);
        revertBtn.Click += (_, _) =>
        {
            if (_list.SelectedIndices.Count == 0) return;
            int idx = _list.SelectedIndices[0];
            if (idx < 0 || idx >= _items.Count) return;
            _onRevert(_items[idx]);
            RefreshItems();
        };

        btnPanel.Controls.Add(closeBtn);
        btnPanel.Controls.Add(goBtn);
        btnPanel.Controls.Add(revertBtn);

        root.Controls.Add(_list, 0, 0);
        root.Controls.Add(_diffBox, 0, 1);
        root.Controls.Add(btnPanel, 0, 2);
        Controls.Add(root);

        CancelButton = closeBtn;
    }

    private void RefreshItems()
    {
        _items = _itemsProvider();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var d in _items)
        {
            var li = new ListViewItem(d.ChangeType);
            li.SubItems.Add(TextMetadata.GetFmgLabel(d.FmgName, _uiLang));
            li.SubItems.Add(d.IdKey);
            li.SubItems.Add(d.OriginalText.Replace("\n", " ↵ "));
            li.SubItems.Add(d.IsDeleted ? "[DELETED]" : d.EditedText.Replace("\n", " ↵ "));
            li.ForeColor = d.IsDeleted ? DarkTheme.FgDeleted : DarkTheme.FgEdited;
            _list.Items.Add(li);
        }
        _list.EndUpdate();

        if (_list.Items.Count > 0)
            _list.Items[0].Selected = true;
        else
            _diffBox.Clear();
    }

    private void ShowSelectedDiff()
    {
        _diffBox.Clear();
        if (_list.SelectedIndices.Count == 0)
            return;
        int idx = _list.SelectedIndices[0];
        if (idx < 0 || idx >= _items.Count)
            return;

        DiffEntryItem d = _items[idx];
        string[] origLines = d.OriginalText.Replace("\r\n", "\n").Split('\n');
        string[] newLines = (d.IsDeleted ? "" : d.EditedText).Replace("\r\n", "\n").Split('\n');

        foreach (string line in origLines)
        {
            if (d.OriginalText.Length == 0 && !d.IsDeleted) continue;
            AppendColoredLine($"- {line}", DarkTheme.FgError);
        }
        if (d.IsDeleted)
        {
            AppendColoredLine("+ [ENTRY DELETED]", DarkTheme.FgDeleted);
        }
        else
        {
            foreach (string line in newLines)
                AppendColoredLine($"+ {line}", DarkTheme.FgEdited);
        }
    }

    private void AppendColoredLine(string text, Color color)
    {
        _diffBox.SelectionStart = _diffBox.TextLength;
        _diffBox.SelectionLength = 0;
        _diffBox.SelectionColor = color;
        _diffBox.AppendText(text + Environment.NewLine);
        _diffBox.SelectionColor = _diffBox.ForeColor;
    }

    private void GoToSelected()
    {
        if (_list.SelectedIndices.Count == 0)
            return;
        int idx = _list.SelectedIndices[0];
        if (idx < 0 || idx >= _items.Count)
            return;
        JumpTarget = _items[idx];
        DialogResult = DialogResult.OK;
        Close();
    }
}
