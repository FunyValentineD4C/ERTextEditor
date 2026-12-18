using ERTextEditor.Core;

namespace ERTextEditor.UI;

public sealed class CreateProfileDialog : Form
{
    private readonly TextBox _nameBox = new();
    private readonly CheckBox _cloneChk = new();
    private readonly Label _errLbl = new();
    private readonly Func<string, string?> _validator;

    public string ProfileName => _nameBox.Text.Trim();
    public bool CloneCurrent => _cloneChk.Visible && _cloneChk.Checked;

    public CreateProfileDialog(
        string title,
        string initialName,
        string? cloneSourceName,
        Func<string, string?> validator,
        string uiLang)
    {
        _validator = validator;

        Text = title;
        Width = 440;
        Height = cloneSourceName is null ? 185 : 220;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = DarkTheme.BgPanel;
        ForeColor = DarkTheme.FgText;
        Font = DarkTheme.FontUi;
        DarkTheme.EnableDarkTitleBar(this);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16),
            ColumnCount = 1,
            RowCount = 5,
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lbl = new Label
        {
            Text = UiStrings.T(uiLang, "ProfileNameLbl"),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6),
        };

        _nameBox.Dock = DockStyle.Fill;
        _nameBox.Text = initialName;
        DarkTheme.StyleTextBox(_nameBox);

        _cloneChk.AutoSize = true;
        _cloneChk.UseMnemonic = false;
        _cloneChk.Margin = new Padding(0, 10, 0, 0);
        if (cloneSourceName is not null)
        {
            _cloneChk.Text = string.Format(UiStrings.T(uiLang, "ProfileCloneChk"), cloneSourceName);
            _cloneChk.Visible = true;
        }
        else
        {
            _cloneChk.Visible = false;
        }

        _errLbl.AutoSize = true;
        _errLbl.ForeColor = DarkTheme.FgError;
        _errLbl.Margin = new Padding(0, 8, 0, 0);
        _errLbl.Text = "";

        var btns = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0, 12, 0, 0),
        };

        var cancelBtn = new Button { Text = UiStrings.T(uiLang, "Cancel"), UseMnemonic = false, AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
        DarkTheme.StyleButton(cancelBtn);
        cancelBtn.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        var okBtn = new Button { Text = "OK", UseMnemonic = false, AutoSize = true, Padding = new Padding(14, 4, 14, 4) };
        DarkTheme.StyleButton(okBtn, accent: true);
        void AdjustDialogHeight()
        {
            int prefH = root.GetPreferredSize(new Size(ClientSize.Width, 0)).Height;
            if (prefH > ClientSize.Height)
                ClientSize = new Size(ClientSize.Width, prefH + 4);
        }

        okBtn.Click += (_, _) =>
        {
            string? err = _validator(_nameBox.Text.Trim());
            if (!string.IsNullOrEmpty(err))
            {
                _errLbl.Text = err;
                AdjustDialogHeight();
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };

        btns.Controls.Add(cancelBtn);
        btns.Controls.Add(okBtn);

        root.Controls.Add(lbl, 0, 0);
        root.Controls.Add(_nameBox, 0, 1);
        root.Controls.Add(_cloneChk, 0, 2);
        root.Controls.Add(_errLbl, 0, 3);
        root.Controls.Add(btns, 0, 4);
        Controls.Add(root);

        AcceptButton = okBtn;
        CancelButton = cancelBtn;
        Shown += (_, _) => { AdjustDialogHeight(); _nameBox.Focus(); _nameBox.SelectAll(); };
    }
}

public sealed class ProfilesDialog : Form
{
    private readonly string _gameLang;
    private readonly string _uiLang;
    private readonly ListView _list = new();
    private readonly Button _dupBtn = new();
    private readonly Button _renameBtn = new();
    private readonly Button _delBtn = new();
    private readonly Button _switchBtn = new();

    private ProfilesManifest _manifest;

    public string SelectedProfileId { get; private set; }
    public bool ProfilesChanged { get; private set; }

