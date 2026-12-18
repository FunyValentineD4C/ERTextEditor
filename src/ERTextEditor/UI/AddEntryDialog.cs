using ERTextEditor.Core;

namespace ERTextEditor.UI;

public sealed class AddEntryDialog : Form
{
    public sealed record CategoryOption(string Archive, string FmgName, string Display);

    private readonly string _uiLang;
    private readonly IReadOnlyList<CategoryOption> _categories;
    private readonly Func<string, string, string, bool> _existsChecker;
    private readonly ComboBox _catCombo = new();
    private readonly TextBox _idBox = new();
    private readonly TextBox _textBox = new();
    private readonly Label _errLbl = new();

    public string SelectedArchive { get; private set; } = "item";
    public string SelectedFmgName { get; private set; } = "";
    public string SelectedIdKey { get; private set; } = "";
    public string InitialText { get; private set; } = "";

    public AddEntryDialog(
        IReadOnlyList<CategoryOption> categories,
        string? defaultArchive,
        string? defaultFmgName,
        string defaultIdKey,
        string defaultText,
        Func<string, string, string, bool> existsChecker,
        string uiLang)
    {
        _categories = categories;
        _existsChecker = existsChecker;
        _uiLang = uiLang;

        Text = UiStrings.T(uiLang, "AddEntryTitle");
        Width = 640;
        Height = 400;
        MinimumSize = new Size(520, 340);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = DarkTheme.BgPanel;
        ForeColor = DarkTheme.FgText;
        Font = new Font("Segoe UI", 9.5f);
        DarkTheme.EnableDarkTitleBar(this);

        BuildLayout(defaultArchive, defaultFmgName, defaultIdKey, defaultText);
    }

    private void BuildLayout(string? defaultArchive, string? defaultFmgName, string defaultIdKey, string defaultText)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 2,
            RowCount = 5,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var catLbl = new Label { Text = UiStrings.T(_uiLang, "CategoryLbl"), UseMnemonic = false, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 10, 6) };
        _catCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _catCombo.Dock = DockStyle.Fill;
        _catCombo.Margin = new Padding(0, 4, 0, 4);
        DarkTheme.StyleCombo(_catCombo);
        int selectedIdx = 0;
        for (int i = 0; i < _categories.Count; i++)
        {
            _catCombo.Items.Add(_categories[i].Display);
            if (defaultArchive is not null && defaultFmgName is not null &&
                string.Equals(_categories[i].Archive, defaultArchive, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_categories[i].FmgName, defaultFmgName, StringComparison.OrdinalIgnoreCase))
            {
                selectedIdx = i;
            }
        }
        if (_catCombo.Items.Count > 0)
            _catCombo.SelectedIndex = selectedIdx;

        var idLbl = new Label { Text = UiStrings.T(_uiLang, "IdKeyLbl"), UseMnemonic = false, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 10, 6) };
        _idBox.Dock = DockStyle.Fill;
        _idBox.Margin = new Padding(0, 4, 0, 4);
        _idBox.Text = defaultIdKey;
        DarkTheme.StyleTextBox(_idBox);

        var txtLbl = new Label { Text = UiStrings.T(_uiLang, "InitialTextLbl"), UseMnemonic = false, AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left, Margin = new Padding(0, 6, 10, 6) };
        _textBox.Dock = DockStyle.Fill;
        _textBox.Multiline = true;
        _textBox.AcceptsReturn = true;
        _textBox.ScrollBars = ScrollBars.Vertical;
        _textBox.Margin = new Padding(0, 4, 0, 4);
        _textBox.Text = defaultText.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        DarkTheme.StyleTextBox(_textBox);

        _errLbl.AutoSize = true;
        _errLbl.UseMnemonic = false;
        _errLbl.ForeColor = DarkTheme.FgError;
        _errLbl.Margin = new Padding(0, 4, 0, 4);

        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0, 8, 0, 0),
        };

        var addBtn = new Button { Text = UiStrings.T(_uiLang, "AddEntryBtn"), UseMnemonic = false, AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
        DarkTheme.StyleButton(addBtn, accent: true);
        addBtn.Click += OnAddClicked;

        var cancelBtn = new Button { Text = UiStrings.T(_uiLang, "Cancel"), UseMnemonic = false, AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
        DarkTheme.StyleButton(cancelBtn);
        cancelBtn.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        btnPanel.Controls.Add(cancelBtn);
        btnPanel.Controls.Add(addBtn);

        root.Controls.Add(catLbl, 0, 0);
        root.Controls.Add(_catCombo, 1, 0);
        root.Controls.Add(idLbl, 0, 1);
        root.Controls.Add(_idBox, 1, 1);
        root.Controls.Add(txtLbl, 0, 2);
        root.Controls.Add(_textBox, 1, 2);
        root.Controls.Add(_errLbl, 1, 3);
        root.Controls.Add(btnPanel, 0, 4);
        root.SetColumnSpan(btnPanel, 2);
        Controls.Add(root);

        CancelButton = cancelBtn;
    }

    private void OnAddClicked(object? sender, EventArgs e)
    {
        if (_catCombo.SelectedIndex < 0 || _catCombo.SelectedIndex >= _categories.Count)
            return;

        CategoryOption cat = _categories[_catCombo.SelectedIndex];
        string idRaw = _idBox.Text.Trim();
        bool validId = cat.Archive == SeamlessCoopLocale.ArchiveKey
            ? !string.IsNullOrWhiteSpace(idRaw)
            : (int.TryParse(idRaw, out int tid) && tid >= 0);

        if (!validId)
        {
            _errLbl.Text = UiStrings.T(_uiLang, "InvalidIdError");
            return;
        }

        string normId = cat.Archive == SeamlessCoopLocale.ArchiveKey ? idRaw : int.Parse(idRaw).ToString();
        if (_existsChecker(cat.Archive, cat.FmgName, normId))
        {
            _errLbl.Text = UiStrings.T(_uiLang, "DuplicateIdError");
            return;
        }

        SelectedArchive = cat.Archive;
        SelectedFmgName = cat.FmgName;
        SelectedIdKey = normId;
        InitialText = _textBox.Text.Replace("\r\n", "\n");
        DialogResult = DialogResult.OK;
        Close();
    }
}
