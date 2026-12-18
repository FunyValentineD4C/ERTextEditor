using ERTextEditor.Core;

namespace ERTextEditor.UI;

public sealed class SettingsDialog : Form
{
    private readonly AppConfig _cfg;
    private readonly string _uiLang;

    private readonly TextBox _gameDirBox = new();
    private readonly TextBox _modDirBox = new();
    private readonly TextBox _outputDirBox = new();
    private readonly TextBox _seamlessDirBox = new();
    private readonly ComboBox _compCombo = new();
    private readonly CheckBox _checkUpdatesChk = new();

    public SettingsDialog(AppConfig cfg)
    {
        _cfg = cfg;
        _uiLang = cfg.UiLanguage;

        Text = UiStrings.T(_uiLang, "SettingsTitle");
        Width = 1020;
        Height = 450;
        MinimumSize = new Size(860, 430);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = DarkTheme.BgPanel;
        ForeColor = DarkTheme.FgText;
        Font = DarkTheme.FontUi;
        DarkTheme.EnableDarkTitleBar(this);

        BuildLayout();
    }

    private void BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16),
            ColumnCount = 4,
            RowCount = 9,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _gameDirBox.Text = _cfg.GameDir;
        _modDirBox.Text = _cfg.ModOverlayDir;
        _outputDirBox.Text = _cfg.OutputDir;
        _seamlessDirBox.Text = _cfg.SeamlessCoopDir;

        AddPathRow(layout, 0, "GameDirLbl", _gameDirBox, UiStrings.T(_uiLang, "AutoDetect"), () =>
        {
            string? found = GameLocator.FindGameDirectory();
            if (found is not null)
                _gameDirBox.Text = found;
        });

        AddPathRow(layout, 1, "ModDirLbl", _modDirBox, UiStrings.T(_uiLang, "ClearBtn"), () => _modDirBox.Text = "");
        AddPathRow(layout, 2, "OutputDirLbl", _outputDirBox, UiStrings.T(_uiLang, "ClearBtn"), () => _outputDirBox.Text = "build");
        AddPathRow(layout, 3, "SeamlessDirLbl", _seamlessDirBox, UiStrings.T(_uiLang, "AutoDetect"), () =>
        {
            string? found = SeamlessCoopLocale.FindLocaleDirectory("", _gameDirBox.Text.Trim(), _modDirBox.Text.Trim());
            if (found is not null)
                _seamlessDirBox.Text = found;
        });

        var compLbl = new Label
        {
            Text = UiStrings.T(_uiLang, "CompressionLbl"),
            UseMnemonic = false,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 10, 8),
        };
        layout.Controls.Add(compLbl, 0, 4);

        _compCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _compCombo.Dock = DockStyle.Fill;
        _compCombo.Margin = new Padding(0, 6, 0, 6);
        DarkTheme.StyleCombo(_compCombo);
        _compCombo.Items.Add(UiStrings.T(_uiLang, "CompKrak"));
        _compCombo.Items.Add(UiStrings.T(_uiLang, "CompZstd"));
        _compCombo.SelectedIndex = string.Equals(_cfg.Compression, "zstd", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        layout.Controls.Add(_compCombo, 1, 4);
        layout.SetColumnSpan(_compCombo, 3);

        _checkUpdatesChk.Text = UiStrings.T(_uiLang, "CheckUpdatesStartup");
        _checkUpdatesChk.UseMnemonic = false;
        _checkUpdatesChk.AutoSize = true;
        _checkUpdatesChk.Checked = _cfg.CheckUpdatesOnStartup;
        _checkUpdatesChk.Margin = new Padding(0, 8, 0, 4);
        layout.Controls.Add(_checkUpdatesChk, 0, 5);
        layout.SetColumnSpan(_checkUpdatesChk, 4);

        var hintLbl = new Label
        {
            Text = UiStrings.T(_uiLang, "SettingsHint"),
            UseMnemonic = false,
            ForeColor = DarkTheme.FgMuted,
            AutoSize = true,
            Margin = new Padding(0, 8, 0, 8),
        };
        layout.Controls.Add(hintLbl, 0, 6);
        layout.SetColumnSpan(hintLbl, 4);

        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0, 10, 0, 0),
        };

        var saveBtn = new Button { Text = UiStrings.T(_uiLang, "SaveAndReload"), UseMnemonic = false, AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
        DarkTheme.StyleButton(saveBtn, accent: true);
        saveBtn.Click += OnSaveClicked;

        var cancelBtn = new Button { Text = UiStrings.T(_uiLang, "Cancel"), UseMnemonic = false, AutoSize = true, Padding = new Padding(10, 4, 10, 4) };
        DarkTheme.StyleButton(cancelBtn);
        cancelBtn.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        btnPanel.Controls.Add(saveBtn);
        btnPanel.Controls.Add(cancelBtn);
        layout.Controls.Add(btnPanel, 0, 8);
        layout.SetColumnSpan(btnPanel, 4);

        Controls.Add(layout);
        AcceptButton = saveBtn;
        CancelButton = cancelBtn;

        void AdjustDialogHeight()
        {
            int prefH = layout.GetPreferredSize(new Size(ClientSize.Width, 0)).Height;
            if (prefH > ClientSize.Height)
                ClientSize = new Size(ClientSize.Width, prefH + 4);
        }
        Shown += (_, _) => AdjustDialogHeight();
    }

    private void AddPathRow(TableLayoutPanel layout, int row, string labelKey, TextBox box, string auxBtnText, Action auxAction)
    {
        var lbl = new Label
        {
            Text = UiStrings.T(_uiLang, labelKey),
            UseMnemonic = false,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 10, 8),
        };
        box.Dock = DockStyle.Fill;
        box.Margin = new Padding(0, 6, 6, 6);
        DarkTheme.StyleTextBox(box);

        var browseBtn = new Button { Text = UiStrings.T(_uiLang, "Browse"), UseMnemonic = false, AutoSize = true, Margin = new Padding(0, 4, 6, 4) };
        DarkTheme.StyleButton(browseBtn);
        browseBtn.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog();
            if (Directory.Exists(box.Text))
                dlg.InitialDirectory = box.Text;
            if (dlg.ShowDialog(this) == DialogResult.OK)
                box.Text = dlg.SelectedPath;
        };

        var auxBtn = new Button { Text = auxBtnText, UseMnemonic = false, AutoSize = true, Margin = new Padding(0, 4, 0, 4) };
        DarkTheme.StyleButton(auxBtn);
        auxBtn.Click += (_, _) => auxAction();

        layout.Controls.Add(lbl, 0, row);
        layout.Controls.Add(box, 1, row);
        layout.Controls.Add(browseBtn, 2, row);
        layout.Controls.Add(auxBtn, 3, row);
    }

    private void OnSaveClicked(object? sender, EventArgs e)
    {
        _cfg.GameDir = _gameDirBox.Text.Trim();
        _cfg.ModOverlayDir = _modDirBox.Text.Trim();
        _cfg.OutputDir = string.IsNullOrWhiteSpace(_outputDirBox.Text) ? "build" : _outputDirBox.Text.Trim();
        _cfg.SeamlessCoopDir = _seamlessDirBox.Text.Trim();
        _cfg.Compression = _compCombo.SelectedIndex == 1 ? "zstd" : "krak";
        _cfg.CheckUpdatesOnStartup = _checkUpdatesChk.Checked;
        ModProject.SaveConfig(_cfg);
        DialogResult = DialogResult.OK;
        Close();
    }
}
