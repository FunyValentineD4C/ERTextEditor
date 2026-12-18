using System.Text.RegularExpressions;
using ERTextEditor.Core;

namespace ERTextEditor.UI;

public sealed record FindReplaceCandidate(
    string Archive,
    string FmgName,
    string IdKey,
    string OrigText,
    string CurrentText,
    bool InFilteredScope);

public sealed record FindReplaceChange(
    string Archive,
    string FmgName,
    string IdKey,
    string OldText,
    string NewText);

public sealed class FindReplaceDialog : Form
{
    private readonly string _uiLang;
    private readonly IReadOnlyList<FindReplaceCandidate> _candidates;
    private readonly TextBox _findBox = new();
    private readonly TextBox _replaceBox = new();
    private readonly CheckBox _matchCaseChk = new();
    private readonly CheckBox _regexChk = new();
    private readonly CheckBox _filteredOnlyChk = new();
    private readonly CheckBox _skipCrashChk = new();
    private readonly ListView _previewList = new();
    private readonly Label _summaryLbl = new();
    private readonly Button _replaceBtn = new();

    private List<FindReplaceChange> _pendingChanges = new();
    private bool _previewDirty = true;

    public List<FindReplaceChange> AppliedChanges { get; private set; } = new();

    public FindReplaceDialog(IReadOnlyList<FindReplaceCandidate> candidates, string uiLang, string initialQuery = "")
    {
        _candidates = candidates;
        _uiLang = uiLang;

        Text = UiStrings.T(uiLang, "MenuFindReplace").Replace("...", "").Replace("(Ctrl+H)", "").Trim();
        Width = 880;
        Height = 580;
        MinimumSize = new Size(700, 450);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = DarkTheme.BgPanel;
        ForeColor = DarkTheme.FgText;
        Font = DarkTheme.FontUi;
        DarkTheme.EnableDarkTitleBar(this);

        if (!string.IsNullOrWhiteSpace(initialQuery))
            _findBox.Text = initialQuery;

        BuildLayout();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 1,
            RowCount = 5,
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Inputs
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Checkboxes
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Summary
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // Preview ListView
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Buttons

        var inputs = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 2,
        };
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var findLbl = new Label { Text = UiStrings.T(_uiLang, "FindLbl"), UseMnemonic = false, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 10, 6) };
        _findBox.Dock = DockStyle.Fill;
        _findBox.Margin = new Padding(0, 4, 0, 4);
        DarkTheme.StyleTextBox(_findBox);

        var repLbl = new Label { Text = UiStrings.T(_uiLang, "ReplaceLbl"), UseMnemonic = false, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 10, 6) };
        _replaceBox.Dock = DockStyle.Fill;
        _replaceBox.Margin = new Padding(0, 4, 0, 4);
        DarkTheme.StyleTextBox(_replaceBox);

        inputs.Controls.Add(findLbl, 0, 0);
        inputs.Controls.Add(_findBox, 1, 0);
        inputs.Controls.Add(repLbl, 0, 1);
        inputs.Controls.Add(_replaceBox, 1, 1);

        var opts = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Margin = new Padding(0, 8, 0, 4),
        };
        _matchCaseChk.Text = UiStrings.T(_uiLang, "MatchCaseChk");
        _matchCaseChk.UseMnemonic = false;
        _matchCaseChk.AutoSize = true;
        _matchCaseChk.Margin = new Padding(0, 2, 16, 2);

        _regexChk.Text = UiStrings.T(_uiLang, "RegexChk");
        _regexChk.UseMnemonic = false;
        _regexChk.AutoSize = true;
        _regexChk.Margin = new Padding(0, 2, 16, 2);

        _filteredOnlyChk.Text = UiStrings.T(_uiLang, "FilteredOnlyChk");
        _filteredOnlyChk.UseMnemonic = false;
        _filteredOnlyChk.AutoSize = true;
        _filteredOnlyChk.Checked = true;
        _filteredOnlyChk.Margin = new Padding(0, 2, 16, 2);

        _skipCrashChk.Text = UiStrings.T(_uiLang, "SkipCrashRiskChk");
        _skipCrashChk.UseMnemonic = false;
        _skipCrashChk.AutoSize = true;
        _skipCrashChk.Checked = true;
        _skipCrashChk.Margin = new Padding(0, 2, 0, 2);

        opts.Controls.Add(_matchCaseChk);
        opts.Controls.Add(_regexChk);
        opts.Controls.Add(_filteredOnlyChk);
        opts.Controls.Add(_skipCrashChk);

        void MarkPreviewDirty()
        {
            _previewDirty = true;
            _pendingChanges.Clear();
        }
        _findBox.TextChanged += (_, _) => MarkPreviewDirty();
        _replaceBox.TextChanged += (_, _) => MarkPreviewDirty();
        _matchCaseChk.CheckedChanged += (_, _) => MarkPreviewDirty();
        _regexChk.CheckedChanged += (_, _) => MarkPreviewDirty();
        _filteredOnlyChk.CheckedChanged += (_, _) => MarkPreviewDirty();
        _skipCrashChk.CheckedChanged += (_, _) => MarkPreviewDirty();

        _summaryLbl.AutoSize = true;
        _summaryLbl.UseMnemonic = false;
        _summaryLbl.ForeColor = DarkTheme.FgMuted;
        _summaryLbl.Margin = new Padding(0, 4, 0, 6);

        _previewList.Dock = DockStyle.Fill;
        _previewList.View = View.Details;
        _previewList.FullRowSelect = true;
        _previewList.BackColor = DarkTheme.BgInput;
        _previewList.ForeColor = DarkTheme.FgText;
        _previewList.BorderStyle = BorderStyle.FixedSingle;
        DarkTheme.EnableDarkListViewHeader(_previewList);
        _previewList.Columns.Add(UiStrings.T(_uiLang, "ColCategory"), 190);
        _previewList.Columns.Add(UiStrings.T(_uiLang, "ColId"), 100, HorizontalAlignment.Right);
        _previewList.Columns.Add(UiStrings.T(_uiLang, "DiffColBefore"), 265);
        _previewList.Columns.Add(UiStrings.T(_uiLang, "DiffColAfter"), 265);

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

        _replaceBtn.Text = UiStrings.T(_uiLang, "ReplaceAllBtn");
        _replaceBtn.UseMnemonic = false;
        _replaceBtn.AutoSize = true;
        _replaceBtn.Padding = new Padding(8, 4, 8, 4);
        DarkTheme.StyleButton(_replaceBtn, accent: true);
        _replaceBtn.Click += (_, _) =>
        {
            if (_previewDirty || _pendingChanges.Count == 0)
            {
                if (!ComputePreview())
                    return;
            }
            if (_pendingChanges.Count == 0)
                return;
            AppliedChanges = _pendingChanges;
            DialogResult = DialogResult.OK;
            Close();
        };

        var previewBtn = new Button { Text = UiStrings.T(_uiLang, "PreviewBtn"), UseMnemonic = false, AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        DarkTheme.StyleButton(previewBtn);
        previewBtn.Click += (_, _) => ComputePreview();

        btnPanel.Controls.Add(closeBtn);
        btnPanel.Controls.Add(_replaceBtn);
        btnPanel.Controls.Add(previewBtn);

        root.Controls.Add(inputs, 0, 0);
        root.Controls.Add(opts, 0, 1);
        root.Controls.Add(_summaryLbl, 0, 2);
        root.Controls.Add(_previewList, 0, 3);
        root.Controls.Add(btnPanel, 0, 4);
        Controls.Add(root);

        AcceptButton = previewBtn;
        CancelButton = closeBtn;
    }

    private bool ComputePreview()
    {
        string find = _findBox.Text;
        if (string.IsNullOrEmpty(find))
            return false;

        string replacement = _replaceBox.Text;
        bool matchCase = _matchCaseChk.Checked;
        bool useRegex = _regexChk.Checked;
        bool filteredOnly = _filteredOnlyChk.Checked;
        bool skipCrash = _skipCrashChk.Checked;

        Regex? rx = null;
        try
        {
            RegexOptions opts = matchCase ? RegexOptions.None : RegexOptions.IgnoreCase;
            TimeSpan timeout = TimeSpan.FromSeconds(2);
            rx = useRegex
                ? new Regex(find, opts, timeout)
                : new Regex(Regex.Escape(find), opts, timeout);
        }
        catch (Exception ex)
        {
            _summaryLbl.ForeColor = DarkTheme.FgError;
            _summaryLbl.Text = ex.Message;
            return false;
        }

        string literalRepl = useRegex ? replacement : replacement.Replace("$", "$$");
        var changes = new List<FindReplaceChange>();
        int skippedCrash = 0;

        try
        {
            foreach (var c in _candidates)
            {
                if (filteredOnly && !c.InFilteredScope)
                    continue;
                if (!rx.IsMatch(c.CurrentText))
                    continue;

                string next = rx.Replace(c.CurrentText, literalRepl);
                if (next == c.CurrentText)
                    continue;

                if (skipCrash)
                {
                    bool isSeamless = c.Archive == SeamlessCoopLocale.ArchiveKey;
                    if (TextValidator.Validate(c.OrigText, next, _uiLang, isSeamless).HasCrashRisk)
                    {
                        skippedCrash++;
                        continue;
                    }
                }

                changes.Add(new FindReplaceChange(c.Archive, c.FmgName, c.IdKey, c.CurrentText, next));
            }
        }
        catch (RegexMatchTimeoutException ex)
        {
            _summaryLbl.ForeColor = DarkTheme.FgError;
            _summaryLbl.Text = ex.Message;
            return false;
        }

        _pendingChanges = changes;
        _previewDirty = false;
        _previewList.BeginUpdate();
        _previewList.Items.Clear();
        foreach (var ch in changes.Take(500))
        {
            var item = new ListViewItem(TextMetadata.GetFmgLabel(ch.FmgName, _uiLang));
            item.SubItems.Add(ch.IdKey);
            item.SubItems.Add(ch.OldText.Replace("\n", " ↵ "));
            item.SubItems.Add(ch.NewText.Replace("\n", " ↵ "));
            _previewList.Items.Add(item);
        }
        _previewList.EndUpdate();

        _summaryLbl.ForeColor = changes.Count > 0 ? DarkTheme.FgEdited : DarkTheme.FgMuted;
        _summaryLbl.Text = string.Format(UiStrings.T(_uiLang, "PreviewSummary"), changes.Count, skippedCrash);
        return true;
    }
}
