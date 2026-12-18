using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace ERTextEditor.Core;

public sealed class DiagnosticWorkspaceSnapshot
{
    public int TotalEntries { get; init; }
    public int FilteredEntries { get; init; }
    public int PresentFmgCount { get; init; }
    public string SourcesDesc { get; init; } = "";
    public bool OodleLoaded { get; init; }
    public bool OodleCanCompress { get; init; }
    public bool Bhd5Loaded { get; init; }
    public string SeamlessDir { get; init; } = "";
    public int SeamlessKeyCount { get; init; }
    public string RegulationSource { get; init; } = "";
    public int RegulationIndexedRows { get; init; }
    public string ActiveProfileName { get; init; } = "";
    public int ProfileCount { get; init; }
    public bool HasUnbuiltChanges { get; init; }
    public string SelectedEntryKey { get; init; } = "";
    public Dictionary<string, List<string>> ActiveLayersByArchive { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public int ConflictCount { get; init; }
    public List<string> ConflictSamples { get; init; } = new();
    public List<string> ValidationIssueSamples { get; init; } = new();
}

/// <summary>
/// Thread-safe session logger, crash-dump writer, and self-contained bug-report exporter.
/// </summary>
public static class DiagnosticLogger
{
    private const int MaxRingLines = 1500;
    private const long MaxLogFileBytes = 2 * 1024 * 1024;
    private const string CurrentLogName = "ERTextEditor.log";
    private const string PrevLogName = "ERTextEditor.prev.log";

    private static readonly object Sync = new();
    private static readonly Queue<string> RingBuffer = new();
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static string _baseDir = AppContext.BaseDirectory;
    private static string _logDir = Path.Combine(AppContext.BaseDirectory, "logs");
    private static bool _diskEnabled;
    private static bool _initialized;

    public static string LogDirectory
    {
        get { lock (Sync) return _logDir; }
    }

    public static string CurrentLogPath
    {
        get { lock (Sync) return Path.Combine(_logDir, CurrentLogName); }
    }

    public static string PreviousLogPath
    {
        get { lock (Sync) return Path.Combine(_logDir, PrevLogName); }
    }

    public static void Initialize(string? baseDirOverride = null)
    {
        lock (Sync)
        {
            _baseDir = string.IsNullOrWhiteSpace(baseDirOverride) ? AppContext.BaseDirectory : baseDirOverride;
            RingBuffer.Clear();

            string primaryDir = Path.Combine(_baseDir, "logs");
            string fallbackDir = Path.Combine(Path.GetTempPath(), "ERTextEditor", "logs");

            if (TryPrepareDirectory(primaryDir))
            {
                _logDir = primaryDir;
                _diskEnabled = true;
            }
            else if (TryPrepareDirectory(fallbackDir))
            {
                _logDir = fallbackDir;
                _diskEnabled = true;
            }
            else
            {
                _logDir = primaryDir;
                _diskEnabled = false;
            }

            if (_diskEnabled)
            {
                RotateLogsLocked(forceRotateOnStartup: true);
            }

            _initialized = true;
            WriteEntryLocked(
                "INFO",
                "Startup",
                $"ERTextEditor v{UpdateService.CurrentVersionString} | OS={Environment.OSVersion} | .NET={Environment.Version} | 64bit={Environment.Is64BitProcess} | Culture={CultureInfo.CurrentUICulture.Name} | BaseDir={_baseDir} | LogDir={_logDir} | DiskLog={_diskEnabled}");
        }
    }

    public static void Info(string category, string message)
        => Log("INFO", category, message);

    public static void Action(string category, string message)
        => Log("ACTION", category, message);

    public static void Warn(string category, string message)
        => Log("WARN", category, message);

    public static void Error(string category, string message, Exception? ex = null)
    {
        if (ex is null)
        {
            Log("ERROR", category, message);
            return;
        }
        Log("ERROR", category, $"{message}{Environment.NewLine}{FormatExceptionDetails(ex)}");
    }

    public static void Crash(string source, Exception ex)
        => Log("CRASH", source, $"Unhandled exception in {source}{Environment.NewLine}{FormatExceptionDetails(ex)}");

