using ERTextEditor.Core;

namespace ERTextEditor.UI;

public sealed class RegulationInspectorDialog : Form
{
    private readonly List<UnnamedParamCandidate> _allCandidates;
    private readonly string _sourceLabel;
    private readonly bool _hasVanillaComparison;
    private readonly string _uiLang;

    private readonly ComboBox _catCombo = new();
    private readonly TextBox _searchBox = new();
    private readonly CheckBox _onlyModChk = new();
    private readonly ListView _listView = new();
    private readonly Label _statusLbl = new();
    private readonly Button _addBtn = new();

    private List<UnnamedParamCandidate> _filtered = new();
    private readonly List<string> _categories = new();

    public UnnamedParamCandidate? SelectedToAdd { get; private set; }

    public RegulationInspectorDialog(
        List<UnnamedParamCandidate> candidates,
        string sourceLabel,
        bool hasVanillaComparison,
        string uiLang)
    {
        _allCandidates = candidates;
        _sourceLabel = sourceLabel;
        _hasVanillaComparison = hasVanillaComparison;
        _uiLang = uiLang;

        Text = $"{UiStrings.T(uiLang, "RegInspectorTitle")} — {sourceLabel}";
        Width = 960;
        Height = 620;
        MinimumSize = new Size(760, 460);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = DarkTheme.BgPanel;
        ForeColor = DarkTheme.FgText;
        Font = new Font("Segoe UI", 9.5f);
        DarkTheme.EnableDarkTitleBar(this);

        BuildLayout();
        ApplyFilter();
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
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 10),
        };

        var catLbl = new Label { Text = UiStrings.T(_uiLang, "CategoryLbl"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 6, 0) };
        _catCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _catCombo.Width = 220;
        _catCombo.Margin = new Padding(0, 2, 12, 0);
        DarkTheme.StyleCombo(_catCombo);
        _catCombo.Items.Add(UiStrings.T(_uiLang, "AllCategories"));
        foreach (string fmg in _allCandidates.Select(c => c.FmgName).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(TextMetadata.GetFmgOrder))
        {
            _categories.Add(fmg);
            _catCombo.Items.Add(TextMetadata.GetFmgLabel(fmg, _uiLang));
        }
        _catCombo.SelectedIndex = 0;
        _catCombo.SelectedIndexChanged += (_, _) => ApplyFilter();

        var srchLbl = new Label { Text = UiStrings.T(_uiLang, "Search"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 6, 0) };
        _searchBox.Width = 230;
        _searchBox.Margin = new Padding(0, 2, 12, 0);
        DarkTheme.StyleTextBox(_searchBox);
        _searchBox.TextChanged += (_, _) => ApplyFilter();

        bool anyModOnly = _allCandidates.Any(c => c.IsModOnly);
        _onlyModChk.Text = UiStrings.T(_uiLang, "RegOnlyModChk");
        _onlyModChk.AutoSize = true;
        _onlyModChk.UseMnemonic = false;
        _onlyModChk.Margin = new Padding(0, 5, 0, 0);
        _onlyModChk.Visible = _hasVanillaComparison;
        _onlyModChk.Checked = _hasVanillaComparison && anyModOnly;
        _onlyModChk.CheckedChanged += (_, _) => ApplyFilter();

        topBar.Controls.Add(catLbl);
        topBar.Controls.Add(_catCombo);
        topBar.Controls.Add(srchLbl);
        topBar.Controls.Add(_searchBox);
        topBar.Controls.Add(_onlyModChk);

        _listView.Dock = DockStyle.Fill;
        _listView.View = View.Details;
        _listView.FullRowSelect = true;
        _listView.MultiSelect = false;
        _listView.BackColor = DarkTheme.BgInput;
        _listView.ForeColor = DarkTheme.FgText;
        _listView.BorderStyle = BorderStyle.FixedSingle;
        DarkTheme.EnableDarkListViewHeader(_listView);
        _listView.Columns.Add(UiStrings.T(_uiLang, "ColCategory"), 190);
        _listView.Columns.Add(UiStrings.T(_uiLang, "ColId"), 105, HorizontalAlignment.Right);
        _listView.Columns.Add(UiStrings.T(_uiLang, "SourceLabel"), 85);
        _listView.Columns.Add(UiStrings.T(_uiLang, "RegColHint"), 510);
        _listView.SelectedIndexChanged += (_, _) => _addBtn.Enabled = _listView.SelectedIndices.Count > 0;
        _listView.DoubleClick += (_, _) => AcceptSelected();

        var bottomBar = new Panel
        {
            Dock = DockStyle.Fill,
            Height = 38,
            Margin = new Padding(0, 10, 0, 0),
        };

        _statusLbl.AutoSize = true;
        _statusLbl.ForeColor = DarkTheme.FgMuted;
        _statusLbl.Location = new Point(0, 9);

        var btnFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
        };

        var closeBtn = new Button { Text = UiStrings.T(_uiLang, "CloseBtn"), UseMnemonic = false, AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        DarkTheme.StyleButton(closeBtn);
        closeBtn.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        _addBtn.Text = UiStrings.T(_uiLang, "RegAddSelectedBtn");
        _addBtn.UseMnemonic = false;
        _addBtn.AutoSize = true;
        _addBtn.Padding = new Padding(10, 4, 10, 4);
        _addBtn.Enabled = false;
        DarkTheme.StyleButton(_addBtn, accent: true);
        _addBtn.Click += (_, _) => AcceptSelected();

        btnFlow.Controls.Add(closeBtn);
        btnFlow.Controls.Add(_addBtn);
        bottomBar.Controls.Add(_statusLbl);
        bottomBar.Controls.Add(btnFlow);

        root.Controls.Add(topBar, 0, 0);
        root.Controls.Add(_listView, 0, 1);
        root.Controls.Add(bottomBar, 0, 2);
        Controls.Add(root);

        CancelButton = closeBtn;
    }

    private void ApplyFilter()
    {
        string? targetFmg = _catCombo.SelectedIndex > 0 && _catCombo.SelectedIndex - 1 < _categories.Count
            ? _categories[_catCombo.SelectedIndex - 1]
            : null;
        string q = _searchBox.Text.Trim();
        bool onlyMod = _onlyModChk.Visible && _onlyModChk.Checked;

        _filtered = _allCandidates.Where(c =>
        {
            if (targetFmg is not null && !string.Equals(c.FmgName, targetFmg, StringComparison.OrdinalIgnoreCase))
                return false;
            if (onlyMod && !c.IsModOnly)
                return false;
            if (q.Length > 0)
            {
                bool hit = c.Tid.ToString().Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           c.HintSummary.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           c.DevRowName.Contains(q, StringComparison.OrdinalIgnoreCase);
                if (!hit) return false;
            }
            return true;
        }).ToList();

        _listView.BeginUpdate();
        _listView.Items.Clear();
        foreach (var c in _filtered.Take(2000))
        {
            var li = new ListViewItem(TextMetadata.GetFmgLabel(c.FmgName, _uiLang));
            li.SubItems.Add(c.Tid.ToString());
            li.SubItems.Add(c.IsModOnly ? "Mod" : "Vanilla");
            li.SubItems.Add(c.HintSummary);
            if (c.IsModOnly)
                li.ForeColor = DarkTheme.FgAccent;
            _listView.Items.Add(li);
        }
        _listView.EndUpdate();

        _addBtn.Enabled = false;
        _statusLbl.Text = string.Format(UiStrings.T(_uiLang, "RegFoundStatus"), _filtered.Count, _sourceLabel);
    }

    private void AcceptSelected()
    {
        if (_listView.SelectedIndices.Count == 0)
            return;
        int idx = _listView.SelectedIndices[0];
        if (idx < 0 || idx >= _filtered.Count)
            return;
        SelectedToAdd = _filtered[idx];
        DialogResult = DialogResult.OK;
        Close();
    }
}
