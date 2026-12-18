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
        public bool IsCustomEntry { get; init; }
        public int InfusionCopyCount { get; set; }
        public string BaseSearchBlob { get; init; } = "";
        public string SearchBlob { get; set; } = "";
        public (string Archive, string FmgName, string IdKey) Key => (Archive, FmgName, IdKey);
    }

    private readonly AppConfig _cfg;
    private string _activeProfileId;
    private OverridesDocument _overrides;
    private Bhd5Reader? _bhd5;
    private OodleNative? _oodle;
    private LoadedSeamlessLocale? _seamlessLocale;
    private RegulationIndex? _regulation;
    private string _loadedSourcesDesc = "";
    private Dictionary<string, MergedArchive> _mergedArchives = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<(string Archive, string FmgName, string IdKey), MergeConflict> _conflicts = new();
    private Dictionary<(string Archive, string FmgName, string IdKey), string> _referenceMap = new();
    private readonly EditHistory _history = new();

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

    // Menu Strip
    private readonly MenuStrip _menuStrip = new();
    private readonly ToolStripMenuItem _fileMenu = new();
    private readonly ToolStripMenuItem _editMenu = new();
    private readonly ToolStripMenuItem _toolsMenu = new();
    private readonly ToolStripMenuItem _miImport = new();
    private readonly ToolStripMenuItem _miExport = new();
    private readonly ToolStripMenuItem _miBuild = new();
    private readonly ToolStripMenuItem _miOpenOut = new();
    private readonly ToolStripMenuItem _miProfiles = new();
    private readonly ToolStripMenuItem _miSettings = new();
    private readonly ToolStripMenuItem _miExit = new();
    private readonly ToolStripMenuItem _miSave = new();
    private readonly ToolStripMenuItem _miUndo = new();
    private readonly ToolStripMenuItem _miRedo = new();
    private readonly ToolStripMenuItem _miFindReplace = new();
    private readonly ToolStripMenuItem _miReviewDiff = new();
    private readonly ToolStripMenuItem _miAddEntry = new();
    private readonly ToolStripMenuItem _miDeleteEntry = new();
    private readonly ToolStripMenuItem _miResetEntry = new();
    private readonly ToolStripMenuItem _miRefLang = new();
    private readonly ToolStripMenuItem _miRefOff = new();
    private readonly List<(string Code, ToolStripMenuItem Item)> _refLangItems = new();
    private readonly ToolStripMenuItem _miImportMissing = new();
    private readonly ToolStripMenuItem _miRegInspector = new();
    private readonly ToolStripMenuItem _miExportDiag = new();
    private readonly ToolStripMenuItem _miCheckUpdates = new();

    // UI Controls
    private readonly Label _profileLbl = new();
    private readonly ComboBox _profileCombo = new();
    private readonly List<string> _profileIds = new();
    private readonly Button _newProfileBtn = new();
    private readonly Button _manageProfilesBtn = new();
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
    private readonly Label _paramInfoLbl = new();
    private readonly FlowLayoutPanel _relatedPanel = new();
    private readonly TableLayoutPanel _origHdrPanel = new();
    private readonly TableLayoutPanel _origSplitPanel = new();
    private readonly Label _origLbl = new();
    private readonly Label _refLbl = new();
    private readonly TextBox _origBox = new();
    private readonly TextBox _refBox = new();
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
        _activeProfileId = _cfg.ActiveProfile;
        _overrides = ModProject.LoadOverrides(_cfg.Language, _activeProfileId);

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
        DiagnosticLogger.Info("UI", $"MainForm initialized: lang={_cfg.Language}, uiLang={_cfg.UiLanguage}, refLang={(_cfg.ReferenceLanguage is { Length: > 0 } ? _cfg.ReferenceLanguage : "off")}, dpi={DeviceDpi}");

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
        BuildMenuStrip();

        // Top Toolbar Row 0 (Profiles + UI Lang + Settings), Row 1 (Search + Lang + Category), Row 2 (Filters + Build)
        var topContainer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 114,
            Padding = new Padding(10, 6, 10, 4),
            BackColor = DarkTheme.BgMain,
        };

        var topRows = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
        };
        topRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        topRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        topRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

        var row0 = new Panel { Dock = DockStyle.Fill };
        var profLeft = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
        };
        _profileLbl.AutoSize = true;
        _profileLbl.Margin = new Padding(0, 6, 6, 0);

        _profileCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _profileCombo.Width = 210;
        _profileCombo.Margin = new Padding(0, 2, 8, 0);
        DarkTheme.StyleCombo(_profileCombo);
        _profileCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressComboEvents || _profileCombo.SelectedIndex < 0 || _profileCombo.SelectedIndex >= _profileIds.Count)
                return;
            SwitchProfile(_profileIds[_profileCombo.SelectedIndex]);
        };

        _newProfileBtn.AutoSize = true;
        _newProfileBtn.UseMnemonic = false;
        _newProfileBtn.Margin = new Padding(0, 1, 6, 0);
        DarkTheme.StyleButton(_newProfileBtn);
        _newProfileBtn.Click += (_, _) => QuickCreateProfile();

        _manageProfilesBtn.AutoSize = true;
        _manageProfilesBtn.UseMnemonic = false;
        _manageProfilesBtn.Margin = new Padding(0, 1, 0, 0);
        DarkTheme.StyleButton(_manageProfilesBtn);
        _manageProfilesBtn.Click += (_, _) => OpenProfilesDialog();

        profLeft.Controls.Add(_profileLbl);
        profLeft.Controls.Add(_profileCombo);
        profLeft.Controls.Add(_newProfileBtn);
        profLeft.Controls.Add(_manageProfilesBtn);

        var profRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
        };

        var row1 = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 7,
        };
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Search lbl
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // Search box
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Clear
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Lang lbl
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 235)); // Lang combo
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Cat lbl
        row1.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240)); // Cat combo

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
        _uiLangCombo.Width = 148;
        _uiLangCombo.Margin = new Padding(0, 2, 8, 0);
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
            DiagnosticLogger.Action("UI", $"Switched UI language to {newUiLang}");
            ApplyUiLanguage();
        };

        _settingsBtn.AutoSize = true;
        _settingsBtn.UseMnemonic = false;
        _settingsBtn.Margin = new Padding(0, 1, 0, 0);
        DarkTheme.StyleButton(_settingsBtn);
        _settingsBtn.Click += async (_, _) =>
        {
            if (!ConfirmDiscardUnsaved()) return;
            using var dlg = new SettingsDialog(_cfg);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                DiagnosticLogger.Action("Settings", $"Saved settings: lang={_cfg.Language}, comp={_cfg.Compression}, gameDir={_cfg.GameDir}, modDir={_cfg.ModOverlayDir}, outDir={_cfg.OutputDir}");
                await ReloadArchivesAsync();
            }
        };

        profRight.Controls.Add(_uiLangCombo);
        profRight.Controls.Add(_settingsBtn);
        row0.Controls.Add(profLeft);
        row0.Controls.Add(profRight);

        row1.Controls.Add(_searchLbl, 0, 0);
        row1.Controls.Add(_searchBox, 1, 0);
        row1.Controls.Add(_clearSearchBtn, 2, 0);
        row1.Controls.Add(_langLbl, 3, 0);
        row1.Controls.Add(_gameLangCombo, 4, 0);
        row1.Controls.Add(_catLbl, 5, 0);
        row1.Controls.Add(_categoryCombo, 6, 0);

        var row2 = new Panel { Dock = DockStyle.Fill };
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

        topRows.Controls.Add(row0, 0, 0);
        topRows.Controls.Add(row1, 0, 1);
        topRows.Controls.Add(row2, 0, 2);
        topContainer.Controls.Add(topRows);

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
            RowCount = 11,
        };
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Header
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Conflict info
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Regulation param hint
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

        _paramInfoLbl.AutoSize = true;
        _paramInfoLbl.UseMnemonic = false;
        _paramInfoLbl.ForeColor = Color.FromArgb(139, 195, 224);
        _paramInfoLbl.Margin = new Padding(0, 2, 0, 4);
        _paramInfoLbl.MaximumSize = new Size(560, 0);
        _paramInfoLbl.Visible = false;

        _relatedPanel.AutoSize = true;
        _relatedPanel.Margin = new Padding(0, 6, 0, 6);
        _relatedPanel.Visible = false;

        _origHdrPanel.Dock = DockStyle.Fill;
        _origHdrPanel.AutoSize = true;
        _origHdrPanel.ColumnCount = 2;
        _origHdrPanel.RowCount = 1;
        _origHdrPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _origHdrPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 0));

        _origLbl.AutoSize = true;
        _origLbl.ForeColor = DarkTheme.FgMuted;
        _origLbl.Margin = new Padding(0, 2, 0, 2);

        _refLbl.AutoSize = true;
        _refLbl.UseMnemonic = false;
        _refLbl.ForeColor = DarkTheme.FgAccent;
        _refLbl.Margin = new Padding(8, 2, 0, 2);
        _refLbl.Visible = false;

        _origHdrPanel.Controls.Add(_origLbl, 0, 0);
        _origHdrPanel.Controls.Add(_refLbl, 1, 0);

        _origSplitPanel.Dock = DockStyle.Fill;
        _origSplitPanel.ColumnCount = 2;
        _origSplitPanel.RowCount = 1;
        _origSplitPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _origSplitPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 0));

        _origBox.Multiline = true;
        _origBox.ReadOnly = true;
        _origBox.ScrollBars = ScrollBars.Vertical;
        _origBox.Dock = DockStyle.Fill;
        DarkTheme.StyleTextBox(_origBox);
        _origBox.ForeColor = Color.FromArgb(201, 209, 217);

        _refBox.Multiline = true;
        _refBox.ReadOnly = true;
        _refBox.ScrollBars = ScrollBars.Vertical;
        _refBox.Dock = DockStyle.Fill;
        _refBox.Margin = new Padding(8, 0, 0, 0);
        _refBox.Visible = false;
        DarkTheme.StyleTextBox(_refBox);
        _refBox.ForeColor = Color.FromArgb(180, 206, 232);

        _origSplitPanel.Controls.Add(_origBox, 0, 0);
        _origSplitPanel.Controls.Add(_refBox, 1, 0);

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
        right.Controls.Add(_paramInfoLbl, 0, 2);
        right.Controls.Add(_relatedPanel, 0, 3);
        right.Controls.Add(_origHdrPanel, 0, 4);
        right.Controls.Add(_origSplitPanel, 0, 5);
        right.Controls.Add(editHdrPanel, 0, 6);
        right.Controls.Add(_tagWarnLbl, 0, 7);
        right.Controls.Add(_editBox, 0, 8);
        right.Controls.Add(_syncCopiesChk, 0, 9);
        right.Controls.Add(btnPanel, 0, 10);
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
        Controls.Add(_menuStrip);
        Controls.Add(statusBar);
        MainMenuStrip = _menuStrip;

        SelectGameLangInCombo(_cfg.Language);
        SelectUiLangInCombo(_cfg.UiLanguage);
    }

    private void BuildMenuStrip()
    {
        DarkTheme.StyleMenuStrip(_menuStrip);

        _miImport.Click += (_, _) => ImportEditsFile();
        _miExport.Click += (_, _) => ExportEditsFile();
        _miBuild.Click += (_, _) => BuildMod();
        _miOpenOut.Click += (_, _) => OpenOutputFolder();
        _miProfiles.Click += (_, _) => OpenProfilesDialog();
        _miSettings.Click += async (_, _) =>
        {
            if (!ConfirmDiscardUnsaved()) return;
            using var dlg = new SettingsDialog(_cfg);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                DiagnosticLogger.Action("Settings", $"Saved settings (menu): lang={_cfg.Language}, comp={_cfg.Compression}, gameDir={_cfg.GameDir}, modDir={_cfg.ModOverlayDir}, outDir={_cfg.OutputDir}");
                await ReloadArchivesAsync();
            }
        };
        _miExit.Click += (_, _) => Close();
        _fileMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            _miImport, _miExport, new ToolStripSeparator(), _miBuild, _miOpenOut, _miProfiles, _miSettings, new ToolStripSeparator(), _miExit,
        });

        _miSave.Click += (_, _) => SaveCurrentEntry();
        _miUndo.Click += (_, _) => UndoEdit();
        _miRedo.Click += (_, _) => RedoEdit();
        _miFindReplace.Click += (_, _) => OpenFindReplaceDialog();
        _miReviewDiff.Click += (_, _) => OpenDiffReviewDialog();
        _miAddEntry.Click += (_, _) => OpenAddEntryDialog();
        _miDeleteEntry.Click += (_, _) => DeleteCurrentEntry();
        _miResetEntry.Click += (_, _) => ResetCurrentEntry();
        _editMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            _miSave, new ToolStripSeparator(), _miUndo, _miRedo, new ToolStripSeparator(),
            _miFindReplace, _miReviewDiff, new ToolStripSeparator(), _miAddEntry, _miDeleteEntry, _miResetEntry,
        });

        _miRefOff.Click += async (_, _) => await SetReferenceLanguageAsync("");
        _miRefLang.DropDownItems.Add(_miRefOff);
        _miRefLang.DropDownItems.Add(new ToolStripSeparator());
        foreach (var l in TextMetadata.Languages)
        {
            string code = l.Code;
            var item = new ToolStripMenuItem(l.DisplayName);
            item.Click += async (_, _) => await SetReferenceLanguageAsync(code);
            _refLangItems.Add((code, item));
            _miRefLang.DropDownItems.Add(item);
        }
        _miImportMissing.Click += async (_, _) => await ImportMissingFromEnglishAsync();
        _miRegInspector.Click += (_, _) => OpenRegulationInspectorDialog();
        _miExportDiag.Click += (_, _) => ExportDiagnosticReport();
        _miCheckUpdates.Click += async (_, _) => await CheckForUpdatesAsync(silentIfUpToDate: false);
        _toolsMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            _miRefLang, _miImportMissing, _miRegInspector, new ToolStripSeparator(), _miExportDiag, _miCheckUpdates,
        });

        _menuStrip.Items.AddRange(new ToolStripItem[] { _fileMenu, _editMenu, _toolsMenu });
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.S))
        {
            SaveCurrentEntry();
            return true;
        }
        if (keyData == (Keys.Control | Keys.B))
        {
            BuildMod();
            return true;
        }
        if (keyData == (Keys.Control | Keys.F))
        {
            _searchBox.Focus();
            _searchBox.SelectAll();
            return true;
        }
        if (keyData == (Keys.Control | Keys.H))
        {
            OpenFindReplaceDialog();
            return true;
        }
        if (keyData == (Keys.Control | Keys.D))
        {
            OpenDiffReviewDialog();
            return true;
        }
        if (keyData == (Keys.Control | Keys.N))
        {
            OpenAddEntryDialog();
            return true;
        }
        if (keyData == (Keys.Control | Keys.Z) && ActiveControl is not TextBox { ReadOnly: false })
        {
            UndoEdit();
            return true;
        }
        if (keyData == (Keys.Control | Keys.Y) && ActiveControl is not TextBox { ReadOnly: false })
        {
            RedoEdit();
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
        _profileLbl.Text = UiStrings.T(UiLang, "ProfileLbl");
        _newProfileBtn.Text = UiStrings.T(UiLang, "ProfileNewBtn");
        _manageProfilesBtn.Text = UiStrings.T(UiLang, "ProfileManageBtn");
        RefreshProfileCombo();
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

        ApplyMenuLanguage();
        ApplyReferenceLayout();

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
        DiagnosticLogger.Action("UI", $"Switched game text language to {newLang}");
        _overrides = ModProject.LoadOverrides(newLang, _activeProfileId);
        await ReloadArchivesAsync();
    }

    private async Task ReloadArchivesAsync()
    {
        if (_isLoading)
            return;
        _isLoading = true;
        _buildBtn.Enabled = false;
        _statusLbl.Text = UiStrings.T(UiLang, "Loading");
        var sw = Stopwatch.StartNew();
        DiagnosticLogger.Info("Load", $"ReloadArchivesAsync started for lang={_cfg.Language}");

        try
        {
            var result = await Task.Run(() => BuildIndexData());
            _bhd5 = result.Bhd5;
            _oodle = result.Oodle;
            _seamlessLocale = result.SeamlessLocale;
            _regulation = result.Regulation;
            _mergedArchives = result.MergedArchives;
            _conflicts = result.Conflicts;
            _referenceMap = result.ReferenceMap;
            _allEntries = result.Entries;
            _entryMap = result.EntryMap;
            _sameTextGroups = result.SameTextGroups;
            _presentFmgs = result.PresentFmgs;
            _loadedSourcesDesc = result.SourcesDesc;
            _history.Clear();
            DiagnosticLogger.Info("Load", $"ReloadArchivesAsync finished in {sw.ElapsedMilliseconds}ms: entries={_allEntries.Count}, conflicts={_conflicts.Count}, sources={_loadedSourcesDesc}");

            _selectedKey = null;
            _dirtyEditor = false;
            _dirtyLbl.Text = "";
            _headerLbl.Text = UiStrings.T(UiLang, "SelectHint");
            _conflictInfoLbl.Visible = false;
            _paramInfoLbl.Visible = false;
            _origBox.Text = "";
            _refBox.Text = "";
            _suppressDirty = true;
            _editBox.Text = "";
            _suppressDirty = false;
            _relatedPanel.Visible = false;
            _syncCopiesChk.Visible = false;

            if (_conflicts.Count == 0)
                _onlyConflictsChk.Checked = false;
            _onlyConflictsChk.Visible = _conflicts.Count > 0;

            ApplyReferenceLayout();
            RefreshCategoryCombo();
            UpdateEditedCounter();
            UpdateUndoRedoMenus();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Load", "ReloadArchivesAsync failed", ex);
            _statusLbl.Text = ex.Message;
            MessageBox.Show(
                this,
                ex.Message + Environment.NewLine + Environment.NewLine + UiStrings.T(UiLang, "DiagErrorHint"),
                UiStrings.T(UiLang, "LoadErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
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
        RegulationIndex? Regulation,
        Dictionary<string, MergedArchive> MergedArchives,
        Dictionary<(string, string, string), MergeConflict> Conflicts,
        Dictionary<(string, string, string), string> ReferenceMap,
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

        RegulationIndex? regulation = RegulationReader.TryLoad(_cfg.ModOverlayDir, gameDir, oodle);
        if (regulation is not null)
            layerOrder.Add(regulation.SourceLabel);

        string? ResolveAnyFmgName(string baseFmgName, int tid)
        {
            if (mergedArchives.TryGetValue("item", out var itemArch))
            {
                foreach (string suffix in new[] { "_dlc02", "_dlc01", "" })
                {
                    string cand = TextMetadata.ApplyDlcSuffix(baseFmgName, suffix);
                    if (itemArch.Fmgs.TryGetValue(cand, out var tbl) && tbl.TryGetValue(tid, out string? txt) && !string.IsNullOrWhiteSpace(txt))
                        return txt;
                }
            }
            return null;
        }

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
                    ParamHintResult? regHint = regulation?.GetHint(fmgName, tid, ResolveAnyFmgName);
                    if (string.IsNullOrEmpty(linkedName) && !string.IsNullOrEmpty(regHint?.ShortLinkFallback))
                        linkedName = regHint.ShortLinkFallback;

                    string ov = GetOverride(archiveKey, fmgName, idKey) ?? "";
                    string baseBlob = TextMetadata.NormalizeSearch($"{idKey} {linkedName} {srcLabel} {regHint?.SearchTag} {orig}");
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
                        BaseSearchBlob = baseBlob,
                        SearchBlob = ov.Length == 0 ? baseBlob : TextMetadata.NormalizeSearch($"{baseBlob} {ov}"),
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
                string baseBlob = TextMetadata.NormalizeSearch($"{key} {linkedName} Seamless Co-op {orig}");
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
                    BaseSearchBlob = baseBlob,
                    SearchBlob = ov.Length == 0 ? baseBlob : TextMetadata.NormalizeSearch($"{baseBlob} {ov}"),
                };
                entries.Add(rec);
                entryMap[rec.Key] = rec;
            }
        }

        var refMap = TranslationHelper.LoadReferenceMap(_cfg, bhd5, oodle, _cfg.ReferenceLanguage, gameDir);

        // Materialize any custom/added/deleted override IDs not already present in base archives
        MaterializeCustomOverrides(entries, entryMap, presentSet);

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
        return (bhd5, oodle, seamlessLocale, regulation, mergedArchives, conflicts, refMap, entries, entryMap, sameTextGroups, orderedPresent, desc);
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

            bool isDeleted = _overrides.IsDeleted(rec.Archive, rec.FmgName, rec.IdKey);
            bool isEdited = isDeleted || GetOverride(rec.Archive, rec.FmgName, rec.IdKey) is not null;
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

        _listView.BeginUpdate();
        try
        {
            _listView.SelectedIndices.Clear();
            if (_listView.VirtualListSize > 0)
                _listView.VirtualListSize = 0;
            _filteredEntries = matches;
            _listView.VirtualListSize = _filteredEntries.Count;
            if (_filteredEntries.Count > 0 && _selectedKey is not null && _entryMap.TryGetValue(_selectedKey.Value, out var selRec))
            {
                int curIdx = _filteredEntries.IndexOf(selRec);
                if (curIdx >= 0)
                {
                    _listView.SelectedIndices.Add(curIdx);
                    _listView.EnsureVisible(curIdx);
                }
            }
        }
        finally
        {
            _listView.EndUpdate();
        }
        _listView.Invalidate();
        UpdateStatusBar();
    }

    private void OnRetrieveVirtualItem(object? sender, RetrieveVirtualItemEventArgs e)
    {
        if (e.ItemIndex < 0 || e.ItemIndex >= _filteredEntries.Count)
        {
            var empty = new ListViewItem("");
            empty.SubItems.Add("");
            empty.SubItems.Add("");
            empty.SubItems.Add("");
            empty.SubItems.Add("");
            e.Item = empty;
            return;
        }

        EntryRecord rec = _filteredEntries[e.ItemIndex];
        bool isDeleted = _overrides.IsDeleted(rec.Archive, rec.FmgName, rec.IdKey);
        string? ov = GetOverride(rec.Archive, rec.FmgName, rec.IdKey);
        bool isEdited = isDeleted || ov is not null;
        string rawDisplay = isDeleted ? $"[DELETED] {rec.OrigText}" : (ov ?? rec.OrigText);
        string displayTxt = rawDisplay.Replace("\r\n", " ").Replace("\n", " ↵ ");
        if (rec.InfusionCopyCount > 0)
            displayTxt = $"[+{rec.InfusionCopyCount}] {displayTxt}";
        if (displayTxt.Length > 220)
            displayTxt = displayTxt[..220];

        string badge = isDeleted ? "✕" : (isEdited ? "★" : (rec.Conflict is not null ? "!" : ""));
        var item = new ListViewItem(badge);
        item.SubItems.Add(TextMetadata.GetFmgLabel(rec.FmgName, UiLang));
        item.SubItems.Add(rec.IdKey);
        item.SubItems.Add(rec.LinkedName);
        item.SubItems.Add(displayTxt);
        if (isDeleted)
            item.ForeColor = DarkTheme.FgDeleted;
        else if (isEdited)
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
            _listView.SelectedIndices.Clear();
            if (idx >= 0)
            {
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

        ParamHintResult? regHint = (_regulation is not null && rec.Archive != SeamlessCoopLocale.ArchiveKey)
            ? _regulation.GetHint(rec.FmgName, rec.Tid, ResolveLiveEntryText)
            : null;
        if (regHint is not null)
        {
            _paramInfoLbl.Text = $"⚙ {UiStrings.T(UiLang, "RegBannerPrefix")} [{_regulation!.SourceLabel}]: {regHint.Summary}";
            _paramInfoLbl.Visible = true;
        }
        else
        {
            _paramInfoLbl.Text = "";
            _paramInfoLbl.Visible = false;
        }
    }

    private string? ResolveLiveEntryText(string baseFmgName, int tid)
    {
        string idKey = tid.ToString();
        foreach (string suffix in new[] { "_dlc02", "_dlc01", "" })
        {
            string cand = TextMetadata.ApplyDlcSuffix(baseFmgName, suffix);
            if (_entryMap.TryGetValue(("item", cand, idKey), out var rec))
            {
                string txt = GetOverride("item", cand, idKey) ?? rec.OrigText;
                if (!string.IsNullOrWhiteSpace(txt))
                    return txt;
            }
        }
        return null;
    }

    private void LoadEntryIntoEditor((string Archive, string FmgName, string IdKey) key)
    {
        if (!_entryMap.TryGetValue(key, out var rec))
            return;
        _selectedKey = key;

        UpdateEntryHeaderAndConflict(rec);
        RefreshRelatedTabs(rec);

        _origBox.Text = rec.OrigText.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        if (_referenceMap.Count > 0 && _referenceMap.TryGetValue(rec.Key, out string? refVal))
            _refBox.Text = refVal.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        else
            _refBox.Text = "";

        bool isDeleted = _overrides.IsDeleted(rec.Archive, rec.FmgName, rec.IdKey);
        string? saved = GetOverride(rec.Archive, rec.FmgName, rec.IdKey);
        string initVal = (saved ?? rec.OrigText).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

        _suppressDirty = true;
        _editBox.Text = initVal;
        _suppressDirty = false;

        _dirtyEditor = false;
        _dirtyLbl.Text = isDeleted ? "✕ [DELETED]" : (saved is not null ? UiStrings.T(UiLang, "Saved") : "");
        RefreshTagWarning();
        _miDeleteEntry.Enabled = rec.Archive != SeamlessCoopLocale.ArchiveKey;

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

        var atoms = new List<EditAtom>(targets.Count);
        foreach (string idKey in targets)
        {
            string orig = _entryMap.TryGetValue((rec.Archive, rec.FmgName, idKey), out var tr) ? tr.OrigText : rec.OrigText;
            bool isCustom = _entryMap.TryGetValue((rec.Archive, rec.FmgName, idKey), out var tr2) && tr2.IsCustomEntry;
            string? oldOv = GetOverride(rec.Archive, rec.FmgName, idKey);
            bool oldDel = _overrides.IsDeleted(rec.Archive, rec.FmgName, idKey);
            string? nextOv = (!isCustom && newVal == orig) ? null : newVal;
            if (oldOv != nextOv || oldDel)
                atoms.Add(new EditAtom(rec.Archive, rec.FmgName, idKey, oldOv, nextOv, oldDel, false));
        }

        if (atoms.Count > 0)
        {
            var batch = new EditBatch($"Save {rec.FmgName}#{rec.IdKey}", atoms);
            _history.Push(batch);
            ApplyEditBatch(batch, isUndo: false);
        }
        else
        {
            _dirtyEditor = false;
            _dirtyLbl.Text = GetOverride(rec.Archive, rec.FmgName, rec.IdKey) is not null ? UiStrings.T(UiLang, "Saved") : "";
        }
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

        var atoms = new List<EditAtom>(targets.Count);
        foreach (string idKey in targets)
        {
            string? oldOv = GetOverride(rec.Archive, rec.FmgName, idKey);
            bool oldDel = _overrides.IsDeleted(rec.Archive, rec.FmgName, idKey);
            if (oldOv is not null || oldDel)
                atoms.Add(new EditAtom(rec.Archive, rec.FmgName, idKey, oldOv, null, oldDel, false));
        }

        if (atoms.Count > 0)
        {
            var batch = new EditBatch($"Reset {rec.FmgName}#{rec.IdKey}", atoms);
            _history.Push(batch);
            ApplyEditBatch(batch, isUndo: false);
        }
        else
        {
            _suppressDirty = true;
            _editBox.Text = rec.OrigText.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            _suppressDirty = false;
            _dirtyEditor = false;
            _dirtyLbl.Text = "";
        }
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
            {
                DiagnosticLogger.Warn("Build", $"Build aborted by user after crash-risk warning ({crashRisks.Count} risk(s)).");
                return false;
            }
            DiagnosticLogger.Warn("Build", $"User chose to build despite {crashRisks.Count} crash-risk warning(s).");
        }

        _statusLbl.Text = UiStrings.T(UiLang, "Building");
        Cursor = Cursors.WaitCursor;
        var sw = Stopwatch.StartNew();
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
            DiagnosticLogger.Action("Build", $"Build succeeded in {sw.ElapsedMilliseconds}ms: archives={results.Count}, out={outDir}");
            _statusLbl.Text = outDir;
            MessageBox.Show(this, string.Join(Environment.NewLine, lines), UiStrings.T(UiLang, "BuildSuccessTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Build", "BuildMod failed", ex);
            _statusLbl.Text = ex.Message;
            MessageBox.Show(
                this,
                ex.Message + Environment.NewLine + Environment.NewLine + UiStrings.T(UiLang, "DiagErrorHint"),
                UiStrings.T(UiLang, "BuildErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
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
            DiagnosticLogger.Error("Update", "CheckForUpdatesAsync failed", ex);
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
        {
            e.Cancel = true;
            return;
        }
        DiagnosticLogger.Info("UI", "MainForm closing");
    }

    private static void EnableDoubleBuffering(Control ctrl)
    {
        PropertyInfo? prop = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
        prop?.SetValue(ctrl, true);
    }

    private void ApplyMenuLanguage()
    {
        _fileMenu.Text = UiStrings.T(UiLang, "MenuFile");
        _editMenu.Text = UiStrings.T(UiLang, "MenuEdit");
        _toolsMenu.Text = UiStrings.T(UiLang, "MenuTools");

        _miImport.Text = UiStrings.T(UiLang, "MenuImport");
        _miExport.Text = UiStrings.T(UiLang, "MenuExport");
        _miBuild.Text = $"{UiStrings.T(UiLang, "BuildMod")} (Ctrl+B)";
        _miOpenOut.Text = UiStrings.T(UiLang, "OpenOutput");
        _miProfiles.Text = UiStrings.T(UiLang, "MenuProfiles");
        _miSettings.Text = UiStrings.T(UiLang, "Settings");
        _miExit.Text = UiStrings.T(UiLang, "MenuExit");

        _miSave.Text = UiStrings.T(UiLang, "SaveBtn");
        _miUndo.Text = UiStrings.T(UiLang, "MenuUndo");
        _miRedo.Text = UiStrings.T(UiLang, "MenuRedo");
        _miFindReplace.Text = UiStrings.T(UiLang, "MenuFindReplace");
        _miReviewDiff.Text = UiStrings.T(UiLang, "MenuReviewDiff");
        _miAddEntry.Text = UiStrings.T(UiLang, "MenuAddEntry");
        _miDeleteEntry.Text = UiStrings.T(UiLang, "MenuDeleteEntry");
        _miResetEntry.Text = UiStrings.T(UiLang, "ResetBtn");

        _miRefLang.Text = UiStrings.T(UiLang, "MenuRefLang");
        _miRefOff.Text = UiStrings.T(UiLang, "MenuRefOff");
        _miImportMissing.Text = UiStrings.T(UiLang, "MenuImportMissing");
        _miRegInspector.Text = UiStrings.T(UiLang, "MenuRegInspector");
        _miExportDiag.Text = UiStrings.T(UiLang, "MenuExportDiag");
        _miCheckUpdates.Text = UiStrings.T(UiLang, "CheckUpdates");

        _miRefOff.Checked = string.IsNullOrWhiteSpace(_cfg.ReferenceLanguage);
        foreach (var (code, item) in _refLangItems)
            item.Checked = string.Equals(code, _cfg.ReferenceLanguage, StringComparison.OrdinalIgnoreCase);

        UpdateUndoRedoMenus();
    }

    private void UpdateUndoRedoMenus()
    {
        _miUndo.Enabled = _history.CanUndo;
        _miRedo.Enabled = _history.CanRedo;
    }

    private void ApplyReferenceLayout()
    {
        bool showRef = _referenceMap.Count > 0 && !string.IsNullOrWhiteSpace(_cfg.ReferenceLanguage);
        _refLbl.Visible = showRef;
        _refBox.Visible = showRef;
        if (showRef)
        {
            _refLbl.Text = string.Format(UiStrings.T(UiLang, "RefLabel"), _cfg.ReferenceLanguage);
            _origHdrPanel.ColumnStyles[0].Width = 50;
            _origHdrPanel.ColumnStyles[1].Width = 50;
            _origSplitPanel.ColumnStyles[0].Width = 50;
            _origSplitPanel.ColumnStyles[1].Width = 50;
        }
        else
        {
            _origHdrPanel.ColumnStyles[0].Width = 100;
            _origHdrPanel.ColumnStyles[1].Width = 0;
            _origSplitPanel.ColumnStyles[0].Width = 100;
            _origSplitPanel.ColumnStyles[1].Width = 0;
        }
    }

    private async Task SetReferenceLanguageAsync(string refLang)
    {
        if (string.Equals(_cfg.ReferenceLanguage, refLang, StringComparison.OrdinalIgnoreCase))
            return;

        _cfg.ReferenceLanguage = refLang;
        ModProject.SaveConfig(_cfg);
        DiagnosticLogger.Action("UI", $"Reference language set to: {(string.IsNullOrWhiteSpace(refLang) ? "(off)" : refLang)}");
        ApplyMenuLanguage();

        if (string.IsNullOrWhiteSpace(refLang))
        {
            _referenceMap.Clear();
            ApplyReferenceLayout();
            _refBox.Text = "";
            return;
        }

        _statusLbl.Text = UiStrings.T(UiLang, "Loading");
        Cursor = Cursors.WaitCursor;
        try
        {
            string? gameDir = GameLocator.FindGameDirectory(_cfg.GameDir);
            _referenceMap = await Task.Run(() =>
                TranslationHelper.LoadReferenceMap(_cfg, _bhd5, _oodle, refLang, gameDir));
            ApplyReferenceLayout();
            if (_selectedKey is not null && _entryMap.TryGetValue(_selectedKey.Value, out var rec))
            {
                _refBox.Text = _referenceMap.TryGetValue(rec.Key, out string? val)
                    ? val.Replace("\r\n", "\n").Replace("\n", Environment.NewLine)
                    : "";
            }
        }
        finally
        {
            Cursor = Cursors.Default;
            UpdateStatusBar();
        }
    }

    private void UndoEdit()
    {
        EditBatch? b = _history.PopUndo();
        if (b is not null)
            ApplyEditBatch(b, isUndo: true);
    }

    private void RedoEdit()
    {
        EditBatch? b = _history.PopRedo();
        if (b is not null)
            ApplyEditBatch(b, isUndo: false);
    }

    private void ApplyEditBatch(EditBatch batch, bool isUndo)
    {
        bool needListRefresh = false;
        (string Archive, string FmgName, string IdKey)? jumpTo = null;

        foreach (var atom in batch.Changes)
        {
            string? targetOv = isUndo ? atom.OldOverride : atom.NewOverride;
            bool targetDel = isUndo ? atom.OldDeleted : atom.NewDeleted;

            _overrides.SetDeleted(atom.Archive, atom.FmgName, atom.IdKey, targetDel);
            SetOverride(atom.Archive, atom.FmgName, atom.IdKey, targetOv);

            var key = (atom.Archive, atom.FmgName, atom.IdKey);
            if (_entryMap.TryGetValue(key, out var rec))
            {
                if (rec.IsCustomEntry && targetOv is null && !targetDel)
                {
                    _entryMap.Remove(key);
                    _allEntries.Remove(rec);
                    if (_selectedKey == key)
                        _selectedKey = null;
                    needListRefresh = true;
                }
            }
            else if (targetOv is not null || targetDel)
            {
                int tid = int.TryParse(atom.IdKey, out int parsedTid) ? parsedTid : _allEntries.Count + 1;
                var newRec = new EntryRecord
                {
                    Archive = atom.Archive,
                    FmgName = atom.FmgName,
                    Tid = tid,
                    IdKey = atom.IdKey,
                    OrigText = "",
                    LinkedName = "",
                    IsInfusionDuplicate = false,
                    IsPlaceholder = false,
                    SourceLabel = "Custom",
                    Conflict = null,
                    IsCustomEntry = true,
                    SearchBlob = TextMetadata.NormalizeSearch($"{atom.IdKey} Custom {targetOv ?? ""}"),
                };
                _allEntries.Add(newRec);
                _entryMap[key] = newRec;
                if (!_presentFmgs.Contains(atom.FmgName, StringComparer.OrdinalIgnoreCase))
                {
                    _presentFmgs.Add(atom.FmgName);
                    RefreshCategoryCombo();
                }
                needListRefresh = true;
            }
            jumpTo ??= key;
        }

        if (needListRefresh)
        {
            _allEntries.Sort((a, b) =>
            {
                int cmp = TextMetadata.GetFmgOrder(a.FmgName).CompareTo(TextMetadata.GetFmgOrder(b.FmgName));
                return cmp != 0 ? cmp : a.Tid.CompareTo(b.Tid);
            });
        }

        if (!string.IsNullOrEmpty(batch.Description))
            DiagnosticLogger.Action("Edit", $"{(isUndo ? "Undo" : "Apply")}: {batch.Description} (atoms={batch.Changes.Count})");

        ModProject.SaveOverrides(_cfg.Language, _overrides, _activeProfileId);
        _dirtyEditor = false;
        _hasUnbuiltChanges = true;
        UpdateBuildButtonText();
        UpdateEditedCounter();
        UpdateUndoRedoMenus();

        if (needListRefresh || _onlyEditedChk.Checked)
            ApplyFilter();
        else
        {
            UpdateStatusBar();
            _listView.Invalidate();
        }

        if (_selectedKey is not null && _entryMap.ContainsKey(_selectedKey.Value))
            LoadEntryIntoEditor(_selectedKey.Value);
        else if (jumpTo is not null && _entryMap.ContainsKey(jumpTo.Value))
            SelectEntryByKey(jumpTo.Value);
    }

    private void OpenFindReplaceDialog()
    {
        if (!ConfirmDiscardUnsaved())
            return;

        var filteredSet = new HashSet<(string Archive, string FmgName, string IdKey)>(_filteredEntries.Select(r => r.Key));
        var candidates = new List<FindReplaceCandidate>(_allEntries.Count);
        foreach (var rec in _allEntries)
        {
            if (_overrides.IsDeleted(rec.Archive, rec.FmgName, rec.IdKey))
                continue;
            string cur = GetOverride(rec.Archive, rec.FmgName, rec.IdKey) ?? rec.OrigText;
            candidates.Add(new FindReplaceCandidate(
                rec.Archive,
                rec.FmgName,
                rec.IdKey,
                rec.OrigText,
                cur,
                filteredSet.Contains(rec.Key)));
        }

        using var dlg = new FindReplaceDialog(candidates, UiLang);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.AppliedChanges.Count == 0)
            return;

        var atoms = new List<EditAtom>(dlg.AppliedChanges.Count);
        foreach (var ch in dlg.AppliedChanges)
        {
            var key = (ch.Archive, ch.FmgName, ch.IdKey);
            if (!_entryMap.TryGetValue(key, out var rec))
                continue;
            string? oldOv = GetOverride(ch.Archive, ch.FmgName, ch.IdKey);
            bool oldDel = _overrides.IsDeleted(ch.Archive, ch.FmgName, ch.IdKey);
            string? nextOv = (!rec.IsCustomEntry && ch.NewText == rec.OrigText) ? null : ch.NewText;
            atoms.Add(new EditAtom(ch.Archive, ch.FmgName, ch.IdKey, oldOv, nextOv, oldDel, false));
        }

        if (atoms.Count > 0)
        {
            var batch = new EditBatch($"Find & Replace ({atoms.Count})", atoms);
            _history.Push(batch);
            ApplyEditBatch(batch, isUndo: false);
        }
    }

    private void OpenAddEntryDialog()
    {
        if (!ConfirmDiscardUnsaved() || _allEntries.Count == 0)
            return;

        var categories = new List<AddEntryDialog.CategoryOption>();
        var seenFmg = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string fmg in _presentFmgs)
        {
            if (!seenFmg.Add(fmg)) continue;
            string arch = fmg.StartsWith("SeamlessCoop_", StringComparison.OrdinalIgnoreCase)
                ? SeamlessCoopLocale.ArchiveKey
                : (_allEntries.FirstOrDefault(e => string.Equals(e.FmgName, fmg, StringComparison.OrdinalIgnoreCase))?.Archive ?? "item");
            categories.Add(new AddEntryDialog.CategoryOption(arch, fmg, $"{TextMetadata.GetFmgLabel(fmg, UiLang)} ({fmg})"));
        }

        string? defArch = null;
        string? defFmg = null;
        string defId = "";
        string defText = "";
        if (_selectedKey is not null && _entryMap.TryGetValue(_selectedKey.Value, out var curRec))
        {
            defArch = curRec.Archive;
            defFmg = curRec.FmgName;
            defText = GetOverride(curRec.Archive, curRec.FmgName, curRec.IdKey) ?? curRec.OrigText;
            if (curRec.Archive != SeamlessCoopLocale.ArchiveKey)
            {
                int cand = curRec.Tid + 10000;
                while (_entryMap.ContainsKey((curRec.Archive, curRec.FmgName, cand.ToString())))
                    cand++;
                defId = cand.ToString();
            }
            else
            {
                defId = curRec.IdKey + "_CUSTOM";
            }
        }

        using var dlg = new AddEntryDialog(
            categories,
            defArch,
            defFmg,
            defId,
            defText,
            (arch, fmg, idKey) => _entryMap.TryGetValue((arch, fmg, idKey), out var ex) && !_overrides.IsDeleted(arch, fmg, idKey) && ex is not null,
            UiLang);

        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        var key = (dlg.SelectedArchive, dlg.SelectedFmgName, dlg.SelectedIdKey);
        string? oldOv = GetOverride(key.Item1, key.Item2, key.Item3);
        bool oldDel = _overrides.IsDeleted(key.Item1, key.Item2, key.Item3);
        var atom = new EditAtom(key.Item1, key.Item2, key.Item3, oldOv, dlg.InitialText, oldDel, false);
        var batch = new EditBatch($"Add {key.Item2}#{key.Item3}", new List<EditAtom> { atom });
        _history.Push(batch);
        ApplyEditBatch(batch, isUndo: false);
        SelectEntryByKey(key);
    }

    private void DeleteCurrentEntry()
    {
        if (_selectedKey is null || !_entryMap.TryGetValue(_selectedKey.Value, out var rec))
            return;
        if (rec.Archive == SeamlessCoopLocale.ArchiveKey)
            return;

        DialogResult res = MessageBox.Show(
            this,
            string.Format(UiStrings.T(UiLang, "DeleteConfirmMsg"), rec.FmgName, rec.IdKey),
            UiStrings.T(UiLang, "DeleteConfirmTitle"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (res != DialogResult.Yes)
            return;

        string? oldOv = GetOverride(rec.Archive, rec.FmgName, rec.IdKey);
        bool oldDel = _overrides.IsDeleted(rec.Archive, rec.FmgName, rec.IdKey);
        var atom = new EditAtom(rec.Archive, rec.FmgName, rec.IdKey, oldOv, null, oldDel, !rec.IsCustomEntry);
        var batch = new EditBatch($"Delete {rec.FmgName}#{rec.IdKey}", new List<EditAtom> { atom });
        _history.Push(batch);
        ApplyEditBatch(batch, isUndo: false);
    }

    private void OpenDiffReviewDialog()
    {
        if (!ConfirmDiscardUnsaved())
            return;

        List<DiffEntryItem> BuildDiffItems()
        {
            var items = new List<DiffEntryItem>();
            foreach (string arch in new[] { "item", "menu", SeamlessCoopLocale.ArchiveKey })
            {
                foreach (var (fmgName, idMap) in _overrides.GetArchiveMap(arch))
                {
                    foreach (var (idKey, ovText) in idMap)
                    {
                        bool hasBase = _entryMap.TryGetValue((arch, fmgName, idKey), out var rec) && !rec.IsCustomEntry;
                        items.Add(new DiffEntryItem(
                            hasBase ? "Edit" : "New",
                            arch,
                            fmgName,
                            idKey,
                            rec?.OrigText ?? "",
                            ovText,
                            false));
                    }
                }
                if (_overrides.Deleted.TryGetValue(arch, out var delArch))
                {
                    foreach (var (fmgName, delIds) in delArch)
                    {
                        foreach (string idKey in delIds)
                        {
                            _entryMap.TryGetValue((arch, fmgName, idKey), out var rec);
                            items.Add(new DiffEntryItem(
                                "Deleted",
                                arch,
                                fmgName,
                                idKey,
                                rec?.OrigText ?? "",
                                "",
                                true));
                        }
                    }
                }
            }
            return items;
        }

        using var dlg = new DiffReviewDialog(
            BuildDiffItems,
            item =>
            {
                string? oldOv = GetOverride(item.Archive, item.FmgName, item.IdKey);
                bool oldDel = _overrides.IsDeleted(item.Archive, item.FmgName, item.IdKey);
                var atom = new EditAtom(item.Archive, item.FmgName, item.IdKey, oldOv, null, oldDel, false);
                var batch = new EditBatch($"Revert {item.FmgName}#{item.IdKey}", new List<EditAtom> { atom });
                _history.Push(batch);
                ApplyEditBatch(batch, isUndo: false);
            },
            UiLang);

        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.JumpTarget is not null)
        {
            var t = dlg.JumpTarget;
            SelectEntryByKey((t.Archive, t.FmgName, t.IdKey));
        }
    }

    private async Task ImportMissingFromEnglishAsync()
    {
        if (!ConfirmDiscardUnsaved())
            return;

        _statusLbl.Text = UiStrings.T(UiLang, "Loading");
        Cursor = Cursors.WaitCursor;
        List<MissingIdCandidate> missing;
        try
        {
            missing = await Task.Run(() =>
                TranslationHelper.FindMissingIdsFromLanguage(_cfg, _bhd5, _oodle, "engus", _mergedArchives, _overrides));
            DiagnosticLogger.Info("Tools", $"ImportMissingFromEnglishAsync scanned: missing={missing.Count}");
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Tools", "ImportMissingFromEnglishAsync failed", ex);
            MessageBox.Show(
                this,
                ex.Message + Environment.NewLine + Environment.NewLine + UiStrings.T(UiLang, "DiagErrorHint"),
                UiStrings.T(UiLang, "LoadErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }
        finally
        {
            Cursor = Cursors.Default;
            UpdateStatusBar();
        }

        if (missing.Count == 0)
        {
            MessageBox.Show(this, UiStrings.T(UiLang, "ImportMissingNone"), UiStrings.T(UiLang, "ImportMissingTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        DialogResult ans = MessageBox.Show(
            this,
            string.Format(UiStrings.T(UiLang, "ImportMissingPrompt"), missing.Count),
            UiStrings.T(UiLang, "ImportMissingTitle"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (ans != DialogResult.Yes)
            return;

        var atoms = missing
            .Select(m => new EditAtom(m.ArchiveKey, m.FmgName, m.Tid.ToString(), null, m.EnglishText, false, false))
            .ToList();
        var batch = new EditBatch($"Import Missing engus ({atoms.Count})", atoms);
        _history.Push(batch);
        ApplyEditBatch(batch, isUndo: false);

        if (string.IsNullOrWhiteSpace(_cfg.ReferenceLanguage))
            await SetReferenceLanguageAsync("engus");
    }

    private void ImportEditsFile()
    {
        if (!ConfirmDiscardUnsaved())
            return;

        using var ofd = new OpenFileDialog
        {
            Filter = "Supported files (*.json;*.csv;*.xml)|*.json;*.csv;*.xml|JSON overrides (*.json)|*.json|CSV table (*.csv)|*.csv|WitchyBND XML (*.xml)|*.xml",
            Multiselect = true,
        };
        if (ofd.ShowDialog(this) != DialogResult.OK || ofd.FileNames.Length == 0)
            return;

        try
        {
            var atoms = new List<EditAtom>();
            foreach (string file in ofd.FileNames)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext == ".json")
                {
                    var doc = ImportExportService.ImportJson(file);
                    foreach (string arch in new[] { "item", "menu", SeamlessCoopLocale.ArchiveKey })
                    {
                        foreach (var (fmg, idMap) in doc.GetArchiveMap(arch))
                        {
                            foreach (var (idKey, val) in idMap)
                            {
                                string? oldOv = GetOverride(arch, fmg, idKey);
                                bool oldDel = _overrides.IsDeleted(arch, fmg, idKey);
                                atoms.Add(new EditAtom(arch, fmg, idKey, oldOv, val, oldDel, false));
                            }
                        }
                        if (doc.Deleted.TryGetValue(arch, out var delMap))
                        {
                            foreach (var (fmg, ids) in delMap)
                            {
                                foreach (string idKey in ids)
                                {
                                    string? oldOv = GetOverride(arch, fmg, idKey);
                                    bool oldDel = _overrides.IsDeleted(arch, fmg, idKey);
                                    atoms.Add(new EditAtom(arch, fmg, idKey, oldOv, null, oldDel, true));
                                }
                            }
                        }
                    }
                }
                else if (ext == ".csv")
                {
                    foreach (var (arch, fmg, idKey, val) in ImportExportService.ImportCsv(file))
                    {
                        string? oldOv = GetOverride(arch, fmg, idKey);
                        bool oldDel = _overrides.IsDeleted(arch, fmg, idKey);
                        if (_entryMap.TryGetValue((arch, fmg, idKey), out var ex) && !ex.IsCustomEntry && ex.OrigText == val)
                            continue;
                        atoms.Add(new EditAtom(arch, fmg, idKey, oldOv, val, oldDel, false));
                    }
                }
                else if (ext == ".xml")
                {
                    var (fmgName, xmlEntries) = ImportExportService.ImportWitchyXmlFile(file);
                    string arch = _allEntries.FirstOrDefault(e => string.Equals(e.FmgName, fmgName, StringComparison.OrdinalIgnoreCase))?.Archive ?? "item";
                    foreach (var (tid, val) in xmlEntries)
                    {
                        string idKey = tid.ToString();
                        string? oldOv = GetOverride(arch, fmgName, idKey);
                        bool oldDel = _overrides.IsDeleted(arch, fmgName, idKey);
                        if (_entryMap.TryGetValue((arch, fmgName, idKey), out var ex) && !ex.IsCustomEntry && ex.OrigText == val)
                            continue;
                        if (oldOv != val)
                            atoms.Add(new EditAtom(arch, fmgName, idKey, oldOv, val, oldDel, false));
                    }
                }
            }

            if (atoms.Count > 0)
            {
                var batch = new EditBatch($"Import ({atoms.Count})", atoms);
                _history.Push(batch);
                ApplyEditBatch(batch, isUndo: false);
            }
            DiagnosticLogger.Action("IO", $"Imported {atoms.Count} edit(s) from {ofd.FileNames.Length} file(s).");
            MessageBox.Show(this, string.Format(UiStrings.T(UiLang, "ImportSuccessMsg"), atoms.Count), UiStrings.T(UiLang, "MenuImport"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("IO", "ImportEditsFile failed", ex);
            MessageBox.Show(this, ex.Message, UiStrings.T(UiLang, "LoadErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportEditsFile()
    {
        using var sfd = new SaveFileDialog
        {
            Filter = "JSON overrides (*.json)|*.json|CSV (Edited rows) (*.csv)|*.csv|CSV (All entries) (*.csv)|*.csv|WitchyBND XML folder (pick any filename inside target folder) (*.fmg.xml)|*.fmg.xml",
            FileName = $"ertext_export_{_cfg.Language}",
        };
        if (sfd.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            int count = 0;
            if (sfd.FilterIndex == 1)
            {
                ImportExportService.ExportJson(sfd.FileName, _overrides);
                count = _overrides.CountAll();
            }
            else if (sfd.FilterIndex == 2 || sfd.FilterIndex == 3)
            {
                bool onlyEdits = sfd.FilterIndex == 2;
                var rows = new List<(string, string, string, string, string)>();
                foreach (var rec in _allEntries)
                {
                    string? ov = GetOverride(rec.Archive, rec.FmgName, rec.IdKey);
                    if (onlyEdits && ov is null) continue;
                    rows.Add((rec.Archive, rec.FmgName, rec.IdKey, rec.OrigText, ov ?? rec.OrigText));
                }
                ImportExportService.ExportCsv(sfd.FileName, rows);
                count = rows.Count;
            }
            else
            {
                string folder = Path.GetDirectoryName(sfd.FileName) ?? ModProject.ResolveOutputDir(_cfg);
                var byFmg = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var rec in _allEntries)
                {
                    if (rec.Archive == SeamlessCoopLocale.ArchiveKey || _overrides.IsDeleted(rec.Archive, rec.FmgName, rec.IdKey))
                        continue;
                    if (!byFmg.TryGetValue(rec.FmgName, out var dict))
                    {
                        dict = new Dictionary<int, string>();
                        byFmg[rec.FmgName] = dict;
                    }
                    dict[rec.Tid] = GetOverride(rec.Archive, rec.FmgName, rec.IdKey) ?? rec.OrigText;
                }
                count = ImportExportService.ExportWitchyXmlFolder(folder, byFmg);
            }

            DiagnosticLogger.Action("IO", $"Exported {count} entry(s) (filter={sfd.FilterIndex}) to {sfd.FileName}");
            MessageBox.Show(this, string.Format(UiStrings.T(UiLang, "ExportSuccessMsg"), count, sfd.FileName), UiStrings.T(UiLang, "MenuExport"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("IO", "ExportEditsFile failed", ex);
            MessageBox.Show(this, ex.Message, UiStrings.T(UiLang, "BuildErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportDiagnosticReport()
    {
        using var sfd = new SaveFileDialog
        {
            Filter = "Diagnostic Report (*.txt)|*.txt",
            FileName = $"ERTextEditor_Report_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
        };
        if (sfd.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            var layersByArch = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in _mergedArchives)
                layersByArch[k] = new List<string>(v.ActiveLayers);

            var conflictSamples = new List<string>();
            foreach (var (ck, cv) in _conflicts.Take(15))
                conflictSamples.Add($"{ck.FmgName} #{ck.IdKey} ({cv.PreviousMod} vs {cv.WinnerMod})");

            var validationSamples = new List<string>();
            foreach (string archKey in new[] { "item", "menu", SeamlessCoopLocale.ArchiveKey })
            {
                bool isSeamless = archKey == SeamlessCoopLocale.ArchiveKey;
                foreach (var (fmgName, idMap) in _overrides.GetArchiveMap(archKey))
                {
                    foreach (var (idKey, ovText) in idMap)
                    {
                        if (!_entryMap.TryGetValue((archKey, fmgName, idKey), out var rec))
                            continue;
                        var rep = TextValidator.Validate(rec.OrigText, ovText, "en", checkBracePlaceholders: isSeamless);
                        foreach (var issue in rep.Issues)
                        {
                            validationSamples.Add($"[{issue.Severity}] {fmgName} #{idKey} ({issue.Code}): {issue.Message}");
                            if (validationSamples.Count >= 25)
                                break;
                        }
                        if (validationSamples.Count >= 25)
                            break;
                    }
                    if (validationSamples.Count >= 25)
                        break;
                }
                if (validationSamples.Count >= 25)
                    break;
            }

            var snapshot = new DiagnosticWorkspaceSnapshot
            {
                TotalEntries = _allEntries.Count,
                FilteredEntries = _filteredEntries.Count,
                PresentFmgCount = _presentFmgs.Count,
                SourcesDesc = _loadedSourcesDesc,
                OodleLoaded = _oodle is not null,
                OodleCanCompress = _oodle?.SupportsCompression ?? false,
                Bhd5Loaded = _bhd5 is not null,
                SeamlessDir = _seamlessLocale?.LocaleDir ?? "",
                SeamlessKeyCount = _seamlessLocale?.Entries.Count ?? 0,
                RegulationSource = _regulation?.SourceLabel ?? "",
                RegulationIndexedRows = _regulation?.TotalIndexedRows ?? 0,
                ActiveProfileName = ProfileManager.GetActiveProfile().Name,
                ProfileCount = ProfileManager.LoadManifest().Profiles.Count,
                HasUnbuiltChanges = _hasUnbuiltChanges,
                SelectedEntryKey = _selectedKey is { } sk ? $"{sk.Archive}/{sk.FmgName}#{sk.IdKey}" : "",
                ActiveLayersByArchive = layersByArch,
                ConflictCount = _conflicts.Count,
                ConflictSamples = conflictSamples,
                ValidationIssueSamples = validationSamples,
            };

            DiagnosticLogger.ExportReport(sfd.FileName, _cfg, _overrides, snapshot);
            DiagnosticLogger.Action("Diag", $"Exported diagnostic report to {sfd.FileName}");

            DialogResult ans = MessageBox.Show(
                this,
                string.Format(UiStrings.T(UiLang, "DiagExportSuccessMsg"), sfd.FileName),
                UiStrings.T(UiLang, "DiagExportSuccessTitle"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (ans == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{sfd.FileName}\"")
                {
                    UseShellExecute = true,
                });
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Diag", "ExportDiagnosticReport failed", ex);
            MessageBox.Show(this, ex.Message, UiStrings.T(UiLang, "BuildErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenRegulationInspectorDialog()
    {
        if (!ConfirmDiscardUnsaved())
            return;

        if (_regulation is null)
        {
            MessageBox.Show(
                this,
                UiStrings.T(UiLang, "RegNotLoadedMsg"),
                UiStrings.T(UiLang, "RegInspectorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var candidates = _regulation.FindUnnamedParamEntries(_mergedArchives, _overrides, ResolveLiveEntryText);
        DiagnosticLogger.Info("Regulation", $"Opened RegulationInspector: candidates={candidates.Count}, source={_regulation.SourceLabel}");

        using var dlg = new RegulationInspectorDialog(candidates, _regulation.SourceLabel, _regulation.HasVanillaComparison, UiLang);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.SelectedToAdd is not { } cand)
            return;

        string initText = !string.IsNullOrWhiteSpace(cand.DevRowName) ? cand.DevRowName : $"[NEW #{cand.Tid}]";
        var key = (cand.ArchiveKey, cand.FmgName, cand.Tid.ToString());
        string? oldOv = GetOverride(key.ArchiveKey, key.FmgName, key.Item3);
        bool oldDel = _overrides.IsDeleted(key.ArchiveKey, key.FmgName, key.Item3);
        var atom = new EditAtom(key.ArchiveKey, key.FmgName, key.Item3, oldOv, initText, oldDel, false);
        var batch = new EditBatch($"Add from regulation.bin {cand.FmgName}#{cand.Tid}", new List<EditAtom> { atom });
        _history.Push(batch);
        ApplyEditBatch(batch, isUndo: false);
        SelectEntryByKey(key);
    }

    private bool MaterializeCustomOverrides(
        List<EntryRecord> entries,
        Dictionary<(string Archive, string FmgName, string IdKey), EntryRecord> entryMap,
        ICollection<string> presentFmgs)
    {
        bool addedAny = false;
        int customSeq = 1000000 + entries.Count;
        foreach (string archKey in new[] { "item", "menu", SeamlessCoopLocale.ArchiveKey })
        {
            var ovKeysByFmg = new Dictionary<string, IEnumerable<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (fmgName, idMap) in _overrides.GetArchiveMap(archKey))
                ovKeysByFmg[fmgName] = idMap.Keys;

            if (_overrides.Deleted.TryGetValue(archKey, out var delArchMap))
            {
                foreach (var (fmgName, delKeys) in delArchMap)
                {
                    ovKeysByFmg[fmgName] = ovKeysByFmg.TryGetValue(fmgName, out var existingKeys)
                        ? existingKeys.Concat(delKeys).Distinct(StringComparer.Ordinal)
                        : delKeys;
                }
            }

            foreach (var (fmgName, idKeys) in ovKeysByFmg)
            {
                foreach (string idKey in idKeys)
                {
                    if (entryMap.ContainsKey((archKey, fmgName, idKey)))
                        continue;

                    if (!presentFmgs.Contains(fmgName))
                        presentFmgs.Add(fmgName);
                    int tid = int.TryParse(idKey, out int parsedTid) ? parsedTid : customSeq++;
                    string ovVal = GetOverride(archKey, fmgName, idKey) ?? "";
                    string baseBlob = TextMetadata.NormalizeSearch($"{idKey} Custom");
                    var rec = new EntryRecord
                    {
                        Archive = archKey,
                        FmgName = fmgName,
                        Tid = tid,
                        IdKey = idKey,
                        OrigText = "",
                        LinkedName = "",
                        IsInfusionDuplicate = false,
                        IsPlaceholder = false,
                        SourceLabel = "Custom",
                        Conflict = null,
                        IsCustomEntry = true,
                        BaseSearchBlob = baseBlob,
                        SearchBlob = ovVal.Length == 0 ? baseBlob : TextMetadata.NormalizeSearch($"{baseBlob} {ovVal}"),
                    };
                    entries.Add(rec);
                    entryMap[rec.Key] = rec;
                    addedAny = true;
                }
            }
        }
        return addedAny;
    }

    private void RefreshProfileCombo()
    {
        var manifest = ProfileManager.LoadManifest();
        _suppressComboEvents = true;
        _profileIds.Clear();
        _profileCombo.Items.Clear();

        int selIdx = 0;
        string activeName = ProfileManager.DefaultProfileName;
        for (int i = 0; i < manifest.Profiles.Count; i++)
        {
            var p = manifest.Profiles[i];
            _profileIds.Add(p.Id);
            _profileCombo.Items.Add(p.Name);
            if (string.Equals(p.Id, _activeProfileId, StringComparison.OrdinalIgnoreCase))
            {
                selIdx = i;
                activeName = p.Name;
            }
        }

        if (_profileCombo.Items.Count > 0)
            _profileCombo.SelectedIndex = selIdx;
        _suppressComboEvents = false;

        Text = $"{UiStrings.T(UiLang, "AppTitle")} v{UpdateService.CurrentVersionString} [{activeName}]";
    }

    private void SwitchProfile(string targetProfileId)
    {
        if (string.Equals(targetProfileId, _activeProfileId, StringComparison.OrdinalIgnoreCase))
            return;

        if (!ConfirmDiscardUnsaved())
        {
            RefreshProfileCombo();
            return;
        }

        var profile = ProfileManager.SetActiveProfile(targetProfileId);
        _activeProfileId = profile.Id;
        _cfg.ActiveProfile = profile.Id;
        ModProject.SaveConfig(_cfg);
        _overrides = ModProject.LoadOverrides(_cfg.Language, _activeProfileId);

        ApplyLoadedOverridesToWorkspace();
        DiagnosticLogger.Action("Profile", $"Switched workspace to profile '{profile.Name}' ({profile.Id}), lang={_cfg.Language}, edits={_overrides.CountAll()}");
    }

    private void ApplyLoadedOverridesToWorkspace()
    {
        bool listChanged = false;
        for (int i = _allEntries.Count - 1; i >= 0; i--)
        {
            if (_allEntries[i].IsCustomEntry)
            {
                var k = _allEntries[i].Key;
                if (_selectedKey == k)
                    _selectedKey = null;
                _entryMap.Remove(k);
                _allEntries.RemoveAt(i);
                listChanged = true;
            }
        }

        foreach (var rec in _allEntries)
        {
            string ov = GetOverride(rec.Archive, rec.FmgName, rec.IdKey) ?? "";
            rec.SearchBlob = ov.Length == 0
                ? rec.BaseSearchBlob
                : TextMetadata.NormalizeSearch($"{rec.BaseSearchBlob} {ov}");
        }

        int prevFmgCount = _presentFmgs.Count;
        if (MaterializeCustomOverrides(_allEntries, _entryMap, _presentFmgs))
            listChanged = true;

        if (_presentFmgs.Count != prevFmgCount)
        {
            _presentFmgs = _presentFmgs
                .OrderBy(TextMetadata.GetFmgOrder)
                .ThenBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();
            RefreshCategoryCombo();
        }

        if (listChanged)
        {
            _allEntries.Sort((a, b) =>
            {
                int cmp = TextMetadata.GetFmgOrder(a.FmgName).CompareTo(TextMetadata.GetFmgOrder(b.FmgName));
                return cmp != 0 ? cmp : a.Tid.CompareTo(b.Tid);
            });
        }

        _history.Clear();
        _dirtyEditor = false;
        _dirtyLbl.Text = "";
        _hasUnbuiltChanges = true;
        UpdateBuildButtonText();
        UpdateEditedCounter();
        UpdateUndoRedoMenus();
        RefreshProfileCombo();
        ApplyFilter();

        if (_selectedKey is not null && _entryMap.ContainsKey(_selectedKey.Value))
        {
            LoadEntryIntoEditor(_selectedKey.Value);
        }
        else
        {
            _selectedKey = null;
            _headerLbl.Text = UiStrings.T(UiLang, "SelectHint");
            _conflictInfoLbl.Visible = false;
            _paramInfoLbl.Visible = false;
            _relatedPanel.Visible = false;
            _syncCopiesChk.Visible = false;
            _origBox.Text = "";
            _refBox.Text = "";
            _suppressDirty = true;
            _editBox.Text = "";
            _suppressDirty = false;
            RefreshTagWarning();
        }
    }

    private void QuickCreateProfile()
    {
        if (!ConfirmDiscardUnsaved())
            return;

        var manifest = ProfileManager.LoadManifest();
        string activeName = ProfileManager.GetActiveProfile().Name;
        using var dlg = new CreateProfileDialog(
            UiStrings.T(UiLang, "ProfileNewTitle"),
            "",
            cloneSourceName: activeName,
            name =>
            {
                if (string.IsNullOrWhiteSpace(name))
                    return UiStrings.T(UiLang, "ProfileNameInvalid");
                if (manifest.Profiles.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                    return UiStrings.T(UiLang, "ProfileNameInvalid");
                return null;
            },
            UiLang);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        var created = ProfileManager.CreateProfile(dlg.ProfileName, dlg.CloneCurrent ? _activeProfileId : null);
        SwitchProfile(created.Id);
    }

    private void OpenProfilesDialog()
    {
        if (!ConfirmDiscardUnsaved())
            return;

        using var dlg = new ProfilesDialog(_cfg.Language, UiLang);
        DialogResult res = dlg.ShowDialog(this);
        string currentManifestActive = ProfileManager.GetActiveProfile().Id;
        if (res == DialogResult.OK)
        {
            if (!string.Equals(dlg.SelectedProfileId, _activeProfileId, StringComparison.OrdinalIgnoreCase))
                SwitchProfile(dlg.SelectedProfileId);
            else if (dlg.ProfilesChanged)
                RefreshProfileCombo();
        }
        else if (!string.Equals(currentManifestActive, _activeProfileId, StringComparison.OrdinalIgnoreCase))
        {
            SwitchProfile(currentManifestActive);
        }
        else if (dlg.ProfilesChanged)
        {
            RefreshProfileCombo();
        }
    }
}