    public ProfilesDialog(string gameLang, string uiLang)
    {
        _gameLang = gameLang;
        _uiLang = uiLang;
        _manifest = ProfileManager.LoadManifest();
        SelectedProfileId = _manifest.ActiveProfile;

        Text = UiStrings.T(uiLang, "ProfilesTitle");
        Width = 680;
        Height = 440;
        MinimumSize = new Size(560, 360);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = DarkTheme.BgPanel;
        ForeColor = DarkTheme.FgText;
        Font = DarkTheme.FontUi;
        DarkTheme.EnableDarkTitleBar(this);

        BuildLayout();
        RefreshList(_manifest.ActiveProfile);
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 1,
            RowCount = 2,
        };
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.MultiSelect = false;
        _list.HideSelection = false;
        _list.BackColor = DarkTheme.BgInput;
        _list.ForeColor = DarkTheme.FgText;
        _list.BorderStyle = BorderStyle.FixedSingle;
        DarkTheme.EnableDarkListViewHeader(_list);
        _list.Columns.Add(UiStrings.T(_uiLang, "ProfileColActive"), 34, HorizontalAlignment.Center);
        _list.Columns.Add(UiStrings.T(_uiLang, "ProfileColName"), 240);
        _list.Columns.Add(UiStrings.T(_uiLang, "ProfileColEdits"), 165);
        _list.Columns.Add(UiStrings.T(_uiLang, "ProfileColId"), 175);
        _list.SelectedIndexChanged += (_, _) => UpdateButtons();
        _list.DoubleClick += (_, _) => AcceptSwitch();