    public static string SanitizePaths(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return text ?? "";

        string result = text;
        try
        {
            string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\', '/');
            if (tempRoot.Length >= 4)
                result = result.Replace(tempRoot, "%TEMP%", StringComparison.OrdinalIgnoreCase);

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\', '/');
            if (userProfile.Length >= 4)
            {
                result = result.Replace(userProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
                string fwd = userProfile.Replace('\\', '/');
                if (!string.Equals(fwd, userProfile, StringComparison.Ordinal))
                    result = result.Replace(fwd, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
            }

            string userName = Environment.UserName;
            if (!string.IsNullOrWhiteSpace(userName) && userName.Length >= 2)
            {
                result = result.Replace($"\\Users\\{userName}\\", "\\Users\\%USER%\\", StringComparison.OrdinalIgnoreCase);
                result = result.Replace($"/Users/{userName}/", "/Users/%USER%/", StringComparison.OrdinalIgnoreCase);
                result = result.Replace($"\\Users\\{userName}", "\\Users\\%USER%", StringComparison.OrdinalIgnoreCase);
                result = result.Replace($"/Users/{userName}", "/Users/%USER%", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch
        {
            // Never fail redaction.
        }
        return result;
    }

    public static string WriteCrashDump(string source, Exception ex, AppConfig? cfg = null)
    {
        try
        {
            EnsureInitialized();
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            sb.AppendLine($"ERTextEditor Crash Dump ({DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz})");
            sb.AppendLine($"Source: {source}");
            sb.AppendLine($"Version: v{UpdateService.CurrentVersionString}");
            sb.AppendLine($"OS: {Environment.OSVersion} | .NET: {Environment.Version} | 64bit: {Environment.Is64BitProcess}");
            sb.AppendLine($"Culture: {CultureInfo.CurrentUICulture.Name}");
            if (cfg is not null)
            {
                sb.AppendLine($"Config: Language={cfg.Language}, UiLanguage={cfg.UiLanguage}, Reference={cfg.ReferenceLanguage}, Compression={cfg.Compression}");
                sb.AppendLine($"GameDir: {cfg.GameDir}");
                sb.AppendLine($"ModOverlayDir: {cfg.ModOverlayDir}");
                sb.AppendLine($"OutputDir: {cfg.OutputDir}");
                sb.AppendLine($"SeamlessCoopDir: {cfg.SeamlessCoopDir}");
            }
            sb.AppendLine();
            sb.AppendLine("--- Exception ---");
            sb.AppendLine(ex.ToString());
            sb.AppendLine();
            sb.AppendLine("--- Recent Session Log (last 120 lines) ---");
            foreach (string line in GetRingLinesSnapshot().TakeLast(120))
                sb.AppendLine(line);

            string sanitized = SanitizePaths(sb.ToString());
            lock (Sync)
            {
                if (!_diskEnabled && TryPrepareDirectory(_logDir))
                    _diskEnabled = true;

                string targetDir = _diskEnabled ? _logDir : Path.Combine(Path.GetTempPath(), "ERTextEditor", "logs");
                Directory.CreateDirectory(targetDir);

                string dumpPath = Path.Combine(targetDir, $"crash_{stamp}.txt");
                if (File.Exists(dumpPath))
                    dumpPath = Path.Combine(targetDir, $"crash_{stamp}_{Environment.TickCount64 % 10000}.txt");

                File.WriteAllText(dumpPath, sanitized, Utf8NoBom);
                return dumpPath;
            }
        }
        catch
        {
            return "";
        }
    }

    public static void ExportReport(
        string outputPath,
        AppConfig cfg,
        OverridesDocument overrides,
        DiagnosticWorkspaceSnapshot? snapshot = null)
    {
        EnsureInitialized();
        var sb = new StringBuilder(16 * 1024);

        string resolvedGameDir = GameLocator.FindGameDirectory(cfg.GameDir) ?? cfg.GameDir;
        string resolvedOutDir = ModProject.ResolveOutputDir(cfg);
        string resolvedSeamlessDir = SeamlessCoopLocale.FindLocaleDirectory(cfg.SeamlessCoopDir, resolvedGameDir, cfg.ModOverlayDir) ?? cfg.SeamlessCoopDir;

        // 1. ENVIRONMENT
        sb.AppendLine("=== 1. ENVIRONMENT ===");
        sb.AppendLine($"AppVersion: v{UpdateService.CurrentVersionString}");
        sb.AppendLine($"GeneratedLocal: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"GeneratedUtc: {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine($"OS: {Environment.OSVersion}");
        sb.AppendLine($"Runtime: .NET {Environment.Version}");
        sb.AppendLine($"Is64BitProcess: {Environment.Is64BitProcess}");
        sb.AppendLine($"UICulture: {CultureInfo.CurrentUICulture.Name} (CurrentCulture: {CultureInfo.CurrentCulture.Name})");
        try
        {
            using var proc = Process.GetCurrentProcess();
            sb.AppendLine($"MemoryWorkingSetMB: {proc.WorkingSet64 / (1024.0 * 1024.0):F1}");
        }
        catch { }
        sb.AppendLine($"MemoryGcTotalMB: {GC.GetTotalMemory(false) / (1024.0 * 1024.0):F1}");
        string baseDirSnapshot;
        lock (Sync) baseDirSnapshot = _baseDir;
        sb.AppendLine($"AppBaseDir: {baseDirSnapshot}");
        sb.AppendLine($"LogDir: {LogDirectory}");
        sb.AppendLine();

        // 2. CONFIGURATION (sanitized)
        sb.AppendLine("=== 2. CONFIGURATION (sanitized) ===");
        sb.AppendLine($"Language: {cfg.Language}");
        sb.AppendLine($"UiLanguage: {cfg.UiLanguage}");
        sb.AppendLine($"ReferenceLanguage: {(string.IsNullOrWhiteSpace(cfg.ReferenceLanguage) ? "(off)" : cfg.ReferenceLanguage)}");
        sb.AppendLine($"Compression: {cfg.Compression}");
        sb.AppendLine($"ActiveProfile: {cfg.ActiveProfile}");
        sb.AppendLine($"CheckUpdatesOnStartup: {cfg.CheckUpdatesOnStartup}");
        sb.AppendLine($"GameDir: {cfg.GameDir}");
        sb.AppendLine($"ModOverlayDir: {cfg.ModOverlayDir}");
        sb.AppendLine($"OutputDir: {cfg.OutputDir} (resolved: {resolvedOutDir})");
        sb.AppendLine($"SeamlessCoopDir: {cfg.SeamlessCoopDir} (resolved: {resolvedSeamlessDir})");
        sb.AppendLine();

        // 3. FILESYSTEM & ARCHIVE PROBE
        sb.AppendLine("=== 3. FILESYSTEM & ARCHIVE PROBE ===");
        AppendGameDirProbe(sb, resolvedGameDir);
        AppendModOverlayProbe(sb, cfg.ModOverlayDir, cfg.Language);
        AppendOutputDirProbe(sb, resolvedOutDir, cfg.Language);
        AppendSeamlessProbe(sb, resolvedSeamlessDir);
        sb.AppendLine();

        // 4. WORKSPACE & OVERRIDES SUMMARY
        sb.AppendLine("=== 4. WORKSPACE & OVERRIDES SUMMARY ===");
        if (snapshot is not null)
        {
            sb.AppendLine($"TotalEntries: {snapshot.TotalEntries}");
            sb.AppendLine($"FilteredEntries: {snapshot.FilteredEntries}");
            sb.AppendLine($"PresentFmgCount: {snapshot.PresentFmgCount}");
            sb.AppendLine($"SourcesDesc: {snapshot.SourcesDesc}");
            sb.AppendLine($"OodleLoaded: {snapshot.OodleLoaded} (CanCompress: {snapshot.OodleCanCompress})");
            sb.AppendLine($"Bhd5Loaded: {snapshot.Bhd5Loaded}");
            sb.AppendLine($"SeamlessDir: {(string.IsNullOrWhiteSpace(snapshot.SeamlessDir) ? "(none)" : snapshot.SeamlessDir)} (Keys: {snapshot.SeamlessKeyCount})");
            sb.AppendLine($"RegulationSource: {(string.IsNullOrWhiteSpace(snapshot.RegulationSource) ? "(none)" : snapshot.RegulationSource)} (IndexedRows: {snapshot.RegulationIndexedRows})");
            sb.AppendLine($"Profile: {(string.IsNullOrWhiteSpace(snapshot.ActiveProfileName) ? "(default)" : snapshot.ActiveProfileName)} (TotalProfiles: {snapshot.ProfileCount})");
            sb.AppendLine($"HasUnbuiltChanges: {snapshot.HasUnbuiltChanges}");
            sb.AppendLine($"SelectedEntryKey: {(string.IsNullOrWhiteSpace(snapshot.SelectedEntryKey) ? "(none)" : snapshot.SelectedEntryKey)}");
            foreach (var (arch, layers) in snapshot.ActiveLayersByArchive)
                sb.AppendLine($"ActiveLayers[{arch}]: {string.Join(" -> ", layers)}");

            sb.AppendLine($"ConflictCount: {snapshot.ConflictCount}");
            foreach (string sample in snapshot.ConflictSamples.Take(15))
                sb.AppendLine($"  ConflictSample: {sample}");

            sb.AppendLine($"ValidationIssueSampleCount: {snapshot.ValidationIssueSamples.Count}");
            foreach (string sample in snapshot.ValidationIssueSamples.Take(25))
                sb.AppendLine($"  ValidationSample: {sample}");
        }
        else
        {
            sb.AppendLine("WorkspaceSnapshot: (not available)");
        }

        sb.AppendLine($"OverridesTotalEdits: {overrides.CountAll()}");
        sb.AppendLine($"OverridesTotalDeleted: {overrides.CountDeleted()}");
        foreach (string arch in new[] { "item", "menu", SeamlessCoopLocale.ArchiveKey })
        {
            var ovMap = overrides.GetArchiveMap(arch);
            overrides.Deleted.TryGetValue(arch, out var delMap);
            var fmgNames = new SortedSet<string>(ovMap.Keys, StringComparer.OrdinalIgnoreCase);
            if (delMap is not null)
            {
                foreach (string k in delMap.Keys)
                    fmgNames.Add(k);
            }
            if (fmgNames.Count == 0)
                continue;
            sb.AppendLine($"Overrides[{arch}]:");
            foreach (string fmg in fmgNames)
            {
                int editCnt = ovMap.TryGetValue(fmg, out var ids) ? ids.Count : 0;
                int delCnt = (delMap is not null && delMap.TryGetValue(fmg, out var dels)) ? dels.Count : 0;
                if (editCnt > 0 || delCnt > 0)
                    sb.AppendLine($"  {fmg}: edits={editCnt}, deleted={delCnt}");
            }
        }
        sb.AppendLine();

        // 5. LATEST CRASH DUMP
        sb.AppendLine("=== 5. LATEST CRASH DUMP ===");
        string latestCrash = ReadLatestCrashDumpLines(150);
        sb.AppendLine(string.IsNullOrWhiteSpace(latestCrash) ? "(none)" : latestCrash);
        sb.AppendLine();

        // 6. PREVIOUS SESSION LOG
        sb.AppendLine("=== 6. PREVIOUS SESSION LOG ===");
        string prevTail = ReadLogTail(PreviousLogPath, 200);
        sb.AppendLine(string.IsNullOrWhiteSpace(prevTail) ? "(none)" : prevTail);
        sb.AppendLine();

        // 7. CURRENT SESSION LOG
        sb.AppendLine("=== 7. CURRENT SESSION LOG ===");
        var currentLines = GetRingLinesSnapshot();
        if (currentLines.Count == 0)
        {
            sb.AppendLine("(empty)");
        }
        else
        {
            foreach (string line in currentLines)
                sb.AppendLine(line);
        }

        string? outParent = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(outParent))
            Directory.CreateDirectory(outParent);
        File.WriteAllText(outputPath, SanitizePaths(sb.ToString()), Utf8NoBom);
    }

    private static void Log(string level, string category, string message)
    {
        try
        {
            EnsureInitialized();
            lock (Sync)
            {
                WriteEntryLocked(level, category, message);
            }
        }
        catch
        {
            // Logging must never throw.
        }
    }

    private static void EnsureInitialized()
    {
        lock (Sync)
        {
            if (!_initialized)
                Initialize();
        }
    }

    private static void WriteEntryLocked(string level, string category, string message)
    {
        string cleanMsg = SanitizePaths(message);
        string line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}] [{level}] [{category}] {cleanMsg}";
        RingBuffer.Enqueue(line);
        while (RingBuffer.Count > MaxRingLines)
            RingBuffer.Dequeue();

        if (!_diskEnabled)
            return;

        try
        {
            RotateLogsLocked(forceRotateOnStartup: false);
            File.AppendAllText(Path.Combine(_logDir, CurrentLogName), line + Environment.NewLine, Utf8NoBom);
        }
        catch
        {
            // Transient file lock (e.g. AV scan or second reader) must not permanently disable logging.
        }
    }

    private static void RotateLogsLocked(bool forceRotateOnStartup)
    {
        try
        {
            string cur = Path.Combine(_logDir, CurrentLogName);
            string prev = Path.Combine(_logDir, PrevLogName);
            if (!File.Exists(cur))
                return;

            long len = new FileInfo(cur).Length;
            if (len == 0)
                return;
            bool shouldRotate = forceRotateOnStartup || len >= MaxLogFileBytes;
            if (!shouldRotate)
                return;

            File.Copy(cur, prev, overwrite: true);
            File.WriteAllText(cur, "", Utf8NoBom);
        }
        catch
        {
            // Ignore rotation failure.
        }
    }

    private static bool TryPrepareDirectory(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string probe = Path.Combine(dir, ".write_test");
            File.WriteAllText(probe, "", Utf8NoBom);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string FormatExceptionDetails(Exception ex)
    {
        var sb = new StringBuilder();
        Exception? cur = ex;
        int depth = 0;
        while (cur is not null && depth < 6)
        {
            if (depth > 0)
                sb.AppendLine($"--- InnerException[{depth}] ---");
            sb.AppendLine($"{cur.GetType().FullName}: {cur.Message}");
            if (!string.IsNullOrWhiteSpace(cur.StackTrace))
                sb.AppendLine(cur.StackTrace);
            cur = cur.InnerException;
            depth++;
        }
        return sb.ToString().TrimEnd();
    }

    private static List<string> GetRingLinesSnapshot()
    {
        lock (Sync)
            return new List<string>(RingBuffer);
    }

    private static string ReadLatestCrashDumpLines(int maxLines)
    {
        try
        {
            string dir = LogDirectory;
            if (!Directory.Exists(dir))
                return "";
            var latest = new DirectoryInfo(dir)
                .GetFiles("crash_*.txt")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
            if (latest is null)
                return "";
            string[] lines = File.ReadAllLines(latest.FullName, Encoding.UTF8);
            var sb = new StringBuilder();
            sb.AppendLine($"File: {latest.FullName}");
            foreach (string line in lines.Take(maxLines))
                sb.AppendLine(line);
            if (lines.Length > maxLines)
                sb.AppendLine($"... (truncated, total lines: {lines.Length})");
            return sb.ToString().TrimEnd();
        }
        catch
        {
            return "";
        }
    }

    private static string ReadLogTail(string path, int maxLines)
    {
        try
        {
            if (!File.Exists(path))
                return "";
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length == 0)
                return "";
            return string.Join(Environment.NewLine, lines.TakeLast(maxLines));
        }
        catch
        {
            return "";
        }
    }

    private static void AppendGameDirProbe(StringBuilder sb, string gameDir)
    {
        bool dirExists = !string.IsNullOrWhiteSpace(gameDir) && Directory.Exists(gameDir);
        sb.AppendLine($"GameDir: {(string.IsNullOrWhiteSpace(gameDir) ? "(empty)" : gameDir)} | exists={dirExists}");
        if (!dirExists)
            return;

        foreach (string fname in new[] { "Data0.bhd", "Data0.bdt", "oo2core_6_win64.dll" })
        {
            string full = Path.Combine(gameDir, fname);
            if (File.Exists(full))
            {
                var fi = new FileInfo(full);
                sb.AppendLine($"  {fname}: exists=True, bytes={fi.Length:N0}, utc={fi.LastWriteTimeUtc:yyyy-MM-dd HH:mm:ss}");
            }
            else
            {
                sb.AppendLine($"  {fname}: exists=False");
            }
        }
    }

    private static void AppendModOverlayProbe(StringBuilder sb, string modOverlayDir, string lang)
    {
        if (string.IsNullOrWhiteSpace(modOverlayDir))
        {
            sb.AppendLine("ModOverlayDir: (empty — Vanilla mode)");
            return;
        }

        string[] dirs = modOverlayDir.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string modRoot in dirs)
        {
            bool exists = Directory.Exists(modRoot);
            sb.AppendLine($"ModLayer: {modRoot} | exists={exists}");
            if (!exists)
                continue;

            string langMsgDir = Path.Combine(modRoot, "msg", lang);
            if (Directory.Exists(langMsgDir))
            {
                AppendFileListProbe(sb, $"  msg\\{lang}", langMsgDir);
            }
            else
            {
                string msgRoot = Path.Combine(modRoot, "msg");
                if (Directory.Exists(msgRoot))
                {
                    string[] subLangs = Directory.GetDirectories(msgRoot).Select(Path.GetFileName).Where(x => x is not null).ToArray()!;
                    sb.AppendLine($"  msg\\{lang}: missing (available msg subdirs: {string.Join(", ", subLangs)})");
                }
                else
                {
                    sb.AppendLine("  msg\\: missing");
                }
            }
        }
    }

    private static void AppendOutputDirProbe(StringBuilder sb, string outDir, string lang)
    {
        bool exists = !string.IsNullOrWhiteSpace(outDir) && Directory.Exists(outDir);
        sb.AppendLine($"OutputDir: {outDir} | exists={exists}");
        if (!exists)
            return;

        string langMsgDir = Path.Combine(outDir, "msg", lang);
        if (Directory.Exists(langMsgDir))
            AppendFileListProbe(sb, $"  msg\\{lang}", langMsgDir);
        else
            sb.AppendLine($"  msg\\{lang}: not created yet");
    }

    private static void AppendSeamlessProbe(StringBuilder sb, string seamlessDir)
    {
        bool exists = !string.IsNullOrWhiteSpace(seamlessDir) && Directory.Exists(seamlessDir);
        sb.AppendLine($"SeamlessCoopDir: {(string.IsNullOrWhiteSpace(seamlessDir) ? "(none)" : seamlessDir)} | exists={exists}");
        if (!exists)
            return;

        try
        {
            var files = new DirectoryInfo(seamlessDir)
                .GetFiles()
                .Where(f => f.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || f.Name.EndsWith(".orig", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Take(40);
            foreach (var fi in files)
                sb.AppendLine($"  {fi.Name}: bytes={fi.Length:N0}, utc={fi.LastWriteTimeUtc:yyyy-MM-dd HH:mm:ss}");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"  (probe error: {ex.Message})");
        }
    }

    private static void AppendFileListProbe(StringBuilder sb, string label, string dir)
    {
        try
        {
            var files = new DirectoryInfo(dir).GetFiles().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Take(40).ToList();
            sb.AppendLine($"{label} ({files.Count} file(s)):");
            foreach (var fi in files)
                sb.AppendLine($"  {fi.Name}: bytes={fi.Length:N0}, magic={ReadHeaderMagic(fi.FullName)}, utc={fi.LastWriteTimeUtc:yyyy-MM-dd HH:mm:ss}");
        }
        catch (Exception ex)
        {
            sb.AppendLine($"{label}: (probe error: {ex.Message})");
        }
    }

    private static string ReadHeaderMagic(string path)
    {
        try
        {
            Span<byte> buf = stackalloc byte[4];
            using var fs = File.OpenRead(path);
            int read = fs.Read(buf);
            if (read == 0)
                return "(empty)";
            var ascii = new StringBuilder(read);
            for (int i = 0; i < read; i++)
            {
                byte b = buf[i];
                ascii.Append(b >= 0x20 && b <= 0x7E ? (char)b : '.');
            }
            string hex = Convert.ToHexString(buf[..read]);
            return $"{ascii} [{hex}]";
        }
        catch
        {
            return "(unreadable)";
        }
    }
}
