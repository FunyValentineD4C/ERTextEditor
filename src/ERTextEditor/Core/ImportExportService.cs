using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml.Linq;

namespace ERTextEditor.Core;

public static class ImportExportService
{
    private static readonly SearchValues<char> CsvSpecialChars = SearchValues.Create(",\"\n\r");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void ExportJson(string path, OverridesDocument overrides)
    {
        string json = JsonSerializer.Serialize(overrides, JsonOptions) + Environment.NewLine;
        File.WriteAllText(path, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static OverridesDocument ImportJson(string path)
    {
        var doc = JsonSerializer.Deserialize<OverridesDocument>(File.ReadAllText(path, Encoding.UTF8), JsonOptions);
        if (doc is null)
            throw new InvalidDataException("Empty or invalid JSON overrides file.");
        doc.Item = NormalizeArchiveDict(doc.Item);
        doc.Menu = NormalizeArchiveDict(doc.Menu);
        doc.SeamlessCoop = NormalizeArchiveDict(doc.SeamlessCoop);
        doc.Deleted = NormalizeDeletedDict(doc.Deleted);
        return doc;
    }

    private static Dictionary<string, Dictionary<string, string>> NormalizeArchiveDict(
        Dictionary<string, Dictionary<string, string>>? raw)
    {
        var norm = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        if (raw is null) return norm;
        foreach (var (k, v) in raw)
            norm[k] = new Dictionary<string, string>(v ?? new(), StringComparer.Ordinal);
        return norm;
    }

    private static Dictionary<string, Dictionary<string, List<string>>> NormalizeDeletedDict(
        Dictionary<string, Dictionary<string, List<string>>>? raw)
    {
        var norm = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
        if (raw is null) return norm;
        foreach (var (arch, fmgMap) in raw)
        {
            var inner = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (fmgMap is not null)
            {
                foreach (var (fn, ids) in fmgMap)
                    inner[fn] = ids?.Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
            }
            norm[arch] = inner;
        }
        return norm;
    }

    public static void ExportCsv(
        string path,
        IEnumerable<(string Archive, string FmgName, string IdKey, string OrigText, string EditedText)> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Archive,FmgName,IdKey,OriginalText,EditedText");
        foreach (var (arch, fmg, idKey, orig, edited) in rows)
        {
            sb.Append(EscapeCsv(arch)).Append(',')
              .Append(EscapeCsv(fmg)).Append(',')
              .Append(EscapeCsv(idKey)).Append(',')
              .Append(EscapeCsv(orig)).Append(',')
              .AppendLine(EscapeCsv(edited));
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    public static List<(string Archive, string FmgName, string IdKey, string EditedText)> ImportCsv(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8);
        var records = ParseCsvRecords(text);
        var result = new List<(string, string, string, string)>();
        if (records.Count == 0)
            return result;

        int startRow = 0;
        if (records[0].Count >= 4 &&
            string.Equals(records[0][0].Trim(), "Archive", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(records[0][1].Trim(), "FmgName", StringComparison.OrdinalIgnoreCase))
        {
            startRow = 1;
        }

        for (int i = startRow; i < records.Count; i++)
        {
            var cols = records[i];
            if (cols.Count < 4)
                continue;

            string arch = cols[0].Trim();
            string fmg = cols[1].Trim();
            string idKey = cols[2].Trim();
            string edited = cols.Count >= 5 ? cols[4] : cols[3];
            if (string.IsNullOrEmpty(arch) || string.IsNullOrEmpty(fmg) || string.IsNullOrEmpty(idKey))
                continue;

            result.Add((arch, fmg, idKey, edited.Replace("\r\n", "\n")));
        }
        return result;
    }

    public static int ExportWitchyXmlFolder(
        string folderPath,
        Dictionary<string, Dictionary<int, string>> fmgEntriesByName)
    {
        Directory.CreateDirectory(folderPath);
        int fileCount = 0;
        foreach (var (fmgName, entries) in fmgEntriesByName)
        {
            if (entries.Count == 0) continue;
            var entriesElem = new XElement("entries");
            foreach (var (tid, txt) in entries.OrderBy(kv => kv.Key))
            {
                entriesElem.Add(new XElement("text", new XAttribute("id", tid), SanitizeXmlText(txt)));
            }

            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", null),
                new XElement("fmg",
                    new XElement("compression", "None"),
                    new XElement("version", "DarkSouls3"),
                    new XElement("bigendian", "False"),
                    entriesElem));

            string outFile = Path.Combine(folderPath, fmgName + ".xml");
            doc.Save(outFile);
            fileCount++;
        }
        return fileCount;
    }

    public static (string FmgName, Dictionary<int, string> Entries) ImportWitchyXmlFile(string filePath)
    {
        string rawName = Path.GetFileName(filePath);
        string fmgName;
        if (rawName.EndsWith(".fmg.xml", StringComparison.OrdinalIgnoreCase))
            fmgName = rawName[..^4];
        else if (rawName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            fmgName = Path.GetFileNameWithoutExtension(rawName) + ".fmg";
        else
            fmgName = rawName;

        XDocument doc = XDocument.Load(filePath, LoadOptions.PreserveWhitespace);
        var entries = new Dictionary<int, string>();
        XElement? root = doc.Root;
        if (root is null)
            return (fmgName, entries);

        foreach (XElement el in root.Descendants("text"))
        {
            string? idAttr = el.Attribute("id")?.Value;
            if (!int.TryParse(idAttr, out int tid))
                continue;
            string val = el.Value.Replace("\r\n", "\n");
            if (string.Equals(val, "%null%", StringComparison.OrdinalIgnoreCase))
                continue;
            entries[tid] = val;
        }
        return (fmgName, entries);
    }

    private static string SanitizeXmlText(string? txt)
    {
        if (string.IsNullOrEmpty(txt))
            return "";
        bool hasInvalid = false;
        foreach (char c in txt)
        {
            if (c < 0x20 && c != '\t' && c != '\n' && c != '\r')
            {
                hasInvalid = true;
                break;
            }
        }
        if (!hasInvalid)
            return txt;

        var sb = new StringBuilder(txt.Length);
        foreach (char c in txt)
        {
            if (c >= 0x20 || c == '\t' || c == '\n' || c == '\r')
                sb.Append(c);
        }
        return sb.ToString();
    }

    private static string EscapeCsv(string? val)
    {
        string s = val ?? "";
        if (s.AsSpan().IndexOfAny(CsvSpecialChars) < 0)
            return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    private static List<List<string>> ParseCsvRecords(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else
            {
                if (c == '"' && field.Length == 0)
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    row.Add(field.ToString());
                    field.Clear();
                }
                else if (c == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n')
                        i++;
                    row.Add(field.ToString());
                    field.Clear();
                    rows.Add(row);
                    row = new List<string>();
                }
                else if (c == '\n')
                {
                    row.Add(field.ToString());
                    field.Clear();
                    rows.Add(row);
                    row = new List<string>();
                }
                else
                {
                    field.Append(c);
                }
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }
        return rows;
    }
}
