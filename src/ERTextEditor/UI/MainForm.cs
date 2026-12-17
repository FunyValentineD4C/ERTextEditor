using System.Diagnostics;
using System.Reflection;
using ERTextEditor.Core;

namespace ERTextEditor.UI;

public sealed class MainForm : Form
{
    private sealed class EntryRecord
    {
        public required string Archive { get; init; }
        public required string FmgName { get; init; }
        public required int Tid { get; init; }
        public required string IdKey { get; init; }
        public required string OrigText { get; init; }
        public required string LinkedName { get; init; }
        public required bool IsInfusionDuplicate { get; init; }
        public required bool IsPlaceholder { get; init; }
        public string SourceLabel { get; init; } = "Vanilla";
        public MergeConflict? Conflict { get; init; }
        public int InfusionCopyCount { get; set; }
        public string SearchBlob { get; set; } = "";
        public (string Archive, string FmgName, string IdKey) Key => (Archive, FmgName, IdKey);
    }

    private readonly AppConfig _cfg;
    private OverridesDocument _overrides;
    private Bhd5Reader? _bhd5;
    private OodleNative? _oodle;
    private LoadedSeamlessLocale? _seamlessLocale;
    private string _loadedSourcesDesc = "";
    private Dictionary<string, MergedArchive> _mergedArchives = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<(string Archive, string FmgName, string IdKey), MergeConflict> _conflicts = new();

    private List<EntryRecord> _allEntries = new();
    private Dictionary<(string Archive, string FmgName, string IdKey), EntryRecord> _entryMap = new();
    private Dictionary<(string Archive, string FmgName, string OrigText), List<string>> _sameTextGroups = new();
    private List<EntryRecord> _filteredEntries = new();
    private List<string> _presentFmgs = new();

    private (string Archive, string FmgName, string IdKey)? _selectedKey;
    private List<string> _currentSiblings = new();
    private bool _dirtyEditor;
    private bool _suppressDirty;
    private bool _suppressComboEvents;
    private bool _isLoading;
    private bool _isUpdating;
    private bool _startupUpdateChecked;
    private bool _hasUnbuiltChanges;

    // UI Controls
    private readonly Label _searchLbl = new();
    private readonly TextBox _searchBox = new();
    private readonly Button _clearSearchBtn = new();
    private readonly Label _langLbl = new();
    private readonly ComboBox _gameLangCombo = new();
    private readonly Label _catLbl = new();
    private readonly ComboBox _categoryCombo = new();
    private readonly ComboBox _uiLangCombo = new();
    private readonly CheckBox _onlyEditedChk = new();
    private readonly CheckBox _onlyConflictsChk = new();
    private readonly CheckBox _hideInfusionsChk = new();
    private readonly CheckBox _hidePlaceholdersChk = new();
    private readonly Button _buildBtn = new();
    private readonly Button _openOutBtn = new();
    private readonly Button _checkUpdatesBtn = new();
    private readonly Button _settingsBtn = new();

    private readonly ListView _listView = new();
    private readonly Label _headerLbl = new();
    private readonly Label _conflictInfoLbl = new();
    private readonly FlowLayoutPanel _relatedPanel = new();
    private readonly Label _origLbl = new();
    private readonly TextBox _origBox = new();
    private readonly Label _editLbl = new();
    private readonly Label _dirtyLbl = new();
    private readonly Label _tagWarnLbl = new();
    private readonly TextBox _editBox = new();
    private readonly CheckBox _syncCopiesChk = new();
    private readonly Button _saveBtn = new();
    private readonly Button _insertOrigBtn = new();
    private readonly Button _resetBtn = new();
    private readonly Label _statusLbl = new();
    private readonly System.Windows.Forms.Timer _searchTimer = new();

    public MainForm()
    {
        _cfg = ModProject.LoadConfig();
        _overrides = ModProject.LoadOverrides(_cfg.Language);

        Width = 1360;
        Height = 840;
        MinimumSize = new Size(1040, 660);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = DarkTheme.BgMain;
        ForeColor = DarkTheme.FgText;
        Font = new Font("Segoe UI", 9.5f);
        KeyPreview = true;
        DarkTheme.EnableDarkTitleBar(this);

        _searchTimer.Interval = 100;
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            ApplyFilter();
        };

        BuildLayout();
        ApplyUiLanguage();

