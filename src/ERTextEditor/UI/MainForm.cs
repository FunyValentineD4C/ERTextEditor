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
        public string LinkedName { get; set; } = "";
        public required bool IsInfusionDuplicate { get; init; }
        public required bool IsPlaceholder { get; init; }
        public string SourceLabel { get; init; } = "Vanilla";
        public MergeConflict? Conflict { get; init; }
        public bool IsCustomEntry { get; init; }
        public int InfusionCopyCount { get; set; }
        public string SpeakerKey { get; set; } = "";
        public int SpeakerNpcNameId { get; set; }
        public string BaseSearchBlob { get; set; } = "";
        public string SearchBlob { get; set; } = "";
        public (string Archive, string FmgName, string IdKey) Key => (Archive, FmgName, IdKey);
    }

    private sealed record SpeakerOption(string SpeakerKey, string DisplayName, int Count, bool IsGenericGroup);

    private readonly AppConfig _cfg;
    private string _activeProfileId;
    private OverridesDocument _overrides;
    private Bhd5Reader? _bhd5;
    private string? _bhd5GameDir;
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
    private List<SpeakerOption> _speakers = new();
    private Dictionary<string, int> _speakerTalkCounts = new(StringComparer.Ordinal);
    private string? _activeSpeakerKey;

    private (string Archive, string FmgName, string IdKey)? _selectedKey;
    private List<string> _currentSiblings = new();
    private bool _dirtyEditor;
    private bool _suppressDirty;
    private bool _suppressComboEvents;
    private bool _suppressListSelection;
    private bool _isLoading;
    private bool _isUpdating;
    private bool _startupUpdateChecked;
    private bool _hasUnbuiltChanges;
    private int _refLangRequestVersion;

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
    private readonly ToolStripMenuItem _miUndo = new();
    private readonly ToolStripMenuItem _miRedo = new();
    private readonly ToolStripMenuItem _miFindReplace = new();
    private readonly ToolStripMenuItem _miReviewDiff = new();
    private readonly ToolStripMenuItem _miAddEntry = new();
    private readonly ToolStripMenuItem _miDeleteEntry = new();
    private readonly ToolStripMenuItem _miRefLang = new();
    private readonly ToolStripMenuItem _miRefOff = new();
    private readonly List<(string Code, ToolStripMenuItem Item)> _refLangItems = new();
    private readonly ToolStripMenuItem _miUiLang = new();
    private readonly List<(string Code, ToolStripMenuItem Item)> _uiLangItems = new();
    private readonly ToolStripMenuItem _miImportMissing = new();
    private readonly ToolStripMenuItem _miRegInspector = new();
    private readonly ToolStripMenuItem _miExportDiag = new();
    private readonly ToolStripMenuItem _miCheckUpdates = new();

    // UI Controls
    private readonly Label _profileLbl = new();
    private readonly OceanComboBox _profileCombo = new();
    private readonly List<string> _profileIds = new();
    private readonly PillButton _newProfileBtn = new();
    private readonly Label _searchLbl = new();
    private readonly InsetInputHost _searchHost = new();
    private readonly TextBox _searchBox = new();
    private readonly PillButton _clearSearchBtn = new();
    private readonly Label _langLbl = new();
    private readonly OceanComboBox _gameLangCombo = new();
    private readonly Label _catLbl = new();
    private readonly OceanComboBox _categoryCombo = new();
    private readonly PillToggleChip _onlyEditedChk = new();
    private readonly PillToggleChip _onlyConflictsChk = new();
    private readonly PillToggleChip _hideInfusionsChk = new();
    private readonly PillToggleChip _hidePlaceholdersChk = new();
    private readonly OceanComboBox _npcSpeakerCombo = new();
    private readonly PillButton _clearSpeakerBtn = new();
    private readonly PillButton _buildBtn = new();

    private readonly ListView _listView = new();
    private readonly Label _headerLbl = new();
    private readonly AccentBannerPanel _conflictBanner = new();
    private readonly AccentBannerPanel _paramBanner = new();
    private readonly FlowLayoutPanel _relatedPanel = new();
    private readonly TableLayoutPanel _origHdrPanel = new();
    private readonly TableLayoutPanel _origSplitPanel = new();
    private readonly Label _origLbl = new();
    private readonly Label _refLbl = new();
    private readonly InsetInputHost _origHost = new();
    private readonly InsetInputHost _refHost = new();
    private readonly TextBox _origBox = new();
    private readonly TextBox _refBox = new();
    private readonly Label _editLbl = new();
    private readonly Label _dirtyLbl = new();
    private readonly AccentBannerPanel _tagWarnBanner = new();
    private readonly InsetInputHost _editHost = new();
    private readonly TextBox _editBox = new();
    private readonly PillToggleChip _syncCopiesChk = new();
    private readonly PillButton _saveBtn = new();
    private readonly PillButton _insertOrigBtn = new();
    private readonly PillButton _resetBtn = new();
    private readonly Label _statusLbl = new();
    private readonly System.Windows.Forms.Timer _searchTimer = new();
    private readonly ToolTip _toolTip = new();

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
        Font = DarkTheme.FontUi;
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
            if (IsDisposed || !IsHandleCreated)
                return;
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

        // Top Header Bar (Brand + Menu Left | Profile + Game Lang + Primary Build CTA Right)
        var headerBar = new AtmosphericHeaderPanel
        {
            Dock = DockStyle.Top,
            Height = 52,
            Padding = new Padding(10, 0, 10, 1),
        };

        var headerLeft = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 10, 0, 0),
        };

        var brandLbl = new Label
        {
            Text = "ERTextEditor",
            AutoSize = true,
            BackColor = Color.Transparent,
            ForeColor = DarkTheme.FgText,
            Font = DarkTheme.FontBrand,
            Margin = new Padding(2, 4, 8, 0),
        };

        var navDivider = new Panel
        {
            Width = 1,
            Height = 20,
            BackColor = DarkTheme.Border,
            Margin = new Padding(0, 5, 4, 0),
        };

        _menuStrip.Dock = DockStyle.None;
        _menuStrip.AutoSize = true;
        _menuStrip.Margin = new Padding(0, 2, 0, 0);

        headerLeft.Controls.Add(brandLbl);
        headerLeft.Controls.Add(navDivider);
        headerLeft.Controls.Add(_menuStrip);

        var headerRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 9, 0, 0),
        };

        _profileLbl.AutoSize = true;
        _profileLbl.BackColor = Color.Transparent;
        _profileLbl.ForeColor = DarkTheme.FgMuted;
        _profileLbl.Font = DarkTheme.FontUiSmall;
        _profileLbl.Margin = new Padding(0, 7, 4, 0);

        _profileCombo.Width = 108;
        _profileCombo.DropDownWidth = 190;
        _profileCombo.Margin = new Padding(0, 2, 4, 0);
        _profileCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressComboEvents || _profileCombo.SelectedIndex < 0 || _profileCombo.SelectedIndex >= _profileIds.Count)
                return;
            SwitchProfile(_profileIds[_profileCombo.SelectedIndex]);
        };

        _newProfileBtn.Text = "+";
        _newProfileBtn.Variant = PillVariant.Secondary;
        _newProfileBtn.Size = new Size(28, 28);
        _newProfileBtn.CornerRadius = 4;
        _newProfileBtn.Font = DarkTheme.FontHeader;
        _newProfileBtn.Margin = new Padding(0, 1, 8, 0);
        _newProfileBtn.Click += (_, _) => QuickCreateProfile();

        _langLbl.AutoSize = true;
        _langLbl.BackColor = Color.Transparent;
        _langLbl.ForeColor = DarkTheme.FgMuted;
        _langLbl.Font = DarkTheme.FontUiSmall;
        _langLbl.Margin = new Padding(0, 7, 4, 0);

        _gameLangCombo.Width = 198;
        _gameLangCombo.DropDownWidth = 250;
        _gameLangCombo.Margin = new Padding(0, 2, 8, 0);
        foreach (var l in TextMetadata.Languages)
            _gameLangCombo.Items.Add(l.DisplayName);
        _gameLangCombo.SelectedIndexChanged += OnGameLangChanged;

        _buildBtn.Variant = PillVariant.Primary;
        _buildBtn.CornerRadius = 4;
        _buildBtn.AutoSize = true;
        _buildBtn.MinimumSize = new Size(112, 30);
        _buildBtn.Padding = new Padding(10, 3, 10, 3);
        _buildBtn.Font = DarkTheme.FontUiSemibold;
        _buildBtn.Margin = new Padding(0, 0, 0, 0);
        _buildBtn.Click += (_, _) => BuildMod();

        headerRight.Controls.Add(_profileLbl);
        headerRight.Controls.Add(_profileCombo);
        headerRight.Controls.Add(_newProfileBtn);
        headerRight.Controls.Add(_langLbl);
        headerRight.Controls.Add(_gameLangCombo);
        headerRight.Controls.Add(_buildBtn);

        headerBar.Controls.Add(headerRight);
        headerBar.Controls.Add(headerLeft);

        // Two-Pane Workspace
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 10,
            BackColor = DarkTheme.BgMain,
            Padding = new Padding(10, 8, 10, 6),
        };
        Shown += (_, _) =>
        {
            if (split.Width > 800)
            {
                split.Panel1MinSize = 360;
                split.Panel2MinSize = 485;
                split.SplitterDistance = (int)(split.Width * 0.54);
            }
            FitListTextColumn();
            SyncListViewVerticalScrollBar();
        };
        split.SplitterMoved += (_, _) =>
        {
            FitListTextColumn();
            SyncListViewVerticalScrollBar();
        };

        // Left Pane Card: Search + Category + Filter Chips + Virtual ListView
        var leftCard = new GlassCardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 12, 10),
        };

        var leftGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.BgPanel,
            Margin = Padding.Empty,
            ColumnCount = 1,
            RowCount = 3,
        };
        leftGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        leftGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var searchRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.BgPanel,
            AutoSize = true,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 6),
        };
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));

        _searchLbl.AutoSize = true;
        _searchLbl.Anchor = AnchorStyles.Left;
        _searchLbl.BackColor = Color.Transparent;
        _searchLbl.ForeColor = DarkTheme.FgMuted;
        _searchLbl.Margin = new Padding(0, 7, 6, 0);

        _searchHost.Height = 32;
        _searchHost.Dock = DockStyle.Fill;
        _searchHost.Margin = new Padding(0, 0, 10, 0);
        _clearSearchBtn.Text = "×";
        _clearSearchBtn.Variant = PillVariant.Ghost;
        _clearSearchBtn.Dock = DockStyle.Right;
        _clearSearchBtn.Width = 24;
        _clearSearchBtn.CornerRadius = 3;
        _clearSearchBtn.Font = DarkTheme.FontHeader;
        _clearSearchBtn.Click += (_, _) => { _searchBox.Text = ""; _searchBox.Focus(); };
        _searchHost.Controls.Add(_clearSearchBtn);
        _searchHost.HostTextBox(_searchBox, new Padding(10, 6, 4, 5));
        _searchBox.TextChanged += (_, _) =>
        {
            _searchTimer.Stop();
            _searchTimer.Start();
        };

        _catLbl.AutoSize = true;
        _catLbl.Anchor = AnchorStyles.Left;
        _catLbl.BackColor = Color.Transparent;
        _catLbl.ForeColor = DarkTheme.FgMuted;
        _catLbl.Margin = new Padding(0, 7, 6, 0);

        _categoryCombo.Dock = DockStyle.Fill;
        _categoryCombo.DropDownWidth = 280;
        _categoryCombo.Margin = new Padding(0, 3, 2, 0);
        _categoryCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressComboEvents)
                return;
            string? targetFmg = GetSelectedCategoryFmg();
            if (_activeSpeakerKey is not null && targetFmg is not null && !NpcDialogueMapper.IsTalkMsgFmg(targetFmg))
                ClearActiveSpeakerSelection(applyFilter: false);
            UpdateNpcSpeakerFilterVisibility();
            ApplyFilter();
        };

        searchRow.Controls.Add(_searchLbl, 0, 0);
        searchRow.Controls.Add(_searchHost, 1, 0);
        searchRow.Controls.Add(_catLbl, 2, 0);
        searchRow.Controls.Add(_categoryCombo, 3, 0);

        var chipFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.BgPanel,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new Padding(0, 2, 0, 10),
        };
        _onlyEditedChk.ActiveAccent = DarkTheme.FgEdited;
        _onlyEditedChk.Margin = new Padding(0, 0, 8, 4);
        _onlyEditedChk.CheckedChanged += (_, _) => ApplyFilter();

        _onlyConflictsChk.ActiveAccent = DarkTheme.FgConflict;
        _onlyConflictsChk.Margin = new Padding(0, 0, 8, 4);
        _onlyConflictsChk.Visible = false;
        _onlyConflictsChk.CheckedChanged += (_, _) => ApplyFilter();

        _hideInfusionsChk.ActiveAccent = DarkTheme.FgAccent;
        _hideInfusionsChk.Checked = true;
        _hideInfusionsChk.Margin = new Padding(0, 0, 8, 4);
        _hideInfusionsChk.CheckedChanged += (_, _) => ApplyFilter();

        _hidePlaceholdersChk.ActiveAccent = DarkTheme.FgAccent;
        _hidePlaceholdersChk.Checked = true;
        _hidePlaceholdersChk.Margin = new Padding(0, 0, 8, 4);
        _hidePlaceholdersChk.CheckedChanged += (_, _) => ApplyFilter();

        _npcSpeakerCombo.Width = 220;
        _npcSpeakerCombo.DropDownWidth = 320;
        _npcSpeakerCombo.Margin = new Padding(0, 0, 6, 4);
        _npcSpeakerCombo.Visible = false;
        _npcSpeakerCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressComboEvents)
                return;
            int idx = _npcSpeakerCombo.SelectedIndex;
            _activeSpeakerKey = idx > 0 && idx - 1 < _speakers.Count
                ? _speakers[idx - 1].SpeakerKey
                : null;
            UpdateNpcSpeakerFilterVisibility();
            ApplyFilter();
            if (_selectedKey is not null && _entryMap.TryGetValue(_selectedKey.Value, out var curRec))
                RefreshRelatedTabs(curRec);
        };

        _clearSpeakerBtn.Variant = PillVariant.Secondary;
        _clearSpeakerBtn.AutoSize = true;
        _clearSpeakerBtn.MinimumSize = new Size(0, 26);
        _clearSpeakerBtn.Padding = new Padding(8, 2, 8, 2);
        _clearSpeakerBtn.CornerRadius = 4;
        _clearSpeakerBtn.Margin = new Padding(0, 0, 8, 4);
        _clearSpeakerBtn.Visible = false;
        _clearSpeakerBtn.Click += (_, _) => ClearActiveSpeakerSelection(applyFilter: true);

        chipFlow.Controls.Add(_onlyEditedChk);
        chipFlow.Controls.Add(_onlyConflictsChk);
        chipFlow.Controls.Add(_hideInfusionsChk);
        chipFlow.Controls.Add(_hidePlaceholdersChk);
        chipFlow.Controls.Add(_npcSpeakerCombo);
        chipFlow.Controls.Add(_clearSpeakerBtn);

        var listFrame = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(1),
            BackColor = DarkTheme.Border,
        };
        _listView.Dock = DockStyle.Fill;
        _listView.View = View.Details;
        _listView.FullRowSelect = true;
        _listView.HideSelection = false;
        _listView.MultiSelect = false;
        _listView.VirtualMode = true;
        _listView.OwnerDraw = true;
        _listView.BackColor = DarkTheme.BgInput;
        _listView.ForeColor = DarkTheme.FgText;
        _listView.Font = DarkTheme.FontList;
        _listView.BorderStyle = BorderStyle.None;
        DarkTheme.EnableDarkScrollBars(_listView);
        EnableDoubleBuffering(_listView);

        _listView.Columns.Add("", 28, HorizontalAlignment.Center);
        _listView.Columns.Add("", 150);
        _listView.Columns.Add("", 78, HorizontalAlignment.Right);
        _listView.Columns.Add("", 148);
        _listView.Columns.Add("", 320);
        _listView.RetrieveVirtualItem += OnRetrieveVirtualItem;
        _listView.SelectedIndexChanged += OnListSelectedIndexChanged;
        _listView.DrawColumnHeader += DarkTheme.DrawDarkColumnHeader;
        _listView.DrawItem += (_, e) => e.DrawDefault = false;
        _listView.DrawSubItem += OnListDrawSubItem;
        _listView.ClientSizeChanged += (_, _) =>
        {
            FitListTextColumn();
            SyncListViewVerticalScrollBar();
        };
        listFrame.Controls.Add(_listView);

        leftGrid.Controls.Add(searchRow, 0, 0);
        leftGrid.Controls.Add(chipFlow, 0, 1);
        leftGrid.Controls.Add(listFrame, 0, 2);
        leftCard.Controls.Add(leftGrid);
        split.Panel1.Controls.Add(leftCard);

        // Right Pane: Context Card + Original/Reference Card + Edited Replacement Card
        var rightStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.BgMain,
            Margin = Padding.Empty,
            ColumnCount = 1,
            RowCount = 3,
        };
        rightStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rightStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 36));
        rightStack.RowStyles.Add(new RowStyle(SizeType.Percent, 64));

        var contextCard = new GlassCardPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12, 8, 12, 8),
            Margin = new Padding(0, 0, 0, 7),
        };
        var contextFlow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            BackColor = DarkTheme.BgPanel,
            Margin = Padding.Empty,
            ColumnCount = 1,
            RowCount = 4,
        };
        contextFlow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        contextFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        contextFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        contextFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        contextFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _headerLbl.AutoSize = true;
        _headerLbl.UseMnemonic = false;
        _headerLbl.BackColor = Color.Transparent;
        _headerLbl.ForeColor = DarkTheme.FgText;
        _headerLbl.Font = DarkTheme.FontHeader;
        _headerLbl.MaximumSize = new Size(560, 0);

        _conflictBanner.Dock = DockStyle.Top;
        _conflictBanner.AccentColor = DarkTheme.FgConflict;
        _conflictBanner.Margin = new Padding(0, 7, 0, 0);
        _conflictBanner.Visible = false;

        _paramBanner.Dock = DockStyle.Top;
        _paramBanner.AccentColor = DarkTheme.FgAccent;
        _paramBanner.Margin = new Padding(0, 7, 0, 0);
        _paramBanner.Visible = false;

        _relatedPanel.AutoSize = true;
        _relatedPanel.BackColor = DarkTheme.BgPanel;
        _relatedPanel.WrapContents = true;
        _relatedPanel.Margin = new Padding(0, 8, 0, 0);
        _relatedPanel.Visible = false;

        contextFlow.Controls.Add(_headerLbl, 0, 0);
        contextFlow.Controls.Add(_conflictBanner, 0, 1);
        contextFlow.Controls.Add(_paramBanner, 0, 2);
        contextFlow.Controls.Add(_relatedPanel, 0, 3);
        contextCard.Controls.Add(contextFlow);

        var origCard = new GlassCardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 8, 12, 10),
            Margin = new Padding(0, 0, 0, 7),
        };
        var origGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.BgPanel,
            Margin = Padding.Empty,
            ColumnCount = 1,
            RowCount = 2,
        };
        origGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        origGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        origGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _origHdrPanel.Dock = DockStyle.Fill;
        _origHdrPanel.AutoSize = true;
        _origHdrPanel.BackColor = DarkTheme.BgPanel;
        _origHdrPanel.Margin = Padding.Empty;
        _origHdrPanel.ColumnCount = 2;
        _origHdrPanel.RowCount = 1;
        _origHdrPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _origHdrPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 0));

        _origLbl.AutoSize = true;
        _origLbl.BackColor = Color.Transparent;
        _origLbl.ForeColor = DarkTheme.FgMuted;
        _origLbl.Font = DarkTheme.FontUiSemibold;
        _origLbl.Margin = new Padding(0, 0, 0, 6);

        _refLbl.AutoSize = true;
        _refLbl.UseMnemonic = false;
        _refLbl.BackColor = Color.Transparent;
        _refLbl.ForeColor = DarkTheme.FgAccent;
        _refLbl.Font = DarkTheme.FontUiSemibold;
        _refLbl.Margin = new Padding(5, 0, 0, 6);
        _refLbl.Visible = false;

        _origHdrPanel.Controls.Add(_origLbl, 0, 0);
        _origHdrPanel.Controls.Add(_refLbl, 1, 0);

        _origSplitPanel.Dock = DockStyle.Fill;
        _origSplitPanel.BackColor = DarkTheme.BgPanel;
        _origSplitPanel.Margin = Padding.Empty;
        _origSplitPanel.ColumnCount = 2;
        _origSplitPanel.RowCount = 1;
        _origSplitPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _origSplitPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 0));
        _origSplitPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _origBox.Multiline = true;
        _origBox.ReadOnly = true;
        _origBox.ScrollBars = ScrollBars.Vertical;
        _origHost.Dock = DockStyle.Fill;
        _origHost.Margin = new Padding(0, 0, 5, 0);
        _origHost.HostTextBox(_origBox);
        _origBox.ForeColor = Color.FromArgb(201, 209, 217);

        _refBox.Multiline = true;
        _refBox.ReadOnly = true;
        _refBox.ScrollBars = ScrollBars.Vertical;
        _refHost.Dock = DockStyle.Fill;
        _refHost.Margin = new Padding(5, 0, 0, 0);
        _refHost.Visible = false;
        _refHost.HostTextBox(_refBox);
        _refBox.ForeColor = Color.FromArgb(180, 206, 232);

        _origSplitPanel.Controls.Add(_origHost, 0, 0);
        _origSplitPanel.Controls.Add(_refHost, 1, 0);
        origGrid.Controls.Add(_origHdrPanel, 0, 0);
        origGrid.Controls.Add(_origSplitPanel, 0, 1);
        origCard.Controls.Add(origGrid);

        var editCard = new GlassCardPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 8, 12, 10),
        };
        var editGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.BgPanel,
            Margin = Padding.Empty,
            ColumnCount = 1,
            RowCount = 5,
        };
        editGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        editGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        editGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        editGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        editGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        editGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var editHdrPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Height = 24,
            BackColor = DarkTheme.BgPanel,
            Margin = new Padding(0, 0, 0, 4),
        };
        _editLbl.AutoSize = true;
        _editLbl.Dock = DockStyle.Left;
        _editLbl.BackColor = Color.Transparent;
        _editLbl.ForeColor = DarkTheme.FgText;
        _editLbl.Font = DarkTheme.FontUiSemibold;

        _dirtyLbl.AutoSize = true;
        _dirtyLbl.Dock = DockStyle.Right;
        _dirtyLbl.BackColor = Color.Transparent;
        _dirtyLbl.ForeColor = DarkTheme.FgWarn;
        _dirtyLbl.Font = DarkTheme.FontUiSmall;
        editHdrPanel.Controls.Add(_editLbl);
        editHdrPanel.Controls.Add(_dirtyLbl);

        _tagWarnBanner.Dock = DockStyle.Top;
        _tagWarnBanner.AccentColor = DarkTheme.FgWarn;
        _tagWarnBanner.Margin = new Padding(0, 2, 0, 6);
        _tagWarnBanner.Visible = false;

        _editBox.Multiline = true;
        _editBox.AcceptsReturn = true;
        _editBox.ScrollBars = ScrollBars.Vertical;
        _editHost.Dock = DockStyle.Fill;
        _editHost.HostTextBox(_editBox);
        _editBox.TextChanged += OnEditBoxChanged;

        _syncCopiesChk.ActiveAccent = DarkTheme.FgAccent;
        _syncCopiesChk.Margin = new Padding(0, 8, 0, 2);
        _syncCopiesChk.Visible = false;

        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = DarkTheme.BgPanel,
            Margin = new Padding(0, 6, 0, 0),
        };

        _saveBtn.Variant = PillVariant.Primary;
        _saveBtn.AutoSize = true;
        _saveBtn.MinimumSize = new Size(0, 29);
        _saveBtn.Padding = new Padding(6, 2, 6, 2);
        _saveBtn.Font = DarkTheme.FontUiSemibold;
        _saveBtn.Margin = new Padding(0, 0, 5, 2);
        _saveBtn.Click += (_, _) => SaveCurrentEntry();

        _insertOrigBtn.Variant = PillVariant.Secondary;
        _insertOrigBtn.AutoSize = true;
        _insertOrigBtn.MinimumSize = new Size(0, 29);
        _insertOrigBtn.Padding = new Padding(6, 2, 6, 2);
        _insertOrigBtn.Margin = new Padding(0, 0, 5, 2);
        _insertOrigBtn.Click += (_, _) => InsertOriginalToEdit();

        _resetBtn.Variant = PillVariant.Secondary;
        _resetBtn.AutoSize = true;
        _resetBtn.MinimumSize = new Size(0, 29);
        _resetBtn.Padding = new Padding(6, 2, 6, 2);
        _resetBtn.Margin = new Padding(0, 0, 0, 2);
        _resetBtn.Click += (_, _) => ResetCurrentEntry();

        btnPanel.Controls.Add(_saveBtn);
        btnPanel.Controls.Add(_insertOrigBtn);
        btnPanel.Controls.Add(_resetBtn);

        editGrid.Controls.Add(editHdrPanel, 0, 0);
        editGrid.Controls.Add(_tagWarnBanner, 0, 1);
        editGrid.Controls.Add(_editHost, 0, 2);
        editGrid.Controls.Add(_syncCopiesChk, 0, 3);
        editGrid.Controls.Add(btnPanel, 0, 4);
        editCard.Controls.Add(editGrid);

        rightStack.Controls.Add(contextCard, 0, 0);
        rightStack.Controls.Add(origCard, 0, 1);
        rightStack.Controls.Add(editCard, 0, 2);
        split.Panel2.Controls.Add(rightStack);
        split.Panel2.SizeChanged += (_, _) =>
        {
            int maxW = Math.Max(260, split.Panel2.ClientSize.Width - 42);
            _headerLbl.MaximumSize = new Size(maxW, 0);
            _conflictBanner.SetMaxTextWidth(maxW);
            _paramBanner.SetMaxTextWidth(maxW);
            _tagWarnBanner.SetMaxTextWidth(maxW);
        };

        // Bottom Status Bar
        var statusBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 28,
            BackColor = DarkTheme.BgStatus,
            Padding = new Padding(14, 5, 14, 3),
        };
        statusBar.Paint += (_, e) =>
        {
            using var pen = new Pen(DarkTheme.Border);
            e.Graphics.DrawLine(pen, 0, 0, statusBar.Width, 0);
        };
        _statusLbl.Dock = DockStyle.Fill;
        _statusLbl.BackColor = Color.Transparent;
        _statusLbl.ForeColor = DarkTheme.FgMuted;
        _statusLbl.Font = DarkTheme.FontUiSmall;
        statusBar.Controls.Add(_statusLbl);

        Controls.Add(split);
        Controls.Add(headerBar);
        Controls.Add(statusBar);
        MainMenuStrip = _menuStrip;

        SelectGameLangInCombo(_cfg.Language);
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
            if (_isLoading || !ConfirmDiscardUnsaved()) return;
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

        _miUndo.Click += (_, _) => UndoEdit();
        _miRedo.Click += (_, _) => RedoEdit();
        _miFindReplace.Click += (_, _) => OpenFindReplaceDialog();
        _miReviewDiff.Click += (_, _) => OpenDiffReviewDialog();
        _miAddEntry.Click += (_, _) => OpenAddEntryDialog();
        _miDeleteEntry.Click += (_, _) => DeleteCurrentEntry();
        _editMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            _miUndo, _miRedo, new ToolStripSeparator(),
            _miFindReplace, _miReviewDiff, new ToolStripSeparator(), _miAddEntry, _miDeleteEntry,
        });

        _miRefOff.Click += async (_, _) => await RunUiAsync(() => SetReferenceLanguageAsync(""));
        _miRefLang.DropDownItems.Add(_miRefOff);
        _miRefLang.DropDownItems.Add(new ToolStripSeparator());
        foreach (var l in TextMetadata.Languages)
        {
            string code = l.Code;
            var item = new ToolStripMenuItem(l.DisplayName);
            item.Click += async (_, _) => await RunUiAsync(() => SetReferenceLanguageAsync(code));
            _refLangItems.Add((code, item));
            _miRefLang.DropDownItems.Add(item);
        }

        foreach (var loc in Localization.Locales)
        {
            string code = loc.Code;
            var item = new ToolStripMenuItem(loc.Name);
            item.Click += (_, _) =>
            {
                if (string.Equals(code, _cfg.UiLanguage, StringComparison.OrdinalIgnoreCase))
                    return;
                _cfg.UiLanguage = code;
                ModProject.SaveConfig(_cfg);
                DiagnosticLogger.Action("UI", $"Switched UI language to {code}");
                ApplyUiLanguage();
            };
            _uiLangItems.Add((code, item));
            _miUiLang.DropDownItems.Add(item);
        }

        _miImportMissing.Click += async (_, _) => await RunUiAsync(ImportMissingFromEnglishAsync);
        _miRegInspector.Click += (_, _) => OpenRegulationInspectorDialog();
        _miExportDiag.Click += (_, _) => ExportDiagnosticReport();
        _miCheckUpdates.Click += async (_, _) => await RunUiAsync(() => CheckForUpdatesAsync(silentIfUpToDate: false));
        _toolsMenu.DropDownItems.AddRange(new ToolStripItem[]
        {
            _miUiLang, _miRefLang, _miImportMissing, _miRegInspector, new ToolStripSeparator(), _miExportDiag, _miCheckUpdates,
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
        Control? focused = GetFocusedLeafControl();
        if (keyData == (Keys.Control | Keys.Z) && focused is not TextBox { ReadOnly: false })
        {
            UndoEdit();
            return true;
        }
        if (keyData == (Keys.Control | Keys.Y) && focused is not TextBox { ReadOnly: false })
        {
            RedoEdit();
            return true;
        }
        if (keyData == (Keys.Control | Keys.A) && focused is TextBox tb)
        {
            tb.SelectAll();
            return true;
        }
        if (keyData == Keys.F10)
        {
            _menuStrip.Focus();
            _fileMenu.Select();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private Control? GetFocusedLeafControl()
    {
        Control? c = ActiveControl;
        while (c is IContainerControl cc && cc.ActiveControl is not null)
            c = cc.ActiveControl;
        return c;
    }

    private async Task RunUiAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("UI", "Unhandled async UI action exception", ex);
            if (!IsDisposed && IsHandleCreated)
            {
                MessageBox.Show(
                    this,
                    ex.Message + Environment.NewLine + Environment.NewLine + UiStrings.T(UiLang, "DiagErrorHint"),
                    UiStrings.T(UiLang, "LoadErrorTitle"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }

    private void SetBusyControlsEnabled(bool enabled)
    {
        _buildBtn.Enabled = enabled && !_isUpdating;
        _gameLangCombo.Enabled = enabled;
        _profileCombo.Enabled = enabled;
        _newProfileBtn.Enabled = enabled;
        _miBuild.Enabled = enabled && !_isUpdating;
        _miSettings.Enabled = enabled && !_isUpdating;
        _miProfiles.Enabled = enabled;
        _miImport.Enabled = enabled;
        _miImportMissing.Enabled = enabled;
        _miRefLang.Enabled = enabled;
    }

    private void ApplyUiLanguage()
    {
        _profileLbl.Text = UiStrings.T(UiLang, "ProfileLbl");
        _toolTip.SetToolTip(_newProfileBtn, UiStrings.T(UiLang, "ProfileNewBtn"));
        RefreshProfileCombo();
        _searchLbl.Text = UiStrings.T(UiLang, "Search");
        _toolTip.SetToolTip(_clearSearchBtn, UiStrings.T(UiLang, "Clear"));
        _langLbl.Text = UiStrings.T(UiLang, "GameLang");
        _catLbl.Text = UiStrings.T(UiLang, "Category");
        _hideInfusionsChk.Text = UiStrings.T(UiLang, "HideInfusions");
        _hidePlaceholdersChk.Text = UiStrings.T(UiLang, "HidePlaceholders");
        _clearSpeakerBtn.Text = UiStrings.T(UiLang, "NpcClearFilter");
        UpdateBuildButtonText();

        _listView.Columns[0].Text = " ";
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

        RefreshCategoryCombo();
        RefreshNpcSpeakerCombo();
        UpdateNpcSpeakerFilterVisibility();
        UpdateEditedCounter();

        if (_selectedKey is null)
        {
            _headerLbl.ForeColor = DarkTheme.FgMuted;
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

    private void FitListTextColumn()
    {
        if (_listView.Columns.Count < 5 || _listView.ClientSize.Width <= 80)
            return;
        int w = _listView.ClientSize.Width - 6;
        int c0 = 26;
        int c2 = w < 560 ? 74 : 78;
        int c1 = w < 560 ? 102 : 142;
        int c3 = w < 560 ? 96 : 136;
        int c4 = Math.Max(100, w - (c0 + c1 + c2 + c3));

        _listView.BeginUpdate();
        try
        {
            _listView.Columns[4].Width = c4;
            _listView.Columns[0].Width = c0;
            _listView.Columns[1].Width = c1;
            _listView.Columns[2].Width = c2;
            _listView.Columns[3].Width = c3;
        }
        finally
        {
            _listView.EndUpdate();
        }
        DarkTheme.SetScrollBarVisible(_listView, vertical: false, visible: false);
    }

    private void SyncListViewVerticalScrollBar()
    {
        if (!_listView.IsHandleCreated || _listView.IsDisposed)
            return;
        int rowH = _filteredEntries.Count > 0
            ? Math.Max(18, _listView.GetItemRect(0).Height)
            : Math.Max(22, (int)Math.Ceiling(_listView.Font.Height * 1.45f));
        int visRows = Math.Max(1, (_listView.ClientSize.Height - rowH - 6) / rowH);
        if (_filteredEntries.Count <= visRows)
            DarkTheme.SetScrollBarVisible(_listView, vertical: true, visible: false);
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
        if (_isLoading)
        {
            SelectGameLangInCombo(_cfg.Language);
            return;
        }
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
        await RunUiAsync(ReloadArchivesAsync);
    }

    private async Task ReloadArchivesAsync()
    {
        if (_isLoading)
            return;
        _isLoading = true;
        SetBusyControlsEnabled(false);
        _statusLbl.Text = UiStrings.T(UiLang, "Loading");
        var sw = Stopwatch.StartNew();

        var cfgSnapshot = CloneAppConfig(_cfg);
        var overridesSnapshot = CloneOverrides(_overrides);
        Bhd5Reader? prevBhd5 = _bhd5;
        string? prevBhd5Dir = _bhd5GameDir;
        string? prevOodlePath = _oodle?.DllPath;

        DiagnosticLogger.Info("Load", $"ReloadArchivesAsync started for lang={cfgSnapshot.Language}");

        try
        {
            var result = await Task.Run(() =>
                BuildIndexData(cfgSnapshot, overridesSnapshot, prevBhd5, prevBhd5Dir, prevOodlePath));

            if (IsDisposed || !IsHandleCreated)
            {
                result.NewOodle?.Dispose();
                return;
            }

            if (result.DetectedGameDir is not null && string.IsNullOrWhiteSpace(_cfg.GameDir))
            {
                _cfg.GameDir = result.DetectedGameDir;
                ModProject.SaveConfig(_cfg);
            }

            if (result.NewOodle is not null)
            {
                _oodle?.Dispose();
                _oodle = result.NewOodle;
            }
            else if (result.ClearOodle)
            {
                _oodle?.Dispose();
                _oodle = null;
            }

            _bhd5 = result.Bhd5;
            _bhd5GameDir = result.Bhd5GameDir;
            _seamlessLocale = result.SeamlessLocale;
            _regulation = result.Regulation;
            _mergedArchives = result.MergedArchives;
            _conflicts = result.Conflicts;
            _referenceMap = result.ReferenceMap;
            _allEntries = result.Entries;
            _entryMap = result.EntryMap;
            _sameTextGroups = result.SameTextGroups;
            _presentFmgs = result.PresentFmgs;
            _speakers = result.Speakers;
            _speakerTalkCounts = result.SpeakerTalkCounts;
            _activeSpeakerKey = null;
            _loadedSourcesDesc = result.SourcesDesc;
            _history.Clear();
            DiagnosticLogger.Info("Load", $"ReloadArchivesAsync finished in {sw.ElapsedMilliseconds}ms: entries={_allEntries.Count}, conflicts={_conflicts.Count}, sources={_loadedSourcesDesc}");

            ClearEditorPanel();

            if (_conflicts.Count == 0)
                _onlyConflictsChk.Checked = false;
            _onlyConflictsChk.Visible = _conflicts.Count > 0;

            ApplyReferenceLayout();
            RefreshCategoryCombo();
            RefreshNpcSpeakerCombo();
            UpdateNpcSpeakerFilterVisibility();
            UpdateEditedCounter();
            UpdateUndoRedoMenus();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Load", "ReloadArchivesAsync failed", ex);
            if (IsDisposed || !IsHandleCreated)
                return;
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
            if (!IsDisposed)
                SetBusyControlsEnabled(true);
        }
    }

    private static AppConfig CloneAppConfig(AppConfig src) => new()
    {
        GameDir = src.GameDir,
        ModOverlayDir = src.ModOverlayDir,
        OutputDir = src.OutputDir,
        Language = src.Language,
        UiLanguage = src.UiLanguage,
        Compression = src.Compression,
        SeamlessCoopDir = src.SeamlessCoopDir,
        ReferenceLanguage = src.ReferenceLanguage,
        CheckUpdatesOnStartup = src.CheckUpdatesOnStartup,
        ActiveProfile = src.ActiveProfile,
    };

    private static OverridesDocument CloneOverrides(OverridesDocument src)
    {
        var copy = new OverridesDocument { Version = src.Version };
        foreach (string arch in new[] { "item", "menu", SeamlessCoopLocale.ArchiveKey })
        {
            var dstArch = copy.GetArchiveMap(arch);
            foreach (var (fmg, idMap) in src.GetArchiveMap(arch))
                dstArch[fmg] = new Dictionary<string, string>(idMap, StringComparer.Ordinal);
        }
        foreach (var (arch, fmgMap) in src.Deleted)
        {
            var dstArch = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (fmg, ids) in fmgMap)
                dstArch[fmg] = new List<string>(ids);
            copy.Deleted[arch] = dstArch;
        }
        return copy;
    }

    private static string? GetOverrideFrom(OverridesDocument ovDoc, string archive, string fmgName, string idKey)
    {
        var map = ovDoc.GetArchiveMap(archive);
        if (map.TryGetValue(fmgName, out var idMap) && idMap.TryGetValue(idKey, out string? val))
            return val;
        return null;
    }

    private (
        Bhd5Reader? Bhd5,
        string? Bhd5GameDir,
        OodleNative? NewOodle,
        bool ClearOodle,
        string? DetectedGameDir,
        LoadedSeamlessLocale? SeamlessLocale,
        RegulationIndex? Regulation,
        Dictionary<string, MergedArchive> MergedArchives,
        Dictionary<(string, string, string), MergeConflict> Conflicts,
        Dictionary<(string, string, string), string> ReferenceMap,
        List<EntryRecord> Entries,
        Dictionary<(string, string, string), EntryRecord> EntryMap,
        Dictionary<(string, string, string), List<string>> SameTextGroups,
        List<string> PresentFmgs,
        List<SpeakerOption> Speakers,
        Dictionary<string, int> SpeakerTalkCounts,
        string SourcesDesc) BuildIndexData(
        AppConfig cfg,
        OverridesDocument ovSnapshot,
        Bhd5Reader? prevBhd5,
        string? prevBhd5Dir,
        string? prevOodlePath)
    {
        string? detectedGameDir = null;
        string? gameDir = GameLocator.FindGameDirectory(cfg.GameDir);
        if (gameDir is not null && string.IsNullOrWhiteSpace(cfg.GameDir))
        {
            detectedGameDir = gameDir;
            cfg.GameDir = gameDir;
        }

        string? oodlePath = GameLocator.FindOodleDll(gameDir);
        OodleNative? localOodle = null;
        bool clearOodle = false;
        OodleNative? activeOodle = _oodle;

        if (!string.Equals(oodlePath, prevOodlePath, StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(oodlePath))
            {
                localOodle = OodleNative.TryLoad(oodlePath);
                activeOodle = localOodle;
            }
            else
            {
                activeOodle = null;
                clearOodle = true;
            }
        }

        try
        {
            Bhd5Reader? bhd5 = null;
            string? bhd5Dir = null;
            if (gameDir is not null && GameLocator.IsValidGameDirectory(gameDir))
            {
                if (prevBhd5 is not null && string.Equals(prevBhd5Dir, gameDir, StringComparison.OrdinalIgnoreCase))
                {
                    bhd5 = prevBhd5;
                    bhd5Dir = prevBhd5Dir;
                }
                else
                {
                    bhd5 = Bhd5Reader.Open(gameDir);
                    bhd5Dir = gameDir;
                }
            }

            var mergedArchives = new Dictionary<string, MergedArchive>(StringComparer.OrdinalIgnoreCase);
            var conflicts = new Dictionary<(string, string, string), MergeConflict>();
            var layerOrder = new List<string>();

            foreach (string key in new[] { "item", "menu" })
            {
                MergedArchive? merged = ModProject.LoadMergedArchive(cfg, bhd5, activeOodle, cfg.Language, key);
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
            string? seamlessDir = SeamlessCoopLocale.FindLocaleDirectory(cfg.SeamlessCoopDir, gameDir, cfg.ModOverlayDir);
            if (seamlessDir is not null)
            {
                seamlessLocale = SeamlessCoopLocale.Load(seamlessDir, cfg.Language);
                if (seamlessLocale is not null)
                    layerOrder.Add("Seamless Co-op");
            }

            if (mergedArchives.Count == 0 && seamlessLocale is null)
                throw new FileNotFoundException(UiStrings.T(cfg.UiLanguage, "NoSourceError"));

            RegulationIndex? regulation = RegulationReader.TryLoad(cfg.ModOverlayDir, gameDir, activeOodle);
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

            string? ResolveNpcName(int npcId)
            {
                if (mergedArchives.TryGetValue("item", out var itemArch))
                {
                    string idKey = npcId.ToString();
                    foreach (string suffix in new[] { "_dlc02", "_dlc01", "" })
                    {
                        string cand = TextMetadata.ApplyDlcSuffix("NpcName.fmg", suffix);
                        string? ov = GetOverrideFrom(ovSnapshot, "item", cand, idKey);
                        if (!string.IsNullOrWhiteSpace(ov))
                            return ov;
                        if (itemArch.Fmgs.TryGetValue(cand, out var tbl) && tbl.TryGetValue(npcId, out string? txt) && !string.IsNullOrWhiteSpace(txt))
                            return txt;
                    }
                }
                return null;
            }

            foreach (var (archiveKey, merged) in mergedArchives)
            {
                var fmgDict = merged.Fmgs;
                foreach (var (fmgName, idMap) in fmgDict)
                {
                    if (idMap.Count > 0)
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
                        };
                        if (NpcDialogueMapper.IsTalkMsgFmg(fmgName))
                        {
                            PopulateSpeakerRecord(rec, regHint?.SearchTag, ovSnapshot, ResolveNpcName, entry => ResolveAnyFmgName("NpcName.fmg", entry));
                        }
                        else
                        {
                            string ov = GetOverrideFrom(ovSnapshot, archiveKey, fmgName, idKey) ?? "";
                            string baseBlob = TextMetadata.NormalizeSearch($"{idKey} {linkedName} {srcLabel} {regHint?.SearchTag} {orig}");
                            rec.BaseSearchBlob = baseBlob;
                            rec.SearchBlob = ov.Length == 0 ? baseBlob : TextMetadata.NormalizeSearch($"{baseBlob} {ov}");
                        }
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

                    string ov = GetOverrideFrom(ovSnapshot, SeamlessCoopLocale.ArchiveKey, catName, key) ?? "";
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

            var refMap = TranslationHelper.LoadReferenceMap(cfg, bhd5, activeOodle, cfg.ReferenceLanguage, gameDir);

            // Materialize any custom/added/deleted override IDs not already present in base archives
            MaterializeCustomOverrides(entries, entryMap, presentSet, ovSnapshot, ResolveNpcName);

            entries.Sort((a, b) =>
            {
                int cmp = TextMetadata.GetFmgOrder(a.FmgName).CompareTo(TextMetadata.GetFmgOrder(b.FmgName));
                return cmp != 0 ? cmp : a.Tid.CompareTo(b.Tid);
            });

            var orderedPresent = presentSet
                .OrderBy(TextMetadata.GetFmgOrder)
                .ThenBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var (speakers, speakerTalkCounts) = BuildSpeakerCatalog(entries);
            string desc = layerOrder.Count > 0 ? string.Join(" + ", layerOrder) : "Vanilla Data0.bdt";
            return (bhd5, bhd5Dir, localOodle, clearOodle, detectedGameDir, seamlessLocale, regulation, mergedArchives, conflicts, refMap, entries, entryMap, sameTextGroups, orderedPresent, speakers, speakerTalkCounts, desc);
        }
        catch
        {
            localOodle?.Dispose();
            throw;
        }
    }

    private static void PopulateSpeakerRecord(
        EntryRecord rec,
        string? regSearchTag,
        OverridesDocument ovSnapshot,
        Func<int, string?> resolveLiveNpcName,
        Func<int, string?>? resolveOrigNpcName)
    {
        string speakerAliases = "";
        var sp = NpcDialogueMapper.ResolveSpeaker(rec.Tid, resolveLiveNpcName);
        if (sp is { } spInfo)
        {
            rec.LinkedName = spInfo.DisplayName;
            rec.SpeakerKey = spInfo.SpeakerKey;
            rec.SpeakerNpcNameId = spInfo.PrimaryNpcNameId;
            speakerAliases = spInfo.SearchAliases;
            if (spInfo.PrimaryNpcNameId > 0 && resolveOrigNpcName is not null)
            {
                string? origNpc = resolveOrigNpcName(spInfo.PrimaryNpcNameId);
                if (!string.IsNullOrWhiteSpace(origNpc) &&
                    !string.Equals(origNpc.Trim(), spInfo.DisplayName, StringComparison.OrdinalIgnoreCase))
                {
                    speakerAliases = string.IsNullOrEmpty(speakerAliases)
                        ? origNpc.Trim()
                        : $"{speakerAliases} {origNpc.Trim()}";
                }
            }
        }
        else
        {
            rec.LinkedName = "";
            rec.SpeakerKey = "";
            rec.SpeakerNpcNameId = 0;
        }

        string ov = GetOverrideFrom(ovSnapshot, rec.Archive, rec.FmgName, rec.IdKey) ?? "";
        string srcPart = rec.IsCustomEntry ? "Custom" : $"{rec.SourceLabel} {regSearchTag}";
        string baseBlob = TextMetadata.NormalizeSearch($"{rec.IdKey} {rec.LinkedName} {srcPart} {speakerAliases} {rec.OrigText}");
        rec.BaseSearchBlob = baseBlob;
        rec.SearchBlob = ov.Length == 0 ? baseBlob : TextMetadata.NormalizeSearch($"{baseBlob} {ov}");
    }

    private static (List<SpeakerOption> Speakers, Dictionary<string, int> Counts) BuildSpeakerCatalog(List<EntryRecord> entries)
    {
        var stats = new Dictionary<string, (string DisplayName, int Count, bool IsGenericGroup)>(StringComparer.Ordinal);
        foreach (var rec in entries)
        {
            if (string.IsNullOrEmpty(rec.SpeakerKey) || rec.IsPlaceholder || !NpcDialogueMapper.IsTalkMsgFmg(rec.FmgName))
                continue;
            string name = string.IsNullOrWhiteSpace(rec.LinkedName) ? rec.SpeakerKey : rec.LinkedName;
            if (stats.TryGetValue(rec.SpeakerKey, out var cur))
                stats[rec.SpeakerKey] = (cur.DisplayName, cur.Count + 1, cur.IsGenericGroup);
            else
                stats[rec.SpeakerKey] = (name, 1, NpcDialogueMapper.ResolveSpeaker(rec.Tid, _ => null)?.IsGenericGroup ?? false);
        }

        var speakers = stats
            .Select(kv => new SpeakerOption(kv.Key, kv.Value.DisplayName, kv.Value.Count, kv.Value.IsGenericGroup))
            .OrderBy(s => s.IsGenericGroup)
            .ThenBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var counts = stats.ToDictionary(kv => kv.Key, kv => kv.Value.Count, StringComparer.Ordinal);
        return (speakers, counts);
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
            rec.SearchBlob = string.IsNullOrEmpty(newText)
                ? rec.BaseSearchBlob
                : TextMetadata.NormalizeSearch($"{rec.BaseSearchBlob} {newText}");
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

        string? targetFmg = GetSelectedCategoryFmg();

        bool onlyEdited = _onlyEditedChk.Checked;
        bool onlyConflicts = _onlyConflictsChk.Checked;
        bool hideInfusions = _hideInfusionsChk.Checked;
        bool hidePlaceholders = _hidePlaceholdersChk.Checked;

        var matches = new List<EntryRecord>(Math.Min(_allEntries.Count, 2048));
        foreach (var rec in _allEntries)
        {
            if (targetFmg is not null && !string.Equals(rec.FmgName, targetFmg, StringComparison.OrdinalIgnoreCase))
                continue;
            if (_activeSpeakerKey is not null && !string.Equals(rec.SpeakerKey, _activeSpeakerKey, StringComparison.Ordinal))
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

        _suppressListSelection = true;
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
            _suppressListSelection = false;
        }
        _listView.Invalidate();
        FitListTextColumn();
        SyncListViewVerticalScrollBar();
        if (_listView.IsHandleCreated && !_listView.IsDisposed)
        {
            _listView.BeginInvoke(() =>
            {
                if (_listView.IsDisposed || !_listView.IsHandleCreated)
                    return;
                FitListTextColumn();
                SyncListViewVerticalScrollBar();
            });
        }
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

    private void OnListDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        if (e.ItemIndex < 0 || e.ItemIndex >= _filteredEntries.Count)
            return;

        EntryRecord rec = _filteredEntries[e.ItemIndex];
        bool isDeleted = _overrides.IsDeleted(rec.Archive, rec.FmgName, rec.IdKey);
        bool isEdited = isDeleted || GetOverride(rec.Archive, rec.FmgName, rec.IdKey) is not null;
        bool isSel = _listView.SelectedIndices.Contains(e.ItemIndex);

        Color bg = isSel ? DarkTheme.BgRowSelected : DarkTheme.BgInput;
        using (var bgBrush = new SolidBrush(bg))
            e.Graphics.FillRectangle(bgBrush, e.Bounds);

        using (var rowSepPen = new Pen(Color.FromArgb(32, 36, 44)))
            e.Graphics.DrawLine(rowSepPen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

        if (e.ColumnIndex == 0)
        {
            if (isSel)
            {
                using var selBar = new SolidBrush(DarkTheme.FgAccent);
                e.Graphics.FillRectangle(selBar, e.Bounds.Left, e.Bounds.Top + 2, 3, Math.Max(4, e.Bounds.Height - 4));
            }

            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int cx = e.Bounds.Left + e.Bounds.Width / 2;
            int cy = e.Bounds.Top + e.Bounds.Height / 2;
            if (isDeleted)
            {
                using var p = new Pen(DarkTheme.FgDeleted, 1.7f);
                e.Graphics.DrawLine(p, cx - 3, cy - 3, cx + 3, cy + 3);
                e.Graphics.DrawLine(p, cx + 3, cy - 3, cx - 3, cy + 3);
            }
            else if (isEdited)
            {
                using var halo = new SolidBrush(Color.FromArgb(55, DarkTheme.FgEdited));
                e.Graphics.FillEllipse(halo, cx - 5, cy - 5, 10, 10);
                using var dot = new SolidBrush(DarkTheme.FgEdited);
                e.Graphics.FillEllipse(dot, cx - 3, cy - 3, 6, 6);
            }
            else if (rec.Conflict is not null)
            {
                var pts = new[]
                {
                    new Point(cx, cy - 4),
                    new Point(cx + 4, cy),
                    new Point(cx, cy + 4),
                    new Point(cx - 4, cy),
                };
                using var amb = new SolidBrush(DarkTheme.FgConflict);
                e.Graphics.FillPolygon(amb, pts);
            }
            return;
        }

        Color fg;
        Font f = DarkTheme.FontList;
        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        switch (e.ColumnIndex)
        {
            case 1:
                fg = isSel ? DarkTheme.FgText : DarkTheme.FgMuted;
                flags |= TextFormatFlags.Left;
                break;
            case 2:
                fg = isSel ? DarkTheme.FgAccent : DarkTheme.FgMuted;
                f = DarkTheme.FontMono;
                flags |= TextFormatFlags.Right;
                break;
            case 3:
                fg = DarkTheme.FgAccent;
                flags |= TextFormatFlags.Left;
                break;
            default:
                fg = isDeleted ? DarkTheme.FgDeleted : (isEdited ? DarkTheme.FgEdited : (rec.Conflict is not null ? DarkTheme.FgConflict : DarkTheme.FgText));
                flags |= TextFormatFlags.Left;
                break;
        }

        var textBounds = Rectangle.Inflate(e.Bounds, -7, 0);
        TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", f, textBounds, fg, flags);
    }

    private void OnListSelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_suppressListSelection || _listView.SelectedIndices.Count == 0)
            return;
        int idx = _listView.SelectedIndices[0];
        if (idx < 0 || idx >= _filteredEntries.Count)
            return;

        var rec = _filteredEntries[idx];
        if (rec.Key == _selectedKey)
            return;
        if (!ConfirmDiscardUnsaved())
        {
            _suppressListSelection = true;
            try
            {
                _listView.SelectedIndices.Clear();
                if (_selectedKey is not null && _entryMap.TryGetValue(_selectedKey.Value, out var prevRec))
                {
                    int prevIdx = _filteredEntries.IndexOf(prevRec);
                    if (prevIdx >= 0)
                    {
                        _listView.SelectedIndices.Add(prevIdx);
                        _listView.EnsureVisible(prevIdx);
                    }
                }
            }
            finally
            {
                _suppressListSelection = false;
            }
            return;
        }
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
            _suppressListSelection = true;
            try
            {
                _listView.SelectedIndices.Clear();
                if (idx >= 0)
                {
                    _listView.SelectedIndices.Add(idx);
                    _listView.EnsureVisible(idx);
                }
            }
            finally
            {
                _suppressListSelection = false;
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
        _headerLbl.ForeColor = DarkTheme.FgAccent;
        _headerLbl.Text = title;

        if (rec.Conflict is not null)
        {
            _conflictBanner.BannerText = string.Format(
                UiStrings.T(UiLang, "ConflictBanner"),
                rec.Conflict.PreviousMod,
                rec.Conflict.WinnerMod);
            _conflictBanner.Visible = true;
        }
        else
        {
            _conflictBanner.BannerText = "";
            _conflictBanner.Visible = false;
        }

        ParamHintResult? regHint = (_regulation is not null && rec.Archive != SeamlessCoopLocale.ArchiveKey)
            ? _regulation.GetHint(rec.FmgName, rec.Tid, ResolveLiveEntryText)
            : null;
        if (regHint is not null)
        {
            _paramBanner.BannerText = $"{UiStrings.T(UiLang, "RegBannerPrefix")} [{_regulation!.SourceLabel}]: {regHint.Summary}";
            _paramBanner.Visible = true;
        }
        else
        {
            _paramBanner.BannerText = "";
            _paramBanner.Visible = false;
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
        while (_relatedPanel.Controls.Count > 0)
        {
            Control old = _relatedPanel.Controls[0];
            _relatedPanel.Controls.RemoveAt(0);
            old.Dispose();
        }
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
                    var btn = CreateRelatedChipButton(UiStrings.GetTabLabel(tabKey, UiLang), selected: targetRec.Key == rec.Key);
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
                var btn = CreateRelatedChipButton(UiStrings.GetTabLabel(tabKey, UiLang), selected: targetRec.Key == rec.Key);
                var targetKey = targetRec.Key;
                btn.Click += (_, _) => SelectEntryByKey(targetKey);
                _relatedPanel.Controls.Add(btn);
            }
            _relatedPanel.Visible = any;
            return;
        }

        if (NpcDialogueMapper.IsTalkMsgFmg(rec.FmgName))
        {
            bool any = false;
            var (baseFmg, dlcSuffix) = TextMetadata.SplitDlcSuffix(rec.FmgName);
            string mainFmg = TextMetadata.ApplyDlcSuffix("TalkMsg.fmg", dlcSuffix);
            string altFmg = TextMetadata.ApplyDlcSuffix("TalkMsg_FemalePC_Alt.fmg", dlcSuffix);
            if (!TryFindTargetRec(rec.Archive, mainFmg, rec.Tid, out var mainRec) && dlcSuffix.Length > 0)
                TryFindTargetRec(rec.Archive, "TalkMsg.fmg", rec.Tid, out mainRec);
            if (!TryFindTargetRec(rec.Archive, altFmg, rec.Tid, out var altRec) && dlcSuffix.Length > 0)
                TryFindTargetRec(rec.Archive, "TalkMsg_FemalePC_Alt.fmg", rec.Tid, out altRec);

            if (mainRec is not null && altRec is not null)
            {
                any = true;
                var mainBtn = CreateRelatedChipButton(UiStrings.GetTabLabel("TalkMain", UiLang), selected: mainRec.Key == rec.Key);
                var mainKey = mainRec.Key;
                mainBtn.Click += (_, _) => SelectEntryByKey(mainKey);
                _relatedPanel.Controls.Add(mainBtn);

                var altBtn = CreateRelatedChipButton(UiStrings.GetTabLabel("TalkFemaleAlt", UiLang), selected: altRec.Key == rec.Key);
                var altKey = altRec.Key;
                altBtn.Click += (_, _) => SelectEntryByKey(altKey);
                _relatedPanel.Controls.Add(altBtn);
            }

            if (rec.SpeakerNpcNameId > 0 && TryFindNpcNameRec(rec.SpeakerNpcNameId, out var npcRec) && npcRec is not null)
            {
                any = true;
                var npcBtn = CreateRelatedChipButton(UiStrings.T(UiLang, "NpcNameBtn"), selected: false);
                var npcKey = npcRec.Key;
                npcBtn.Click += (_, _) => SelectEntryByKey(npcKey);
                _relatedPanel.Controls.Add(npcBtn);
            }

            if (!string.IsNullOrEmpty(rec.SpeakerKey) &&
                _speakerTalkCounts.TryGetValue(rec.SpeakerKey, out int lineCount) &&
                lineCount > 0)
            {
                any = true;
                string label = string.Format(UiStrings.T(UiLang, "NpcLinesBtn"), lineCount);
                bool isActive = string.Equals(_activeSpeakerKey, rec.SpeakerKey, StringComparison.Ordinal);
                var linesBtn = CreateRelatedChipButton(label, selected: isActive);
                string spKey = rec.SpeakerKey;
                linesBtn.Click += (_, _) => FilterByNpcSpeaker(spKey);
                _relatedPanel.Controls.Add(linesBtn);
            }

            _relatedPanel.Visible = any;
            return;
        }

        if (NpcDialogueMapper.IsNpcNameFmg(rec.FmgName))
        {
            string? spKey = NpcDialogueMapper.TryGetSpeakerKeyForNpcNameId(rec.Tid);
            if (spKey is not null && _speakerTalkCounts.TryGetValue(spKey, out int lineCount) && lineCount > 0)
            {
                string label = string.Format(UiStrings.T(UiLang, "NpcLinesBtn"), lineCount);
                bool isActive = string.Equals(_activeSpeakerKey, spKey, StringComparison.Ordinal);
                var linesBtn = CreateRelatedChipButton(label, selected: isActive);
                linesBtn.Click += (_, _) => FilterByNpcSpeaker(spKey);
                _relatedPanel.Controls.Add(linesBtn);
                _relatedPanel.Visible = true;
                return;
            }
        }

        _relatedPanel.Visible = false;
    }

    private static PillButton CreateRelatedChipButton(string text, bool selected)
    {
        return new PillButton
        {
            Text = text,
            Variant = PillVariant.TabChip,
            IsSelectedChip = selected,
            AutoSize = true,
            MinimumSize = new Size(76, 26),
            Padding = new Padding(10, 2, 10, 2),
            CornerRadius = 4,
            Margin = new Padding(0, 0, 6, 4),
        };
    }

    private bool TryFindNpcNameRec(int npcId, out EntryRecord? npcRec)
    {
        string idKey = npcId.ToString();
        foreach (string suffix in new[] { "_dlc02", "_dlc01", "" })
        {
            string cand = TextMetadata.ApplyDlcSuffix("NpcName.fmg", suffix);
            if (_entryMap.TryGetValue(("item", cand, idKey), out npcRec))
                return true;
        }
        npcRec = null;
        return false;
    }

    private string? GetSelectedCategoryFmg()
    {
        return _categoryCombo.SelectedIndex > 0 && _categoryCombo.SelectedIndex - 1 < _presentFmgs.Count
            ? _presentFmgs[_categoryCombo.SelectedIndex - 1]
            : null;
    }

    private void RefreshNpcSpeakerCombo()
    {
        _suppressComboEvents = true;
        _npcSpeakerCombo.Items.Clear();
        _npcSpeakerCombo.Items.Add(string.Format(UiStrings.T(UiLang, "NpcFilterAll"), _speakers.Count));
        string otherLabel = UiStrings.T(UiLang, "NpcUnknownGroup");
        foreach (var sp in _speakers)
        {
            string prefix = sp.IsGenericGroup ? $"[{otherLabel}] " : "";
            _npcSpeakerCombo.Items.Add($"{prefix}{sp.DisplayName} ({sp.Count})");
        }

        int targetIdx = 0;
        if (_activeSpeakerKey is not null)
        {
            int idx = _speakers.FindIndex(s => string.Equals(s.SpeakerKey, _activeSpeakerKey, StringComparison.Ordinal));
            if (idx >= 0)
                targetIdx = idx + 1;
            else
                _activeSpeakerKey = null;
        }
        _npcSpeakerCombo.SelectedIndex = targetIdx;
        _suppressComboEvents = false;
    }

    private void UpdateNpcSpeakerFilterVisibility()
    {
        string? targetFmg = GetSelectedCategoryFmg();
        bool isTalkCat = targetFmg is not null && NpcDialogueMapper.IsTalkMsgFmg(targetFmg);
        bool showCombo = _speakers.Count > 0 && (isTalkCat || _activeSpeakerKey is not null);
        _npcSpeakerCombo.Visible = showCombo;
        _clearSpeakerBtn.Visible = _activeSpeakerKey is not null;
    }

    private void ClearActiveSpeakerSelection(bool applyFilter)
    {
        _activeSpeakerKey = null;
        _suppressComboEvents = true;
        if (_npcSpeakerCombo.Items.Count > 0)
            _npcSpeakerCombo.SelectedIndex = 0;
        _suppressComboEvents = false;
        UpdateNpcSpeakerFilterVisibility();
        if (applyFilter)
        {
            ApplyFilter();
            if (_selectedKey is not null && _entryMap.TryGetValue(_selectedKey.Value, out var curRec))
                RefreshRelatedTabs(curRec);
        }
    }

    private void FilterByNpcSpeaker(string speakerKey)
    {
        if (!ConfirmDiscardUnsaved())
            return;

        _activeSpeakerKey = speakerKey;
        string? curFmg = GetSelectedCategoryFmg();

        _suppressComboEvents = true;
        if (curFmg is not null && !NpcDialogueMapper.IsTalkMsgFmg(curFmg) && _categoryCombo.Items.Count > 0)
            _categoryCombo.SelectedIndex = 0;
        int idx = _speakers.FindIndex(s => string.Equals(s.SpeakerKey, speakerKey, StringComparison.Ordinal));
        if (idx >= 0 && idx + 1 < _npcSpeakerCombo.Items.Count)
            _npcSpeakerCombo.SelectedIndex = idx + 1;
        _suppressComboEvents = false;

        _searchTimer.Stop();
        if (!string.IsNullOrEmpty(_searchBox.Text))
            _searchBox.Text = "";
        _searchTimer.Stop();

        UpdateNpcSpeakerFilterVisibility();
        ApplyFilter();

        if (_filteredEntries.Count > 0 && _listView.SelectedIndices.Count == 0)
        {
            _listView.SelectedIndices.Add(0);
            _listView.EnsureVisible(0);
        }
        else if (_selectedKey is not null && _entryMap.TryGetValue(_selectedKey.Value, out var curRec))
        {
            RefreshRelatedTabs(curRec);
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
            _tagWarnBanner.BannerText = "";
            _tagWarnBanner.Visible = false;
            return;
        }

        string cur = _editBox.Text.Replace("\r\n", "\n");
        var report = TextValidator.Validate(rec.OrigText, cur, UiLang, checkBracePlaceholders: rec.Archive == SeamlessCoopLocale.ArchiveKey);
        if (report.Issues.Count == 0)
        {
            _tagWarnBanner.BannerText = "";
            _tagWarnBanner.Visible = false;
            return;
        }
        _tagWarnBanner.AccentColor = report.HasCrashRisk ? DarkTheme.FgError : DarkTheme.FgWarn;
        _tagWarnBanner.BannerText = string.Join(" | ", report.Issues.Select(i => i.Message));
        _tagWarnBanner.Visible = true;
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

    private void ClearEditorPanel()
    {
        _selectedKey = null;
        _dirtyEditor = false;
        _dirtyLbl.Text = "";
        _headerLbl.Text = UiStrings.T(UiLang, "SelectHint");
        _headerLbl.ForeColor = DarkTheme.FgMuted;
        _conflictBanner.BannerText = "";
        _conflictBanner.Visible = false;
        _paramBanner.BannerText = "";
        _paramBanner.Visible = false;
        _tagWarnBanner.BannerText = "";
        _tagWarnBanner.Visible = false;
        _origBox.Text = "";
        _refBox.Text = "";
        _suppressDirty = true;
        _editBox.Text = "";
        _suppressDirty = false;
        while (_relatedPanel.Controls.Count > 0)
        {
            Control old = _relatedPanel.Controls[0];
            _relatedPanel.Controls.RemoveAt(0);
            old.Dispose();
        }
        _relatedPanel.Visible = false;
        _syncCopiesChk.Checked = false;
        _syncCopiesChk.Visible = false;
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
        {
            SaveCurrentEntry();
            return true;
        }

        // Discard cleanly so subsequent selection changes do not prompt twice.
        if (_entryMap.TryGetValue(_selectedKey.Value, out var rec))
        {
            bool isDeleted = _overrides.IsDeleted(rec.Archive, rec.FmgName, rec.IdKey);
            string? saved = GetOverride(rec.Archive, rec.FmgName, rec.IdKey);
            string revertVal = (saved ?? rec.OrigText).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            _suppressDirty = true;
            _editBox.Text = revertVal;
            _suppressDirty = false;
            _dirtyEditor = false;
            _dirtyLbl.Text = isDeleted ? "✕ [DELETED]" : (saved is not null ? UiStrings.T(UiLang, "Saved") : "");
            RefreshTagWarning();
        }
        else
        {
            _dirtyEditor = false;
        }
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

        _miCheckUpdates.Enabled = false;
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
            _miSettings.Enabled = false;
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
                _miCheckUpdates.Enabled = true;
                SetBusyControlsEnabled(!_isLoading);
                if (!_isLoading)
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

        _miUndo.Text = UiStrings.T(UiLang, "MenuUndo");
        _miRedo.Text = UiStrings.T(UiLang, "MenuRedo");
        _miFindReplace.Text = UiStrings.T(UiLang, "MenuFindReplace");
        _miReviewDiff.Text = UiStrings.T(UiLang, "MenuReviewDiff");
        _miAddEntry.Text = UiStrings.T(UiLang, "MenuAddEntry");
        _miDeleteEntry.Text = UiStrings.T(UiLang, "MenuDeleteEntry");

        _miUiLang.Text = UiStrings.T(UiLang, "MenuUiLang");
        foreach (var (code, item) in _uiLangItems)
            item.Checked = string.Equals(code, UiLang, StringComparison.OrdinalIgnoreCase);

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
        _refHost.Visible = showRef;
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

        int reqVersion = ++_refLangRequestVersion;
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

        var cfgSnap = CloneAppConfig(_cfg);
        Bhd5Reader? bhd5 = _bhd5;
        OodleNative? oodle = _oodle;
        _statusLbl.Text = UiStrings.T(UiLang, "Loading");
        Cursor = Cursors.WaitCursor;
        try
        {
            string? gameDir = GameLocator.FindGameDirectory(cfgSnap.GameDir);
            var loadedMap = await Task.Run(() =>
                TranslationHelper.LoadReferenceMap(cfgSnap, bhd5, oodle, refLang, gameDir));
            if (IsDisposed || !IsHandleCreated || reqVersion != _refLangRequestVersion)
                return;

            _referenceMap = loadedMap;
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
            if (!IsDisposed && reqVersion == _refLangRequestVersion && !_isLoading)
            {
                Cursor = Cursors.Default;
                UpdateStatusBar();
            }
        }
    }

    private void UndoEdit()
    {
        if (!ConfirmDiscardUnsaved())
            return;
        EditBatch? b = _history.PopUndo();
        if (b is not null)
            ApplyEditBatch(b, isUndo: true);
    }

    private void RedoEdit()
    {
        if (!ConfirmDiscardUnsaved())
            return;
        EditBatch? b = _history.PopRedo();
        if (b is not null)
            ApplyEditBatch(b, isUndo: false);
    }

    private void ApplyEditBatch(EditBatch batch, bool isUndo)
    {
        bool needListRefresh = false;
        bool npcNameTouched = false;
        (string Archive, string FmgName, string IdKey)? jumpTo = null;

        foreach (var atom in batch.Changes)
        {
            if (NpcDialogueMapper.IsNpcNameFmg(atom.FmgName))
                npcNameTouched = true;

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
                string customBaseBlob = TextMetadata.NormalizeSearch($"{atom.IdKey} Custom");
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
                    BaseSearchBlob = customBaseBlob,
                    SearchBlob = string.IsNullOrEmpty(targetOv) ? customBaseBlob : TextMetadata.NormalizeSearch($"{customBaseBlob} {targetOv}"),
                };
                if (NpcDialogueMapper.IsTalkMsgFmg(atom.FmgName))
                    PopulateSpeakerRecord(newRec, null, _overrides, ResolveLiveNpcNameForTalk, ResolveOrigNpcNameForTalk);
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

        if (npcNameTouched)
            RefreshAllNpcSpeakerLinks();
        else if (needListRefresh)
            RefreshNpcSpeakerCatalogUi();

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

        if (needListRefresh || npcNameTouched || _onlyEditedChk.Checked)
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
        else
            ClearEditorPanel();
    }

    private string? ResolveLiveNpcNameForTalk(int npcId)
    {
        string idKey = npcId.ToString();
        foreach (string suffix in new[] { "_dlc02", "_dlc01", "" })
        {
            string cand = TextMetadata.ApplyDlcSuffix("NpcName.fmg", suffix);
            string? ov = GetOverride("item", cand, idKey);
            if (!string.IsNullOrWhiteSpace(ov))
                return ov;
            if (_entryMap.TryGetValue(("item", cand, idKey), out var npcRec) && !string.IsNullOrWhiteSpace(npcRec.OrigText))
                return npcRec.OrigText;
        }
        return null;
    }

    private string? ResolveOrigNpcNameForTalk(int npcId)
    {
        string idKey = npcId.ToString();
        foreach (string suffix in new[] { "_dlc02", "_dlc01", "" })
        {
            string cand = TextMetadata.ApplyDlcSuffix("NpcName.fmg", suffix);
            if (_entryMap.TryGetValue(("item", cand, idKey), out var npcRec) && !string.IsNullOrWhiteSpace(npcRec.OrigText))
                return npcRec.OrigText;
        }
        return null;
    }

    private void RefreshNpcSpeakerCatalogUi()
    {
        (_speakers, _speakerTalkCounts) = BuildSpeakerCatalog(_allEntries);
        RefreshNpcSpeakerCombo();
        UpdateNpcSpeakerFilterVisibility();
    }

    private void RefreshAllNpcSpeakerLinks()
    {
        foreach (var rec in _allEntries)
        {
            if (NpcDialogueMapper.IsTalkMsgFmg(rec.FmgName))
                PopulateSpeakerRecord(rec, null, _overrides, ResolveLiveNpcNameForTalk, ResolveOrigNpcNameForTalk);
        }
        RefreshNpcSpeakerCatalogUi();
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
                long cand = Math.Min((long)curRec.Tid + 10000, int.MaxValue - 1);
                if (cand < 0) cand = 10000;
                while (cand < int.MaxValue && _entryMap.ContainsKey((curRec.Archive, curRec.FmgName, cand.ToString())))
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
        if (_isLoading || !ConfirmDiscardUnsaved())
            return;

        SetBusyControlsEnabled(false);
        _statusLbl.Text = UiStrings.T(UiLang, "Loading");
        Cursor = Cursors.WaitCursor;
        List<MissingIdCandidate> missing;
        try
        {
            var cfgSnap = CloneAppConfig(_cfg);
            var ovSnap = CloneOverrides(_overrides);
            Bhd5Reader? bhd5 = _bhd5;
            OodleNative? oodle = _oodle;
            var mergedSnap = _mergedArchives;

            missing = await Task.Run(() =>
                TranslationHelper.FindMissingIdsFromLanguage(cfgSnap, bhd5, oodle, "engus", mergedSnap, ovSnap));
            if (IsDisposed || !IsHandleCreated)
                return;
            DiagnosticLogger.Info("Tools", $"ImportMissingFromEnglishAsync scanned: missing={missing.Count}");
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("Tools", "ImportMissingFromEnglishAsync failed", ex);
            if (!IsDisposed && IsHandleCreated)
            {
                MessageBox.Show(
                    this,
                    ex.Message + Environment.NewLine + Environment.NewLine + UiStrings.T(UiLang, "DiagErrorHint"),
                    UiStrings.T(UiLang, "LoadErrorTitle"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            return;
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusyControlsEnabled(true);
                Cursor = Cursors.Default;
                UpdateStatusBar();
            }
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
        ICollection<string> presentFmgs,
        OverridesDocument? ovDoc = null,
        Func<int, string?>? resolveNpcName = null)
    {
        var ovSource = ovDoc ?? _overrides;
        var npcResolver = resolveNpcName ?? ResolveLiveNpcNameForTalk;
        bool addedAny = false;
        int customSeq = 1000000 + entries.Count;
        foreach (string archKey in new[] { "item", "menu", SeamlessCoopLocale.ArchiveKey })
        {
            var ovKeysByFmg = new Dictionary<string, IEnumerable<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (fmgName, idMap) in ovSource.GetArchiveMap(archKey))
                ovKeysByFmg[fmgName] = idMap.Keys;

            if (ovSource.Deleted.TryGetValue(archKey, out var delArchMap))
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
                    string ovVal = GetOverrideFrom(ovSource, archKey, fmgName, idKey) ?? "";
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
                    if (NpcDialogueMapper.IsTalkMsgFmg(fmgName))
                        PopulateSpeakerRecord(rec, null, ovSource, npcResolver, ResolveOrigNpcNameForTalk);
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

    private void SwitchProfile(string targetProfileId, bool skipDiscardPrompt = false)
    {
        if (string.Equals(targetProfileId, _activeProfileId, StringComparison.OrdinalIgnoreCase))
            return;

        if (!skipDiscardPrompt && !ConfirmDiscardUnsaved())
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
            if (NpcDialogueMapper.IsTalkMsgFmg(rec.FmgName))
            {
                PopulateSpeakerRecord(rec, null, _overrides, ResolveLiveNpcNameForTalk, ResolveOrigNpcNameForTalk);
            }
            else
            {
                string ov = GetOverride(rec.Archive, rec.FmgName, rec.IdKey) ?? "";
                rec.SearchBlob = ov.Length == 0
                    ? rec.BaseSearchBlob
                    : TextMetadata.NormalizeSearch($"{rec.BaseSearchBlob} {ov}");
            }
        }

        int prevFmgCount = _presentFmgs.Count;
        if (MaterializeCustomOverrides(_allEntries, _entryMap, _presentFmgs, _overrides, ResolveLiveNpcNameForTalk))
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
        RefreshNpcSpeakerCatalogUi();
        ApplyFilter();

        if (_selectedKey is not null && _entryMap.ContainsKey(_selectedKey.Value))
            LoadEntryIntoEditor(_selectedKey.Value);
        else
            ClearEditorPanel();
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
        var manifestAfter = ProfileManager.LoadManifest();
        bool oldStillExists = manifestAfter.Profiles.Any(p => string.Equals(p.Id, _activeProfileId, StringComparison.OrdinalIgnoreCase));
        string currentManifestActive = ProfileManager.GetActiveProfile().Id;
        if (res == DialogResult.OK)
        {
            if (!string.Equals(dlg.SelectedProfileId, _activeProfileId, StringComparison.OrdinalIgnoreCase))
                SwitchProfile(dlg.SelectedProfileId, skipDiscardPrompt: !oldStillExists);
            else if (dlg.ProfilesChanged)
                RefreshProfileCombo();
        }
        else if (!string.Equals(currentManifestActive, _activeProfileId, StringComparison.OrdinalIgnoreCase))
        {
            SwitchProfile(currentManifestActive, skipDiscardPrompt: !oldStillExists);
        }
        else if (dlg.ProfilesChanged)
        {
            RefreshProfileCombo();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _searchTimer.Stop();
            _searchTimer.Dispose();
            _oodle?.Dispose();
            _oodle = null;
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
