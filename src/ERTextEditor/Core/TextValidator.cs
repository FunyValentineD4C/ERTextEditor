using System.Text.RegularExpressions;

namespace ERTextEditor.Core;

public enum ValidationSeverity
{
    Warning,
    CrashRisk,
}

public sealed record ValidationIssue(ValidationSeverity Severity, string Code, string Message);

public sealed record ValidationReport(List<ValidationIssue> Issues)
{
    public bool HasCrashRisk => Issues.Any(i => i.Severity == ValidationSeverity.CrashRisk);
    public bool HasWarnings => Issues.Count > 0;
}

public static partial class TextValidator
{
    private readonly record struct PrintfSpec(string Raw, string Class);

    [GeneratedRegex(@"%(?:%|[-+#0 ]*(?:\d+|\*)?(?:\.(?:\d+|\*))?(?:hh|h|ll|l|j|z|t|L|I64|I32)?[diuoxXfFeEgGaAcCsSpn])")]
    private static partial Regex PrintfRegex();

    [GeneratedRegex(@"<\?[^?>]*\?>")]
    private static partial Regex EngineTagRegex();

    [GeneratedRegex(@"<font\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex FontOpenRegex();

    [GeneratedRegex(@"</font\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex FontCloseRegex();

    public static ValidationReport Validate(string origText, string editedText, string uiLang, bool checkBracePlaceholders = false)
    {
        var issues = new List<ValidationIssue>();

        if (editedText.Contains('\0'))
        {
            issues.Add(new ValidationIssue(
                ValidationSeverity.CrashRisk,
                "NullChar",
                Localization.GetUi(uiLang, "NullCharError")));
        }

        if (checkBracePlaceholders)
        {
            var (origCount, _) = CountBracePlaceholders(origText);
            var (editedCount, editedInvalid) = CountBracePlaceholders(editedText);
            if (editedInvalid || origCount != editedCount)
            {
                string actualStr = editedInvalid ? "invalid" : editedCount.ToString();
                issues.Add(new ValidationIssue(
                    ValidationSeverity.CrashRisk,
                    editedInvalid ? "BraceInvalid" : "BraceMismatch",
                    string.Format(Localization.GetUi(uiLang, "BraceCrashError"), origCount, actualStr)));
            }
        }

        // Compare C printf format specifiers used by engine swprintf calls.
        var origSpecs = ExtractPrintfSpecs(origText);
        var editedSpecs = ExtractPrintfSpecs(editedText);

        bool typeMismatch = false;
        int minCount = Math.Min(origSpecs.Count, editedSpecs.Count);
        for (int i = 0; i < minCount; i++)
        {
            if (!string.Equals(origSpecs[i].Class, editedSpecs[i].Class, StringComparison.Ordinal))
            {
                typeMismatch = true;
                break;
            }
        }

        if (editedSpecs.Count > origSpecs.Count || typeMismatch)
        {
            string expected = origSpecs.Count > 0 ? string.Join(", ", origSpecs.Select(s => s.Raw)) : "none";
            string actual = editedSpecs.Count > 0 ? string.Join(", ", editedSpecs.Select(s => s.Raw)) : "none";
            issues.Add(new ValidationIssue(
                ValidationSeverity.CrashRisk,
                "PrintfMismatch",
                string.Format(Localization.GetUi(uiLang, "PrintfCrashError"), expected, actual)));
        }
        else if (editedSpecs.Count < origSpecs.Count)
        {
            string missing = string.Join(", ", origSpecs.Skip(editedSpecs.Count).Select(s => s.Raw));
            issues.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                "PrintfMissing",
                string.Format(Localization.GetUi(uiLang, "PrintfMissingWarn"), missing)));
        }

        // Check engine <?...?> tags.
        var origEngineTags = EngineTagRegex().Matches(origText).Select(m => m.Value).ToList();
        var curEngineTags = EngineTagRegex().Matches(editedText).Select(m => m.Value).ToList();
        var missingEngineTags = origEngineTags
            .Where(t => curEngineTags.Count(c => c == t) < origEngineTags.Count(o => o == t))
            .Distinct()
            .Take(3)
            .ToList();
        if (missingEngineTags.Count > 0)
        {
            issues.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                "TagMissing",
                string.Format(Localization.GetUi(uiLang, "TagMissingWarn"), string.Join(", ", missingEngineTags))));
        }

        int openQ = CountOccurrences(editedText, "<?");
        int closeQ = CountOccurrences(editedText, "?>");
        bool origAngleDiff = CountChar(origText, '<') != CountChar(origText, '>');
        bool editedAngleDiff = CountChar(editedText, '<') != CountChar(editedText, '>');
        bool unbalancedBrackets = openQ != closeQ || (editedAngleDiff && !origAngleDiff);
        if (unbalancedBrackets)
        {
            issues.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                "TagBracket",
                Localization.GetUi(uiLang, "TagBracketWarn")));
        }

        int openFonts = FontOpenRegex().Matches(editedText).Count;
        int closeFonts = FontCloseRegex().Matches(editedText).Count;
        if (openFonts != closeFonts)
        {
            issues.Add(new ValidationIssue(
                ValidationSeverity.Warning,
                "HtmlFont",
                Localization.GetUi(uiLang, "HtmlTagWarn")));
        }

        return new ValidationReport(issues);
    }

    private static int CountChar(string s, char ch)
    {
        int c = 0;
        foreach (char x in s)
        {
            if (x == ch) c++;
        }
        return c;
    }

    private static List<PrintfSpec> ExtractPrintfSpecs(string text)
    {
        var specs = new List<PrintfSpec>();
        if (string.IsNullOrEmpty(text))
            return specs;

        string scrubbed = text.Replace("%null%", "", StringComparison.OrdinalIgnoreCase);
        foreach (Match m in PrintfRegex().Matches(scrubbed))
        {
            string raw = m.Value;
            if (raw == "%%")
                continue;

            int starCount = 0;
            for (int i = 1; i < raw.Length - 1; i++)
            {
                if (raw[i] == '*')
                    starCount++;
            }
            for (int s = 0; s < starCount; s++)
                specs.Add(new PrintfSpec(raw, "d"));

            char conv = raw[^1];
            string cls = conv switch
            {
                's' or 'S' => "s",
                'c' or 'C' => "c",
                'p' => "p",
                'n' => "n",
                'f' or 'F' or 'e' or 'E' or 'g' or 'G' or 'a' or 'A' => "f",
                _ => "d",
            };
            specs.Add(new PrintfSpec(raw, cls));
        }
        return specs;
    }

    private static int CountOccurrences(string text, string needle)
    {
        int count = 0;
        int idx = 0;
        while ((idx = text.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += needle.Length;
        }
        return count;
    }

    private static (int Count, bool Invalid) CountBracePlaceholders(string text)
    {
        int count = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '{')
            {
                if (i + 1 < text.Length && text[i + 1] == '{')
                {
                    i++; // escaped {{
                    continue;
                }
                if (i + 1 < text.Length && text[i + 1] == '}')
                {
                    count++;
                    i++;
                    continue;
                }
                return (count, true);
            }
            if (c == '}')
            {
                if (i + 1 < text.Length && text[i + 1] == '}')
                {
                    i++; // escaped }}
                    continue;
                }
                return (count, true);
            }
        }
        return (count, false);
    }
}