        Shown += async (_, _) =>
        {
            await ReloadArchivesAsync();
            if (_cfg.CheckUpdatesOnStartup && !_startupUpdateChecked)
            {
                _startupUpdateChecked = true;
                _ = CheckForUpdatesAsync(silentIfUpToDate: true);
            }
        };
        FormClosing += OnFormClosing;
    }

    private string UiLang => _cfg.UiLanguage;

    private void BuildLayout()
    {
        // Top Toolbar Row 1 & 2
        var topContainer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 82,
            Padding = new Padding(10, 8, 10, 4),
            BackColor = DarkTheme.BgMain,
        };

        var row1 = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 34,
            ColumnCount = 9,
        };
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Search lbl
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // Search box
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Clear
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Lang lbl
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 235)); // Lang combo
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Cat lbl
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230)); // Cat combo
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148)); // UI lang combo
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Settings

        _searchLbl.AutoSize = true;
        _searchLbl.Anchor = AnchorStyles.Left;
        _searchLbl.Margin = new Padding(0, 6, 6, 0);

        _searchBox.Dock = DockStyle.Fill;
        _searchBox.Margin = new Padding(0, 3, 4, 0);
        DarkTheme.StyleTextBox(_searchBox);
        _searchBox.TextChanged += (_, _) =>
        {
            _searchTimer.Stop();
            _searchTimer.Start();
        };

        _clearSearchBtn.AutoSize = true;
        _clearSearchBtn.Margin = new Padding(0, 2, 10, 0);
        DarkTheme.StyleButton(_clearSearchBtn);
        _clearSearchBtn.Click += (_, _) => { _searchBox.Text = ""; _searchBox.Focus(); };

        _langLbl.AutoSize = true;
        _langLbl.Anchor = AnchorStyles.Left;
        _langLbl.Margin = new Padding(0, 6, 6, 0);

        _gameLangCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _gameLangCombo.Dock = DockStyle.Fill;
        _gameLangCombo.Margin = new Padding(0, 3, 10, 0);
        DarkTheme.StyleCombo(_gameLangCombo);
        foreach (var l in TextMetadata.Languages)
            _gameLangCombo.Items.Add(l.DisplayName);
        _gameLangCombo.SelectedIndexChanged += OnGameLangChanged;

        _catLbl.AutoSize = true;
        _catLbl.Anchor = AnchorStyles.Left;
        _catLbl.Margin = new Padding(0, 6, 6, 0);

        _categoryCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _categoryCombo.Dock = DockStyle.Fill;
        _categoryCombo.Margin = new Padding(0, 3, 10, 0);
        DarkTheme.StyleCombo(_categoryCombo);
        _categoryCombo.SelectedIndexChanged += (_, _) => { if (!_suppressComboEvents) ApplyFilter(); };

        _uiLangCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _uiLangCombo.Dock = DockStyle.Fill;
        _uiLangCombo.Margin = new Padding(0, 3, 8, 0);
        DarkTheme.StyleCombo(_uiLangCombo);
        foreach (var loc in Localization.Locales)
            _uiLangCombo.Items.Add(loc.Name);
        _uiLangCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressComboEvents || _uiLangCombo.SelectedIndex < 0)
                return;
            string newUiLang = Localization.Locales[_uiLangCombo.SelectedIndex].Code;
            if (string.Equals(newUiLang, _cfg.UiLanguage, StringComparison.OrdinalIgnoreCase))
                return;
            _cfg.UiLanguage = newUiLang;
            ModProject.SaveConfig(_cfg);
            ApplyUiLanguage();
        };

        _settingsBtn.AutoSize = true;
        _settingsBtn.UseMnemonic = false;
        _settingsBtn.Margin = new Padding(0, 2, 0, 0);
        DarkTheme.StyleButton(_settingsBtn);
        _settingsBtn.Click += async (_, _) =>
        {
            if (!ConfirmDiscardUnsaved()) return;
            using var dlg = new SettingsDialog(_cfg);
            if (dlg.ShowDialog(this) == DialogResult.OK)
                await ReloadArchivesAsync();
        };

        row1.Controls.Add(_searchLbl, 0, 0);
        row1.Controls.Add(_searchBox, 1, 0);
        row1.Controls.Add(_clearSearchBtn, 2, 0);
        row1.Controls.Add(_langLbl, 3, 0);
        row1.Controls.Add(_gameLangCombo, 4, 0);
        row1.Controls.Add(_catLbl, 5, 0);
        row1.Controls.Add(_categoryCombo, 6, 0);
        row1.Controls.Add(_uiLangCombo, 7, 0);
        row1.Controls.Add(_settingsBtn, 8, 0);

        var row2 = new Panel { Dock = DockStyle.Bottom, Height = 36 };
        var chkFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 0),
        };
        _onlyEditedChk.AutoSize = true;
        _onlyEditedChk.Margin = new Padding(0, 2, 14, 0);
        _onlyEditedChk.CheckedChanged += (_, _) => ApplyFilter();

        _onlyConflictsChk.AutoSize = true;
        _onlyConflictsChk.UseMnemonic = false;
        _onlyConflictsChk.ForeColor = DarkTheme.FgConflict;
        _onlyConflictsChk.Margin = new Padding(0, 2, 14, 0);
        _onlyConflictsChk.Visible = false;
        _onlyConflictsChk.CheckedChanged += (_, _) => ApplyFilter();

        _hideInfusionsChk.AutoSize = true;
        _hideInfusionsChk.Checked = true;
        _hideInfusionsChk.Margin = new Padding(0, 2, 14, 0);
        _hideInfusionsChk.CheckedChanged += (_, _) => ApplyFilter();

        _hidePlaceholdersChk.AutoSize = true;
        _hidePlaceholdersChk.Checked = true;
        _hidePlaceholdersChk.Margin = new Padding(0, 2, 14, 0);
        _hidePlaceholdersChk.CheckedChanged += (_, _) => ApplyFilter();

        chkFlow.Controls.Add(_onlyEditedChk);
        chkFlow.Controls.Add(_onlyConflictsChk);
        chkFlow.Controls.Add(_hideInfusionsChk);
        chkFlow.Controls.Add(_hidePlaceholdersChk);

        var actFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft,
        };
        _openOutBtn.AutoSize = true;
        _openOutBtn.UseMnemonic = false;
        _openOutBtn.Margin = new Padding(6, 2, 0, 0);
        DarkTheme.StyleButton(_openOutBtn);
        _openOutBtn.Click += (_, _) => OpenOutputFolder();

        _checkUpdatesBtn.AutoSize = true;
        _checkUpdatesBtn.UseMnemonic = false;
        _checkUpdatesBtn.Margin = new Padding(6, 2, 0, 0);
        DarkTheme.StyleButton(_checkUpdatesBtn);
        _checkUpdatesBtn.Click += async (_, _) => await CheckForUpdatesAsync(silentIfUpToDate: false);

        _buildBtn.AutoSize = true;
        _buildBtn.UseMnemonic = false;
        _buildBtn.Margin = new Padding(0, 2, 0, 0);
        DarkTheme.StyleButton(_buildBtn, accent: true);
        _buildBtn.Click += (_, _) => BuildMod();

        actFlow.Controls.Add(_openOutBtn);
        actFlow.Controls.Add(_checkUpdatesBtn);
        actFlow.Controls.Add(_buildBtn);

        row2.Controls.Add(chkFlow);
        row2.Controls.Add(actFlow);

        topContainer.Controls.Add(row1);
        topContainer.Controls.Add(row2);

        // Split Container
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6,
            BackColor = DarkTheme.BgMain,
            Padding = new Padding(10, 2, 10, 6),
        };
        Shown += (_, _) =>
        {
            if (split.Width > 800)
            {
                split.Panel1MinSize = 360;
                split.Panel2MinSize = 360;
                split.SplitterDistance = (int)(split.Width * 0.58);
            }
        };

        // Virtual ListView
        _listView.Dock = DockStyle.Fill;
        _listView.View = View.Details;
        _listView.FullRowSelect = true;
        _listView.HideSelection = false;
        _listView.MultiSelect = false;
        _listView.VirtualMode = true;
        _listView.BackColor = DarkTheme.BgInput;
        _listView.ForeColor = DarkTheme.FgText;
        _listView.BorderStyle = BorderStyle.FixedSingle;
        EnableDoubleBuffering(_listView);

        _listView.Columns.Add("", 28, HorizontalAlignment.Center);
        _listView.Columns.Add("", 180);
        _listView.Columns.Add("", 82, HorizontalAlignment.Right);
        _listView.Columns.Add("", 160);
        _listView.Columns.Add("", 340);
        _listView.RetrieveVirtualItem += OnRetrieveVirtualItem;
        _listView.SelectedIndexChanged += OnListSelectedIndexChanged;
        split.Panel1.Controls.Add(_listView);

        // Right Editor Panel
        var right = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.BgPanel,
            Padding = new Padding(14, 12, 14, 12),
            ColumnCount = 1,
            RowCount = 10,
        };
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Header
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Conflict info
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Related tabs
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Original lbl
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 42)); // Original box
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Edit hdr
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Tag warning
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 58)); // Edit box
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Sync copies
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Buttons

        _headerLbl.AutoSize = true;
        _headerLbl.UseMnemonic = false;
        _headerLbl.ForeColor = DarkTheme.FgAccent;
        _headerLbl.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        _headerLbl.MaximumSize = new Size(560, 0);

        _conflictInfoLbl.AutoSize = true;
        _conflictInfoLbl.UseMnemonic = false;
        _conflictInfoLbl.ForeColor = DarkTheme.FgConflict;
        _conflictInfoLbl.Margin = new Padding(0, 4, 0, 2);
        _conflictInfoLbl.MaximumSize = new Size(560, 0);
        _conflictInfoLbl.Visible = false;

        _relatedPanel.AutoSize = true;
        _relatedPanel.Margin = new Padding(0, 6, 0, 6);
        _relatedPanel.Visible = false;

        _origLbl.AutoSize = true;
        _origLbl.ForeColor = DarkTheme.FgMuted;
        _origLbl.Margin = new Padding(0, 2, 0, 2);

        _origBox.Multiline = true;
        _origBox.ReadOnly = true;
        _origBox.ScrollBars = ScrollBars.Vertical;
        _origBox.Dock = DockStyle.Fill;
        DarkTheme.StyleTextBox(_origBox);
        _origBox.ForeColor = Color.FromArgb(201, 209, 217);

        var editHdrPanel = new Panel { Dock = DockStyle.Fill, Height = 22, Margin = new Padding(0, 8, 0, 0) };
        _editLbl.AutoSize = true;
        _editLbl.Dock = DockStyle.Left;
        _dirtyLbl.AutoSize = true;
        _dirtyLbl.Dock = DockStyle.Right;
        _dirtyLbl.ForeColor = DarkTheme.FgWarn;
        editHdrPanel.Controls.Add(_editLbl);
        editHdrPanel.Controls.Add(_dirtyLbl);

        _tagWarnLbl.AutoSize = true;
        _tagWarnLbl.ForeColor = DarkTheme.FgWarn;
        _tagWarnLbl.Margin = new Padding(0, 2, 0, 2);
        _tagWarnLbl.MaximumSize = new Size(560, 0);

        _editBox.Multiline = true;
        _editBox.AcceptsReturn = true;
        _editBox.ScrollBars = ScrollBars.Vertical;
        _editBox.Dock = DockStyle.Fill;
        DarkTheme.StyleTextBox(_editBox);
        _editBox.TextChanged += OnEditBoxChanged;

        _syncCopiesChk.AutoSize = true;
        _syncCopiesChk.Margin = new Padding(0, 6, 0, 4);
        _syncCopiesChk.Visible = false;

        var btnPanel = new Panel { Dock = DockStyle.Fill, Height = 36, Margin = new Padding(0, 6, 0, 0) };
        var leftBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
        };

        _saveBtn.AutoSize = true;
        _saveBtn.Margin = new Padding(0, 0, 8, 0);
        DarkTheme.StyleButton(_saveBtn, accent: true);
        _saveBtn.Click += (_, _) => SaveCurrentEntry();

        _insertOrigBtn.AutoSize = true;
        _insertOrigBtn.Margin = new Padding(0);
        DarkTheme.StyleButton(_insertOrigBtn);
        _insertOrigBtn.Click += (_, _) => InsertOriginalToEdit();

        leftBtns.Controls.Add(_saveBtn);
        leftBtns.Controls.Add(_insertOrigBtn);

        _resetBtn.AutoSize = true;
        _resetBtn.Dock = DockStyle.Right;
        DarkTheme.StyleButton(_resetBtn);
        _resetBtn.Click += (_, _) => ResetCurrentEntry();

        btnPanel.Controls.Add(leftBtns);
        btnPanel.Controls.Add(_resetBtn);

        right.Controls.Add(_headerLbl, 0, 0);
        right.Controls.Add(_conflictInfoLbl, 0, 1);
        right.Controls.Add(_relatedPanel, 0, 2);
        right.Controls.Add(_origLbl, 0, 3);
        right.Controls.Add(_origBox, 0, 4);
        right.Controls.Add(editHdrPanel, 0, 5);
        right.Controls.Add(_tagWarnLbl, 0, 6);
        right.Controls.Add(_editBox, 0, 7);
        right.Controls.Add(_syncCopiesChk, 0, 8);
        right.Controls.Add(btnPanel, 0, 9);
        split.Panel2.Controls.Add(right);

        // Bottom Status Bar
        var statusBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 26,
            BackColor = Color.FromArgb(18, 20, 25),
            Padding = new Padding(10, 4, 10, 2),
        };
        _statusLbl.Dock = DockStyle.Fill;
        _statusLbl.ForeColor = DarkTheme.FgMuted;
        _statusLbl.Font = new Font("Segoe UI", 9f);
        statusBar.Controls.Add(_statusLbl);

        Controls.Add(split);
        Controls.Add(topContainer);
        Controls.Add(statusBar);

        SelectGameLangInCombo(_cfg.Language);
        SelectUiLangInCombo(_cfg.UiLanguage);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S))
        {
            SaveCurrentEntry();
            return true;
        }
        if (keyData == (Keys.Control | Keys.F))
        {
            _searchBox.Focus();
            _searchBox.SelectAll();
            return true;
        }
        if (keyData == (Keys.Control | Keys.A) && ActiveControl is TextBox tb)
        {
            tb.SelectAll();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void ApplyUiLanguage()
    {
        Text = $"{UiStrings.T(UiLang, "AppTitle")} v{UpdateService.CurrentVersionString}";
        _searchLbl.Text = UiStrings.T(UiLang, "Search");
        _clearSearchBtn.Text = UiStrings.T(UiLang, "Clear");
        _langLbl.Text = UiStrings.T(UiLang, "GameLang");
        _catLbl.Text = UiStrings.T(UiLang, "Category");
        _hideInfusionsChk.Text = UiStrings.T(UiLang, "HideInfusions");
        _hidePlaceholdersChk.Text = UiStrings.T(UiLang, "HidePlaceholders");
        UpdateBuildButtonText();
        _openOutBtn.Text = UiStrings.T(UiLang, "OpenOutput");
        _checkUpdatesBtn.Text = UiStrings.T(UiLang, "CheckUpdates");
        _settingsBtn.Text = UiStrings.T(UiLang, "Settings");

        _listView.Columns[0].Text = UiStrings.T(UiLang, "ColEdited");
        _listView.Columns[1].Text = UiStrings.T(UiLang, "ColCategory");
        _listView.Columns[2].Text = UiStrings.T(UiLang, "ColId");
        _listView.Columns[3].Text = UiStrings.T(UiLang, "ColLinked");
        _listView.Columns[4].Text = UiStrings.T(UiLang, "ColText");

        _origLbl.Text = UiStrings.T(UiLang, "Original");
        _editLbl.Text = UiStrings.T(UiLang, "Replacement");
        _saveBtn.Text = UiStrings.T(UiLang, "SaveBtn");
        _insertOrigBtn.Text = UiStrings.T(UiLang, "InsertOrigBtn");
        _resetBtn.Text = UiStrings.T(UiLang, "ResetBtn");

        SelectUiLangInCombo(UiLang);
        RefreshCategoryCombo();
        UpdateEditedCounter();

        if (_selectedKey is null)
        {
            _headerLbl.Text = UiStrings.T(UiLang, "SelectHint");
        }
        else if (_entryMap.TryGetValue(_selectedKey.Value, out var rec))
        {
            UpdateEntryHeaderAndConflict(rec);
            RefreshRelatedTabs(rec);
            if (_currentSiblings.Count > 1)
                _syncCopiesChk.Text = string.Format(UiStrings.T(UiLang, "SyncCopies"), _currentSiblings.Count - 1);
            if (_dirtyEditor)
                _dirtyLbl.Text = UiStrings.T(UiLang, "Unsaved");
            else if (GetOverride(rec.Archive, rec.FmgName, rec.IdKey) is not null)
                _dirtyLbl.Text = UiStrings.T(UiLang, "Saved");
            RefreshTagWarning();
        }

        UpdateStatusBar();

        _listView.Invalidate();
    }

    private void SelectUiLangInCombo(string uiCode)
    {
        _suppressComboEvents = true;
        int idx = 0;
        for (int i = 0; i < Localization.Locales.Count; i++)
        {
            if (string.Equals(Localization.Locales[i].Code, uiCode, StringComparison.OrdinalIgnoreCase))
            {
                idx = i;
                break;
            }
        }
        if (_uiLangCombo.Items.Count > 0)
            _uiLangCombo.SelectedIndex = idx;
        _suppressComboEvents = false;
    }

    private void SelectGameLangInCombo(string langCode)
    {
        _suppressComboEvents = true;
        int idx = 0;
        for (int i = 0; i < TextMetadata.Languages.Count; i++)
        {
            if (string.Equals(TextMetadata.Languages[i].Code, langCode, StringComparison.OrdinalIgnoreCase))
            {
                idx = i;
                break;
            }
        }
        _gameLangCombo.SelectedIndex = idx;
        _suppressComboEvents = false;
    }

    private async void OnGameLangChanged(object? sender, EventArgs e)
    {
        if (_suppressComboEvents || _gameLangCombo.SelectedIndex < 0)
            return;
        string newLang = TextMetadata.Languages[_gameLangCombo.SelectedIndex].Code;
        if (string.Equals(newLang, _cfg.Language, StringComparison.OrdinalIgnoreCase))
            return;

        if (!ConfirmDiscardUnsaved() || !ConfirmUnbuiltChanges())
        {
            SelectGameLangInCombo(_cfg.Language);
            return;
        }

        _cfg.Language = newLang;
        ModProject.SaveConfig(_cfg);
        _overrides = ModProject.LoadOverrides(newLang);
        await ReloadArchivesAsync();
    }

    private async Task ReloadArchivesAsync()
    {
        if (_isLoading)
            return;
        _isLoading = true;
        _buildBtn.Enabled = false;
        _statusLbl.Text = UiStrings.T(UiLang, "Loading");

        try
        {
            var result = await Task.Run(() => BuildIndexData());
            _bhd5 = result.Bhd5;
            _oodle = result.Oodle;
            _seamlessLocale = result.SeamlessLocale;
            _mergedArchives = result.MergedArchives;
            _conflicts = result.Conflicts;
            _allEntries = result.Entries;
            _entryMap = result.EntryMap;
            _sameTextGroups = result.SameTextGroups;
            _presentFmgs = result.PresentFmgs;
            _loadedSourcesDesc = result.SourcesDesc;

            _selectedKey = null;
            _dirtyEditor = false;
            _dirtyLbl.Text = "";
            _headerLbl.Text = UiStrings.T(UiLang, "SelectHint");
            _conflictInfoLbl.Visible = false;
            _origBox.Text = "";
            _suppressDirty = true;
            _editBox.Text = "";
            _suppressDirty = false;
            _relatedPanel.Visible = false;
            _syncCopiesChk.Visible = false;

            if (_conflicts.Count == 0)
                _onlyConflictsChk.Checked = false;
            _onlyConflictsChk.Visible = _conflicts.Count > 0;

            RefreshCategoryCombo();
            UpdateEditedCounter();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            _statusLbl.Text = ex.Message;
            MessageBox.Show(this, ex.Message, UiStrings.T(UiLang, "LoadErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _isLoading = false;
            _buildBtn.Enabled = true;
        }
    }

    private (
        Bhd5Reader? Bhd5,
        OodleNative? Oodle,
        LoadedSeamlessLocale? SeamlessLocale,
        Dictionary<string, MergedArchive> MergedArchives,
        Dictionary<(string, string, string), MergeConflict> Conflicts,
        List<EntryRecord> Entries,
        Dictionary<(string, string, string), EntryRecord> EntryMap,
        Dictionary<(string, string, string), List<string>> SameTextGroups,
        List<string> PresentFmgs,
        string SourcesDesc) BuildIndexData()
    {
        string? gameDir = GameLocator.FindGameDirectory(_cfg.GameDir);
        if (gameDir is not null && string.IsNullOrWhiteSpace(_cfg.GameDir))
        {
            _cfg.GameDir = gameDir;
            ModProject.SaveConfig(_cfg);
        }

        OodleNative? oodle = OodleNative.TryLoad(GameLocator.FindOodleDll(gameDir));
        Bhd5Reader? bhd5 = _bhd5;
        if (gameDir is not null && bhd5 is null && GameLocator.IsValidGameDirectory(gameDir))
        {
            bhd5 = Bhd5Reader.Open(gameDir);
        }

        var mergedArchives = new Dictionary<string, MergedArchive>(StringComparer.OrdinalIgnoreCase);
        var conflicts = new Dictionary<(string, string, string), MergeConflict>();
        var layerOrder = new List<string>();

        foreach (string key in new[] { "item", "menu" })
        {
            MergedArchive? merged = ModProject.LoadMergedArchive(_cfg, bhd5, oodle, _cfg.Language, key);
            if (merged is not null && merged.Fmgs.Count > 0)
            {
                mergedArchives[key] = merged;
                foreach (var (ck, cv) in merged.Conflicts)
                    conflicts[(key, ck.FmgName, ck.Tid.ToString())] = cv;
                foreach (string layer in merged.ActiveLayers)
                {
                    if (!layerOrder.Contains(layer, StringComparer.OrdinalIgnoreCase))
                        layerOrder.Add(layer);
                }
            }
        }

        LoadedSeamlessLocale? seamlessLocale = null;
        string? seamlessDir = SeamlessCoopLocale.FindLocaleDirectory(_cfg.SeamlessCoopDir, gameDir, _cfg.ModOverlayDir);
        if (seamlessDir is not null)
        {
            seamlessLocale = SeamlessCoopLocale.Load(seamlessDir, _cfg.Language);
            if (seamlessLocale is not null)
                layerOrder.Add("Seamless Co-op");
        }

        if (mergedArchives.Count == 0 && seamlessLocale is null)
            throw new FileNotFoundException(UiStrings.T(UiLang, "NoSourceError"));

        var entries = new List<EntryRecord>(130000);
        var entryMap = new Dictionary<(string, string, string), EntryRecord>(130000);
        var sameTextGroups = new Dictionary<(string, string, string), List<string>>(90000);
        var infusionCounts = new Dictionary<(string, string, string), int>();
        var presentSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (archiveKey, merged) in mergedArchives)
        {
            var fmgDict = merged.Fmgs;
            foreach (var (fmgName, idMap) in fmgDict)
            {
                presentSet.Add(fmgName);
                string? family = TextMetadata.GetFamilyForFmg(fmgName);
                var (_, dlcSuffix) = TextMetadata.SplitDlcSuffix(fmgName);
                Dictionary<int, string>? nameTable = null;
                Dictionary<int, string>? baseNameTable = null;
                string? resolvedNameFmg = null;
                if (family is not null)
                {
                    string baseNameFmg = TextMetadata.PairedFamilies[family].NameFmg;
                    string dlcNameFmg = TextMetadata.ApplyDlcSuffix(baseNameFmg, dlcSuffix);
                    if (fmgDict.TryGetValue(dlcNameFmg, out nameTable))
                        resolvedNameFmg = dlcNameFmg;
                    fmgDict.TryGetValue(baseNameFmg, out baseNameTable);
                    if (nameTable is null && baseNameTable is not null)
                    {
                        nameTable = baseNameTable;
                        resolvedNameFmg = baseNameFmg;
                    }
                }

                bool isWeaponCopyFmg = TextMetadata.IsWeaponCopyFmg(fmgName);

                if (isWeaponCopyFmg)
                {
                    foreach (var (tid, orig) in idMap)
                    {
                        if (string.IsNullOrEmpty(orig) || tid % 10000 == 0)
                            continue;
                        int baseId = (tid / 10000) * 10000;
                        if (idMap.TryGetValue(baseId, out string? baseTxt) && baseTxt == orig)
                        {
                            var k = (archiveKey, fmgName, baseId.ToString());
                            infusionCounts[k] = infusionCounts.GetValueOrDefault(k) + 1;
                        }
                    }
                }

                foreach (var (tid, orig) in idMap.OrderBy(kv => kv.Key))
                {
                    if (string.IsNullOrEmpty(orig))
                        continue;

                    string idKey = tid.ToString();
                    var sgKey = (archiveKey, fmgName, orig);
                    if (!sameTextGroups.TryGetValue(sgKey, out var sibs))
                    {
                        sibs = new List<string>(1);
                        sameTextGroups[sgKey] = sibs;
                    }
                    sibs.Add(idKey);

                    string linkedName = "";
                    if (nameTable is not null && !string.Equals(fmgName, resolvedNameFmg, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!TryResolveItemName(nameTable, tid, out linkedName) && baseNameTable is not null && baseNameTable != nameTable)
                            TryResolveItemName(baseNameTable, tid, out linkedName);
                    }

                    bool isInfDup = false;
                    if (isWeaponCopyFmg && tid % 10000 != 0)
                    {
                        int baseId = (tid / 10000) * 10000;
                        if (idMap.TryGetValue(baseId, out string? baseTxt) && baseTxt == orig)
                            isInfDup = true;
                    }

                    string srcLabel = merged.EntrySources.TryGetValue((fmgName, tid), out string? sl) ? sl : "Vanilla";
                    merged.Conflicts.TryGetValue((fmgName, tid), out MergeConflict? conflict);

                    string ov = GetOverride(archiveKey, fmgName, idKey) ?? "";
                    var rec = new EntryRecord
                    {
                        Archive = archiveKey,
                        FmgName = fmgName,
                        Tid = tid,
                        IdKey = idKey,
                        OrigText = orig,
                        LinkedName = linkedName,
                        IsInfusionDuplicate = isInfDup,
                        IsPlaceholder = TextMetadata.IsPlaceholderText(orig, tid),
                        SourceLabel = srcLabel,
                        Conflict = conflict,
                        SearchBlob = TextMetadata.NormalizeSearch($"{idKey} {linkedName} {srcLabel} {orig} {ov}"),
                    };
                    entries.Add(rec);
                    entryMap[rec.Key] = rec;
                }
            }
        }

        foreach (var ((arch, fn, baseIdKey), cnt) in infusionCounts)
        {
            if (entryMap.TryGetValue((arch, fn, baseIdKey), out var rec))
                rec.InfusionCopyCount = cnt;
        }

        if (seamlessLocale is not null)
        {
            var stemToName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in seamlessLocale.KeyOrder)
            {
                var (stem, tabKey) = SeamlessCoopLocale.ParseItemKey(key);
                if (stem is not null && tabKey == "Name" && seamlessLocale.Entries.TryGetValue(key, out string? itemName))
                    stemToName[stem] = itemName;
            }

            int seq = 0;
            foreach (string key in seamlessLocale.KeyOrder)
            {
                if (!seamlessLocale.Entries.TryGetValue(key, out string? orig))
                    continue;
                seq++;

                string catName = SeamlessCoopLocale.GetCategoryForKey(key);
                presentSet.Add(catName);

                var (stem, tabKey) = SeamlessCoopLocale.ParseItemKey(key);
                string linkedName = "";
                if (stem is not null && tabKey != "Name" && stemToName.TryGetValue(stem, out string? nm))
                    linkedName = nm;

                var sgKey = (SeamlessCoopLocale.ArchiveKey, catName, orig);
                if (!sameTextGroups.TryGetValue(sgKey, out var sibs))
                {
                    sibs = new List<string>(1);
                    sameTextGroups[sgKey] = sibs;
                }
                sibs.Add(key);

                string ov = GetOverride(SeamlessCoopLocale.ArchiveKey, catName, key) ?? "";
                var rec = new EntryRecord
                {
                    Archive = SeamlessCoopLocale.ArchiveKey,
                    FmgName = catName,
                    Tid = seq,
                    IdKey = key,
                    OrigText = orig,
                    LinkedName = linkedName,
                    IsInfusionDuplicate = false,
                    IsPlaceholder = false,
                    SourceLabel = "Seamless Co-op",
                    Conflict = null,
                    SearchBlob = TextMetadata.NormalizeSearch($"{key} {linkedName} Seamless Co-op {orig} {ov}"),
                };
                entries.Add(rec);
                entryMap[rec.Key] = rec;
            }
        }

        entries.Sort((a, b) =>
        {
            int cmp = TextMetadata.GetFmgOrder(a.FmgName).CompareTo(TextMetadata.GetFmgOrder(b.FmgName));
            return cmp != 0 ? cmp : a.Tid.CompareTo(b.Tid);
        });

        var orderedPresent = presentSet
            .OrderBy(TextMetadata.GetFmgOrder)
            .ThenBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToList();

        string desc = layerOrder.Count > 0 ? string.Join(" + ", layerOrder) : "Vanilla Data0.bdt";
        return (bhd5, oodle, seamlessLocale, mergedArchives, conflicts, entries, entryMap, sameTextGroups, orderedPresent, desc);
    }

    private static bool TryResolveItemName(Dictionary<int, string> nameTable, int tid, out string name)
    {
        if (nameTable.TryGetValue(tid, out name!))
            return true;
        if (tid % 10000 != 0 && nameTable.TryGetValue((tid / 10000) * 10000, out name!))
            return true;
        name = "";
        return false;
    }

    private void RefreshCategoryCombo()
    {
        _suppressComboEvents = true;
        string? prev = _categoryCombo.SelectedIndex > 0 && _categoryCombo.SelectedIndex - 1 < _presentFmgs.Count
            ? _presentFmgs[_categoryCombo.SelectedIndex - 1]
            : null;

        _categoryCombo.Items.Clear();
        _categoryCombo.Items.Add(UiStrings.T(UiLang, "AllCategories"));
        foreach (string fname in _presentFmgs)
        {
            _categoryCombo.Items.Add($"{TextMetadata.GetFmgLabel(fname, UiLang)} ({fname})");
        }

        int targetIdx = 0;
        if (prev is not null)
        {
            int idx = _presentFmgs.IndexOf(prev);
            if (idx >= 0) targetIdx = idx + 1;
        }
        _categoryCombo.SelectedIndex = targetIdx;
        _suppressComboEvents = false;
    }

    private string? GetOverride(string archive, string fmgName, string idKey)
    {
        var map = _overrides.GetArchiveMap(archive);
        if (map.TryGetValue(fmgName, out var idMap) && idMap.TryGetValue(idKey, out string? val))
            return val;
        return null;
    }

    private void SetOverride(string archive, string fmgName, string idKey, string? newText)
    {
        var map = _overrides.GetArchiveMap(archive);
        if (newText is null)
        {
            if (map.TryGetValue(fmgName, out var idMap))
            {
                idMap.Remove(idKey);
                if (idMap.Count == 0)
                    map.Remove(fmgName);
            }
        }
        else
        {
            if (!map.TryGetValue(fmgName, out var idMap))
            {
                idMap = new Dictionary<string, string>();
                map[fmgName] = idMap;
            }
            idMap[idKey] = newText;
        }

        if (_entryMap.TryGetValue((archive, fmgName, idKey), out var rec))
        {
            rec.SearchBlob = TextMetadata.NormalizeSearch($"{rec.IdKey} {rec.LinkedName} {rec.SourceLabel} {rec.OrigText} {newText ?? ""}");
        }
    }

    private void UpdateEditedCounter()
    {
        _onlyEditedChk.Text = string.Format(UiStrings.T(UiLang, "OnlyEdited"), _overrides.CountAll());
        _onlyConflictsChk.Text = string.Format(UiStrings.T(UiLang, "OnlyConflicts"), _conflicts.Count);
    }

    private void UpdateStatusBar()
    {
        if (_allEntries.Count > 0)
        {
            _statusLbl.Text = string.Format(
                UiStrings.T(UiLang, "StatusFormat"),
                _filteredEntries.Count,
                _allEntries.Count,
                _overrides.CountAll(),
                _loadedSourcesDesc);
        }
    }

    private void ApplyFilter()
    {
        string q = TextMetadata.NormalizeSearch(_searchBox.Text);
        string[] tokens = q.Length > 0 ? q.Split(' ', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();

        string? targetFmg = _categoryCombo.SelectedIndex > 0 && _categoryCombo.SelectedIndex - 1 < _presentFmgs.Count
            ? _presentFmgs[_categoryCombo.SelectedIndex - 1]
            : null;

        bool onlyEdited = _onlyEditedChk.Checked;
        bool onlyConflicts = _onlyConflictsChk.Checked;
        bool hideInfusions = _hideInfusionsChk.Checked;
        bool hidePlaceholders = _hidePlaceholdersChk.Checked;

        var matches = new List<EntryRecord>(Math.Min(_allEntries.Count, 2048));
        foreach (var rec in _allEntries)
        {
            if (targetFmg is not null && !string.Equals(rec.FmgName, targetFmg, StringComparison.OrdinalIgnoreCase))
                continue;

            bool isEdited = GetOverride(rec.Archive, rec.FmgName, rec.IdKey) is not null;
            if (onlyEdited && !isEdited)
                continue;
            if (onlyConflicts && rec.Conflict is null)
                continue;
            if (hideInfusions && rec.IsInfusionDuplicate && !isEdited && rec.Conflict is null)
                continue;
            if (hidePlaceholders && rec.IsPlaceholder && !isEdited && rec.Conflict is null)
                continue;

            if (tokens.Length > 0)
            {
                bool allMatch = true;
                foreach (string tok in tokens)
                {
                    if (!rec.SearchBlob.Contains(tok, StringComparison.Ordinal))
                    {
                        allMatch = false;
                        break;
                    }
                }
                if (!allMatch)
                    continue;
            }
            matches.Add(rec);
        }

        _filteredEntries = matches;
        _listView.VirtualListSize = _filteredEntries.Count;
        _listView.Invalidate();
        UpdateStatusBar();
    }

    private void OnRetrieveVirtualItem(object? sender, RetrieveVirtualItemEventArgs e)
    {
        if (e.ItemIndex < 0 || e.ItemIndex >= _filteredEntries.Count)
            return;

        EntryRecord rec = _filteredEntries[e.ItemIndex];
        string? ov = GetOverride(rec.Archive, rec.FmgName, rec.IdKey);
        bool isEdited = ov is not null;
        string displayTxt = (ov ?? rec.OrigText).Replace("\r\n", " ").Replace("\n", " ↵ ");
        if (rec.InfusionCopyCount > 0)
            displayTxt = $"[+{rec.InfusionCopyCount}] {displayTxt}";
        if (displayTxt.Length > 220)
            displayTxt = displayTxt[..220];

        string badge = isEdited ? "★" : (rec.Conflict is not null ? "!" : "");
        var item = new ListViewItem(badge);
        item.SubItems.Add(TextMetadata.GetFmgLabel(rec.FmgName, UiLang));
        item.SubItems.Add(rec.IdKey);
        item.SubItems.Add(rec.LinkedName);
        item.SubItems.Add(displayTxt);
        if (isEdited)
            item.ForeColor = DarkTheme.FgEdited;
        else if (rec.Conflict is not null)
            item.ForeColor = DarkTheme.FgConflict;
        e.Item = item;
    }

    private void OnListSelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_listView.SelectedIndices.Count == 0)
            return;
        int idx = _listView.SelectedIndices[0];
        if (idx < 0 || idx >= _filteredEntries.Count)
            return;

        var rec = _filteredEntries[idx];
        if (rec.Key == _selectedKey)
            return;
        if (!ConfirmDiscardUnsaved())
            return;
        LoadEntryIntoEditor(rec.Key);
    }

    private void SelectEntryByKey((string Archive, string FmgName, string IdKey) key)
    {
        if (key == _selectedKey)
            return;
        if (!ConfirmDiscardUnsaved())
            return;

        if (_entryMap.TryGetValue(key, out var rec))
        {
            int idx = _filteredEntries.IndexOf(rec);
            if (idx >= 0)
            {
                _listView.SelectedIndices.Clear();
                _listView.SelectedIndices.Add(idx);
                _listView.EnsureVisible(idx);
            }
            LoadEntryIntoEditor(key);
        }
    }

    private void UpdateEntryHeaderAndConflict(EntryRecord rec)
    {
        string title = $"{TextMetadata.GetFmgLabel(rec.FmgName, UiLang)} ({rec.FmgName}) • ID {rec.IdKey}";
        if (!string.IsNullOrEmpty(rec.LinkedName))
            title += $" — {rec.LinkedName}";
        if (!string.IsNullOrEmpty(rec.SourceLabel) && !string.Equals(rec.SourceLabel, "Vanilla", StringComparison.OrdinalIgnoreCase))
            title += $"  [{rec.SourceLabel}]";
        _headerLbl.Text = title;

        if (rec.Conflict is not null)
        {
            _conflictInfoLbl.Text = string.Format(
                UiStrings.T(UiLang, "ConflictBanner"),
                rec.Conflict.PreviousMod,
                rec.Conflict.WinnerMod);
            _conflictInfoLbl.Visible = true;
        }
        else
        {
            _conflictInfoLbl.Text = "";
            _conflictInfoLbl.Visible = false;
        }
    }

    private void LoadEntryIntoEditor((string Archive, string FmgName, string IdKey) key)
    {
        if (!_entryMap.TryGetValue(key, out var rec))
            return;
        _selectedKey = key;

        UpdateEntryHeaderAndConflict(rec);
        RefreshRelatedTabs(rec);

        _origBox.Text = rec.OrigText.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

        string? saved = GetOverride(rec.Archive, rec.FmgName, rec.IdKey);
        string initVal = (saved ?? rec.OrigText).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

        _suppressDirty = true;
        _editBox.Text = initVal;
        _suppressDirty = false;

        _dirtyEditor = false;
        _dirtyLbl.Text = saved is not null ? UiStrings.T(UiLang, "Saved") : "";
        RefreshTagWarning();

        _currentSiblings = _sameTextGroups.TryGetValue((rec.Archive, rec.FmgName, rec.OrigText), out var sibs)
            ? new List<string>(sibs)
            : new List<string> { rec.IdKey };

        int otherCount = _currentSiblings.Count - 1;
        if (otherCount > 0)
        {
            _syncCopiesChk.Text = string.Format(UiStrings.T(UiLang, "SyncCopies"), otherCount);
            bool sameWeaponGroup = rec.Archive != SeamlessCoopLocale.ArchiveKey &&
                                   rec.FmgName.StartsWith("Weapon", StringComparison.OrdinalIgnoreCase) &&
                                   _currentSiblings.All(s => int.TryParse(s, out int stid) && stid / 10000 == rec.Tid / 10000);
            _syncCopiesChk.Checked = sameWeaponGroup;
            _syncCopiesChk.Visible = true;
        }
        else
        {
            _syncCopiesChk.Checked = false;
            _syncCopiesChk.Visible = false;
        }
    }

    private void RefreshRelatedTabs(EntryRecord rec)
    {
        _relatedPanel.Controls.Clear();
        if (rec.Archive == SeamlessCoopLocale.ArchiveKey)
        {
            var (stem, _) = SeamlessCoopLocale.ParseItemKey(rec.IdKey);
            if (stem is not null)
            {
                bool any = false;
                foreach (var (prefix, tabKey) in new[]
                {
                    ("MODGOODSNAME_", "Name"),
                    ("MODGOODSINFO_", "Info"),
                    ("MODGOODSDESC_", "Description"),
                })
                {
                    string targetIdKey = prefix + stem;
                    if (!_entryMap.TryGetValue((SeamlessCoopLocale.ArchiveKey, SeamlessCoopLocale.ItemsCategory, targetIdKey), out var targetRec))
                        continue;
                    any = true;
                    var btn = new Button
                    {
                        Text = UiStrings.GetTabLabel(tabKey, UiLang),
                        UseMnemonic = false,
                        AutoSize = true,
                        Margin = new Padding(0, 0, 6, 0),
                    };
                    DarkTheme.StyleButton(btn, accent: targetRec.Key == rec.Key);
                    var targetKey = targetRec.Key;
                    btn.Click += (_, _) => SelectEntryByKey(targetKey);
                    _relatedPanel.Controls.Add(btn);
                }
                _relatedPanel.Visible = any;
            }
            else
            {
                _relatedPanel.Visible = false;
            }
            return;
        }

        string? family = TextMetadata.GetFamilyForFmg(rec.FmgName);
        if (family is not null && TextMetadata.PairedFamilies.TryGetValue(family, out var famInfo))
        {
            var (_, dlcSuffix) = TextMetadata.SplitDlcSuffix(rec.FmgName);
            bool any = false;
            foreach (var (tabBaseFmg, tabKey) in famInfo.Tabs)
            {
                string tabDlcFmg = TextMetadata.ApplyDlcSuffix(tabBaseFmg, dlcSuffix);
                if (!TryFindTargetRec(rec.Archive, tabDlcFmg, rec.Tid, out var targetRec) &&
                    !string.Equals(tabDlcFmg, tabBaseFmg, StringComparison.OrdinalIgnoreCase))
                {
                    TryFindTargetRec(rec.Archive, tabBaseFmg, rec.Tid, out targetRec);
                }

                if (targetRec is null)
                    continue;
                any = true;
                var btn = new Button
                {
                    Text = UiStrings.GetTabLabel(tabKey, UiLang),
                    UseMnemonic = false,
                    AutoSize = true,
                    Margin = new Padding(0, 0, 6, 0),
                };
                DarkTheme.StyleButton(btn, accent: targetRec.Key == rec.Key);
                var targetKey = targetRec.Key;
                btn.Click += (_, _) => SelectEntryByKey(targetKey);
                _relatedPanel.Controls.Add(btn);
            }
            _relatedPanel.Visible = any;
        }
        else
        {
            _relatedPanel.Visible = false;
        }
    }

    private bool TryFindTargetRec(string archive, string fmgName, int tid, out EntryRecord? targetRec)
    {
        if (_entryMap.TryGetValue((archive, fmgName, tid.ToString()), out targetRec))
            return true;
        if (tid % 10000 != 0 && _entryMap.TryGetValue((archive, fmgName, ((tid / 10000) * 10000).ToString()), out targetRec))
            return true;
        targetRec = null;
        return false;
    }

    private void OnEditBoxChanged(object? sender, EventArgs e)
    {
        if (_suppressDirty || _selectedKey is null)
            return;
        _dirtyEditor = true;
        _dirtyLbl.Text = UiStrings.T(UiLang, "Unsaved");
        RefreshTagWarning();
    }

    private void RefreshTagWarning()
    {
        if (_selectedKey is null || !_entryMap.TryGetValue(_selectedKey.Value, out var rec))
        {
            _tagWarnLbl.Text = "";
            return;
        }

        string cur = _editBox.Text.Replace("\r\n", "\n");
        var report = TextValidator.Validate(rec.OrigText, cur, UiLang, checkBracePlaceholders: rec.Archive == SeamlessCoopLocale.ArchiveKey);
        _tagWarnLbl.ForeColor = report.HasCrashRisk ? DarkTheme.FgError : DarkTheme.FgWarn;
        _tagWarnLbl.Text = string.Join(" | ", report.Issues.Select(i => i.Message));
    }

    private void SaveCurrentEntry()
    {
        if (_selectedKey is null || !_entryMap.TryGetValue(_selectedKey.Value, out var rec))
            return;

        string newVal = _editBox.Text.Replace("\r\n", "\n");
        var targets = _syncCopiesChk.Checked && _currentSiblings.Count > 1
            ? _currentSiblings
            : new List<string> { rec.IdKey };

        foreach (string idKey in targets)
        {
            string orig = _entryMap.TryGetValue((rec.Archive, rec.FmgName, idKey), out var tr) ? tr.OrigText : rec.OrigText;
            SetOverride(rec.Archive, rec.FmgName, idKey, newVal == orig ? null : newVal);
        }

        ModProject.SaveOverrides(_cfg.Language, _overrides);
        _dirtyEditor = false;
        _hasUnbuiltChanges = true;
        UpdateBuildButtonText();
        bool editedNow = GetOverride(rec.Archive, rec.FmgName, rec.IdKey) is not null;
        _dirtyLbl.Text = editedNow ? UiStrings.T(UiLang, "Saved") : UiStrings.T(UiLang, "ResetDone");
        UpdateEditedCounter();
        UpdateStatusBar();
        _listView.Invalidate();
    }

    private void InsertOriginalToEdit()
    {
        if (_selectedKey is null || !_entryMap.TryGetValue(_selectedKey.Value, out var rec))
            return;
        _editBox.Text = rec.OrigText.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
    }

    private void ResetCurrentEntry()
    {
        if (_selectedKey is null || !_entryMap.TryGetValue(_selectedKey.Value, out var rec))
            return;

        var targets = _syncCopiesChk.Checked && _currentSiblings.Count > 1
            ? _currentSiblings
            : new List<string> { rec.IdKey };

        foreach (string idKey in targets)
            SetOverride(rec.Archive, rec.FmgName, idKey, null);

        ModProject.SaveOverrides(_cfg.Language, _overrides);

        _suppressDirty = true;
        _editBox.Text = rec.OrigText.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        _suppressDirty = false;
        _dirtyEditor = false;
        _hasUnbuiltChanges = true;
        UpdateBuildButtonText();
        _dirtyLbl.Text = "";
        RefreshTagWarning();
        UpdateEditedCounter();
        UpdateStatusBar();
        _listView.Invalidate();
    }

    private bool ConfirmDiscardUnsaved()
    {
        if (!_dirtyEditor || _selectedKey is null)
            return true;
        DialogResult res = MessageBox.Show(
            this,
            UiStrings.T(UiLang, "UnsavedPrompt"),
            UiStrings.T(UiLang, "UnsavedTitle"),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);
        if (res == DialogResult.Cancel)
            return false;
        if (res == DialogResult.Yes)
            SaveCurrentEntry();
        return true;
    }

    private void UpdateBuildButtonText()
    {
        string baseText = UiStrings.T(UiLang, "BuildMod");
        _buildBtn.Text = _hasUnbuiltChanges ? $"● {baseText}" : baseText;
    }

    private bool ConfirmUnbuiltChanges()
    {
        if (!_hasUnbuiltChanges)
            return true;

        DialogResult res = MessageBox.Show(
            this,
            UiStrings.T(UiLang, "UnbuiltPrompt"),
            UiStrings.T(UiLang, "UnbuiltTitle"),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (res == DialogResult.Cancel)
            return false;
        if (res == DialogResult.Yes)
            return BuildMod();

        _hasUnbuiltChanges = false;
        UpdateBuildButtonText();
        return true;
    }

    private bool BuildMod()
    {
        if (!ConfirmDiscardUnsaved())
            return false;

        var crashRisks = CollectBuildCrashRisks();
        if (crashRisks.Count > 0)
        {
            string preview = string.Join(Environment.NewLine, crashRisks.Take(6));
            if (crashRisks.Count > 6)
                preview += $"{Environment.NewLine}... (+{crashRisks.Count - 6})";
            string prompt = string.Format(UiStrings.T(UiLang, "BuildSafetyPrompt"), crashRisks.Count, preview);
            DialogResult safetyRes = MessageBox.Show(
                this,
                prompt,
                UiStrings.T(UiLang, "BuildSafetyTitle"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (safetyRes != DialogResult.Yes)
                return false;
        }

        _statusLbl.Text = UiStrings.T(UiLang, "Building");
        Cursor = Cursors.WaitCursor;
        try
        {
            var results = ModProject.BuildMod(_cfg, _overrides, _bhd5, _oodle, preloadedMerged: _mergedArchives, preloadedSeamless: _seamlessLocale);
            _hasUnbuiltChanges = false;
            UpdateBuildButtonText();
            string outDir = Path.GetDirectoryName(results[0].OutputPath) ?? ModProject.ResolveOutputDir(_cfg);
            var lines = new List<string> { string.Format(UiStrings.T(UiLang, "BuildSuccessHeader"), outDir) };
            foreach (var r in results)
            {
                string label = r.ArchiveKey == SeamlessCoopLocale.ArchiveKey ? r.OutputPath : Path.GetFileName(r.OutputPath);
                lines.Add($"• {label}: {r.AppliedCount} edit(s) [{r.SourceAlgo} -> {r.OutputAlgo}]");
            }
            _statusLbl.Text = outDir;
            MessageBox.Show(this, string.Join(Environment.NewLine, lines), UiStrings.T(UiLang, "BuildSuccessTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }
        catch (Exception ex)
        {
            _statusLbl.Text = ex.Message;
            MessageBox.Show(this, ex.Message, UiStrings.T(UiLang, "BuildErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private List<string> CollectBuildCrashRisks()
    {
        var list = new List<string>();
        foreach (string archKey in new[] { "item", "menu", SeamlessCoopLocale.ArchiveKey })
        {
            bool isSeamless = archKey == SeamlessCoopLocale.ArchiveKey;
            foreach (var (fmgName, idMap) in _overrides.GetArchiveMap(archKey))
            {
                foreach (var (idKey, ovText) in idMap)
                {
                    if (!_entryMap.TryGetValue((archKey, fmgName, idKey), out var rec))
                        continue;
                    var report = TextValidator.Validate(rec.OrigText, ovText, UiLang, checkBracePlaceholders: isSeamless);
                    foreach (var issue in report.Issues)
                    {
                        if (issue.Severity == ValidationSeverity.CrashRisk)
                            list.Add($"• {fmgName} #{idKey}: {issue.Message}");
                    }
                }
            }
        }
        return list;
    }

    private void OpenOutputFolder()
    {
        string outDir = ModProject.ResolveOutputDir(_cfg);
        Directory.CreateDirectory(outDir);
        Process.Start(new ProcessStartInfo { FileName = outDir, UseShellExecute = true });
    }

    private async Task CheckForUpdatesAsync(bool silentIfUpToDate)
    {
        if (_isUpdating)
            return;

        _checkUpdatesBtn.Enabled = false;
        try
        {
            UpdateInfo? info = await UpdateService.CheckLatestReleaseAsync();
            if (IsDisposed || !IsHandleCreated)
                return;

            if (info is null || !UpdateService.IsVersionNewer(info.TagName, UpdateService.CurrentVersion))
            {
                if (!silentIfUpToDate)
                {
                    MessageBox.Show(
                        this,
                        string.Format(UiStrings.T(UiLang, "UpdateUpToDateMsg"), UpdateService.CurrentVersionString),
                        UiStrings.T(UiLang, "UpdateUpToDateTitle"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                return;
            }

            string notes = (info.ReleaseNotes ?? "").Trim();
            if (notes.Length > 400)
                notes = notes[..400] + "...";

            string prompt = string.Format(
                UiStrings.T(UiLang, "UpdateAvailablePrompt"),
                UpdateService.CurrentVersionString,
                info.TagName,
                notes);

            DialogResult answer = MessageBox.Show(
                this,
                prompt,
                UiStrings.T(UiLang, "UpdateAvailableTitle"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (answer != DialogResult.Yes)
                return;
            if (!ConfirmDiscardUnsaved())
                return;

            _isUpdating = true;
            _buildBtn.Enabled = false;
            _settingsBtn.Enabled = false;
            Cursor = Cursors.WaitCursor;
            _statusLbl.Text = UiStrings.T(UiLang, "UpdatingStatus");

            var progress = new Progress<string>(msg =>
            {
                if (!IsDisposed)
                    _statusLbl.Text = msg;
            });

            await UpdateService.DownloadAndLaunchUpdaterAsync(info, UiLang, progress);
            Application.Exit();
        }
        catch (Exception ex)
        {
            _isUpdating = false;
            if (!silentIfUpToDate && !IsDisposed)
            {
                MessageBox.Show(
                    this,
                    ex.Message,
                    UiStrings.T(UiLang, "UpdateErrorTitle"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        finally
        {
            if (!IsDisposed && !_isUpdating)
            {
                _checkUpdatesBtn.Enabled = true;
                _buildBtn.Enabled = true;
                _settingsBtn.Enabled = true;
                Cursor = Cursors.Default;
            }
        }
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_isUpdating)
            return;
        if (!ConfirmDiscardUnsaved() || !ConfirmUnbuiltChanges())
            e.Cancel = true;
    }

    private static void EnableDoubleBuffering(Control ctrl)
    {
        PropertyInfo? prop = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
        prop?.SetValue(ctrl, true);
    }
}