        var btnRow = new Panel { Dock = DockStyle.Fill, Height = 40, Margin = new Padding(0, 10, 0, 0) };
        var leftBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
        };

        var newBtn = new Button { Text = UiStrings.T(_uiLang, "ProfileNewBtn"), UseMnemonic = false, AutoSize = true, Padding = new Padding(8, 4, 8, 4), Margin = new Padding(0, 0, 6, 0) };
        DarkTheme.StyleButton(newBtn);
        newBtn.Click += (_, _) => CreateNewEmpty();

        _dupBtn.Text = UiStrings.T(_uiLang, "ProfileCloneBtn");
        _dupBtn.UseMnemonic = false;
        _dupBtn.AutoSize = true;
        _dupBtn.Padding = new Padding(8, 4, 8, 4);
        _dupBtn.Margin = new Padding(0, 0, 6, 0);
        DarkTheme.StyleButton(_dupBtn);
        _dupBtn.Click += (_, _) => DuplicateSelected();

        _renameBtn.Text = UiStrings.T(_uiLang, "ProfileRenameBtn");
        _renameBtn.UseMnemonic = false;
        _renameBtn.AutoSize = true;
        _renameBtn.Padding = new Padding(8, 4, 8, 4);
        _renameBtn.Margin = new Padding(0, 0, 6, 0);
        DarkTheme.StyleButton(_renameBtn);
        _renameBtn.Click += (_, _) => RenameSelected();

        _delBtn.Text = UiStrings.T(_uiLang, "ProfileDeleteBtn");
        _delBtn.UseMnemonic = false;
        _delBtn.AutoSize = true;
        _delBtn.Padding = new Padding(8, 4, 8, 4);
        DarkTheme.StyleButton(_delBtn);
        _delBtn.Click += (_, _) => DeleteSelected();

        leftBtns.Controls.Add(newBtn);
        leftBtns.Controls.Add(_dupBtn);
        leftBtns.Controls.Add(_renameBtn);
        leftBtns.Controls.Add(_delBtn);

        var rightBtns = new FlowLayoutPanel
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

        _switchBtn.Text = UiStrings.T(_uiLang, "ProfileSwitchBtn");
        _switchBtn.UseMnemonic = false;
        _switchBtn.AutoSize = true;
        _switchBtn.Padding = new Padding(10, 4, 10, 4);
        DarkTheme.StyleButton(_switchBtn, accent: true);
        _switchBtn.Click += (_, _) => AcceptSwitch();

        rightBtns.Controls.Add(closeBtn);
        rightBtns.Controls.Add(_switchBtn);

        btnRow.Controls.Add(leftBtns);
        btnRow.Controls.Add(rightBtns);

        root.Controls.Add(_list, 0, 0);
        root.Controls.Add(btnRow, 0, 1);
        Controls.Add(root);

        CancelButton = closeBtn;
    }

    private void RefreshList(string? selectId)
    {
        _manifest = ProfileManager.LoadManifest();
        _list.BeginUpdate();
        _list.Items.Clear();
        int selIdx = 0;
        for (int i = 0; i < _manifest.Profiles.Count; i++)
        {
            var p = _manifest.Profiles[i];
            bool isActive = string.Equals(p.Id, _manifest.ActiveProfile, StringComparison.OrdinalIgnoreCase);
            var (langEdits, totalEdits) = ProfileManager.CountProfileEdits(p.Id, _gameLang);
            string editsCol = totalEdits == langEdits
                ? $"{langEdits} ({_gameLang})"
                : $"{langEdits} ({_gameLang}) / {totalEdits} all";

            var li = new ListViewItem(isActive ? "★" : "");
            li.SubItems.Add(p.Name);
            li.SubItems.Add(editsCol);
            li.SubItems.Add(p.Id);
            if (isActive)
                li.ForeColor = DarkTheme.FgEdited;
            _list.Items.Add(li);
            if (selectId is not null && string.Equals(p.Id, selectId, StringComparison.OrdinalIgnoreCase))
                selIdx = i;
        }
        _list.EndUpdate();

        if (_list.Items.Count > 0)
            _list.Items[selIdx].Selected = true;
        UpdateButtons();
    }

    private ProfileInfo? GetSelectedProfile()
    {
        if (_list.SelectedIndices.Count == 0)
            return null;
        int idx = _list.SelectedIndices[0];
        if (idx < 0 || idx >= _manifest.Profiles.Count)
            return null;
        return _manifest.Profiles[idx];
    }

    private void UpdateButtons()
    {
        var sel = GetSelectedProfile();
        _dupBtn.Enabled = sel is not null;
        _renameBtn.Enabled = sel is not null;
        _delBtn.Enabled = sel is not null && _manifest.Profiles.Count > 1;
        _switchBtn.Enabled = sel is not null;
    }

    private string? ValidateProfileName(string name, string? excludeId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            return UiStrings.T(_uiLang, "ProfileNameInvalid");
        bool dup = _manifest.Profiles.Any(p =>
            !string.Equals(p.Id, excludeId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        return dup ? UiStrings.T(_uiLang, "ProfileNameInvalid") : null;
    }

    private void CreateNewEmpty()
    {
        using var dlg = new CreateProfileDialog(
            UiStrings.T(_uiLang, "ProfileNewTitle"),
            "",
            cloneSourceName: null,
            name => ValidateProfileName(name),
            _uiLang);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        var created = ProfileManager.CreateProfile(dlg.ProfileName);
        ProfilesChanged = true;
        RefreshList(created.Id);
    }

    private void DuplicateSelected()
    {
        var sel = GetSelectedProfile();
        if (sel is null) return;
        using var dlg = new CreateProfileDialog(
            $"{UiStrings.T(_uiLang, "ProfileCloneBtn")} — {sel.Name}",
            $"{sel.Name} Copy",
            cloneSourceName: null,
            name => ValidateProfileName(name),
            _uiLang);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        var created = ProfileManager.CreateProfile(dlg.ProfileName, sel.Id);
        ProfilesChanged = true;
        RefreshList(created.Id);
    }

    private void RenameSelected()
    {
        var sel = GetSelectedProfile();
        if (sel is null) return;
        using var dlg = new CreateProfileDialog(
            $"{UiStrings.T(_uiLang, "ProfileRenameBtn")} — {sel.Name}",
            sel.Name,
            cloneSourceName: null,
            name => ValidateProfileName(name, sel.Id),
            _uiLang);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        ProfileManager.RenameProfile(sel.Id, dlg.ProfileName);
        ProfilesChanged = true;
        RefreshList(sel.Id);
    }

    private void DeleteSelected()
    {
        var sel = GetSelectedProfile();
        if (sel is null || _manifest.Profiles.Count <= 1)
            return;

        DialogResult ans = MessageBox.Show(
            this,
            string.Format(UiStrings.T(_uiLang, "ProfileDeleteConfirm"), sel.Name),
            UiStrings.T(_uiLang, "ProfileDeleteBtn"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (ans != DialogResult.Yes)
            return;

        string nextActive = ProfileManager.DeleteProfile(sel.Id);
        SelectedProfileId = nextActive;
        ProfilesChanged = true;
        RefreshList(nextActive);
    }

    private void AcceptSwitch()
    {
        var sel = GetSelectedProfile();
        if (sel is null) return;
        SelectedProfileId = sel.Id;
        DialogResult = DialogResult.OK;
        Close();
    }
}
