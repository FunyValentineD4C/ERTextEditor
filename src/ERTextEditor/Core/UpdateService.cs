using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace ERTextEditor.Core;

public sealed record UpdateInfo(
    string TagName,
    string HtmlUrl,
    string ReleaseNotes,
    string ZipDownloadUrl,
    string? Sha256SumsUrl);

public static class UpdateService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/FunyValentineD4C/ERTextEditor/releases/latest";
    private const string ExpectedReleasePrefix = "https://github.com/FunyValentineD4C/ERTextEditor/releases/download/";
    private const string ZipAssetName = "ERTextEditor-win-x64.zip";
    private const string ShaSumsAssetName = "SHA256SUMS.txt";
    private const string TempDirPrefix = "ERTextEditor_update_";
    private const long MaxDownloadBytes = 200L * 1024 * 1024;
    private const long MaxExtractedBytes = 500L * 1024 * 1024;

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"ERTextEditor/{CurrentVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static Version CurrentVersion
    {
        get
        {
            Version? v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v is null)
                return new Version(1, 1, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static string CurrentVersionString => $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static bool IsVersionNewer(string tagName, Version current)
    {
        string cleaned = tagName.Trim();
        if (cleaned.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned[1..];
        int dash = cleaned.IndexOf('-');
        if (dash > 0)
            cleaned = cleaned[..dash];

        if (!Version.TryParse(cleaned, out Version? remote))
            return false;

        Version normRemote = new(remote.Major, remote.Minor, Math.Max(0, remote.Build));
        Version normCurrent = new(current.Major, current.Minor, Math.Max(0, current.Build));
        return normRemote > normCurrent;
    }

    public static async Task<UpdateInfo?> CheckLatestReleaseAsync(CancellationToken ct = default)
    {
        using HttpResponseMessage resp = await Http.GetAsync(LatestReleaseApiUrl, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        await using Stream stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using JsonDocument doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        JsonElement root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "") : "";
        string htmlUrl = root.TryGetProperty("html_url", out var htmlEl) ? (htmlEl.GetString() ?? "") : "";
        string body = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? "") : "";

        string? zipUrl = null;
        string? shaUrl = null;
        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement asset in assetsEl.EnumerateArray())
            {
                string name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                string dl = asset.TryGetProperty("browser_download_url", out var dEl) ? (dEl.GetString() ?? "") : "";
                if (!dl.StartsWith(ExpectedReleasePrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (string.Equals(name, ZipAssetName, StringComparison.OrdinalIgnoreCase))
                    zipUrl = dl;
                else if (string.Equals(name, ShaSumsAssetName, StringComparison.OrdinalIgnoreCase))
                    shaUrl = dl;
            }
        }

        if (string.IsNullOrEmpty(tagName) || string.IsNullOrEmpty(zipUrl))
            return null;

        return new UpdateInfo(tagName, htmlUrl, body, zipUrl, shaUrl);
    }

    public static async Task DownloadAndLaunchUpdaterAsync(
        UpdateInfo info,
        string uiLang,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), TempDirPrefix + Guid.NewGuid().ToString("N"));
        string zipPath = Path.Combine(tempRoot, ZipAssetName);
        string extractDir = Path.Combine(tempRoot, "extracted");
        Directory.CreateDirectory(tempRoot);

        try
        {
            using var dlCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            dlCts.CancelAfter(TimeSpan.FromMinutes(5));
            CancellationToken dlCt = dlCts.Token;

            progress?.Report(Localization.GetUi(uiLang, "UpdateDownloading"));
            using (HttpResponseMessage zipResp = await Http.GetAsync(info.ZipDownloadUrl, HttpCompletionOption.ResponseHeadersRead, dlCt).ConfigureAwait(false))
            {
                zipResp.EnsureSuccessStatusCode();
                if (zipResp.Content.Headers.ContentLength is long contentLen && contentLen > MaxDownloadBytes)
                    throw new InvalidDataException($"Update package exceeds maximum allowed size ({MaxDownloadBytes:N0} bytes).");

                await using Stream netStream = await zipResp.Content.ReadAsStreamAsync(dlCt).ConfigureAwait(false);
                await using FileStream fs = new(zipPath, FileMode.Create, FileAccess.Write, FileShare.None);
                byte[] buf = new byte[81920];
                long totalRead = 0;
                int read;
                while ((read = await netStream.ReadAsync(buf, dlCt).ConfigureAwait(false)) > 0)
                {
                    totalRead += read;
                    if (totalRead > MaxDownloadBytes)
                        throw new InvalidDataException($"Update package exceeds maximum allowed size ({MaxDownloadBytes:N0} bytes).");
                    await fs.WriteAsync(buf.AsMemory(0, read), dlCt).ConfigureAwait(false);
                }
            }

            progress?.Report(Localization.GetUi(uiLang, "UpdateExtracting"));
            if (string.IsNullOrWhiteSpace(info.Sha256SumsUrl))
                throw new InvalidDataException(Localization.GetUi(uiLang, "UpdateVerifyFailed"));

            string sumsText = await Http.GetStringAsync(info.Sha256SumsUrl, dlCt).ConfigureAwait(false);
            string? expectedHash = ParseExpectedHash(sumsText, ZipAssetName);
            if (expectedHash is null)
                throw new InvalidDataException(Localization.GetUi(uiLang, "UpdateVerifyFailed"));

            await using (FileStream fs = File.OpenRead(zipPath))
            {
                string actualHash = Convert.ToHexString(await SHA256.HashDataAsync(fs, dlCt).ConfigureAwait(false));
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(Localization.GetUi(uiLang, "UpdateVerifyFailed"));
            }

            ExtractZipSafely(zipPath, extractDir);

            string updaterExe = Path.Combine(extractDir, "ERTextEditor.exe");
            if (!File.Exists(updaterExe))
                throw new FileNotFoundException("ERTextEditor.exe missing in downloaded update archive.", updaterExe);

            progress?.Report(Localization.GetUi(uiLang, "UpdateRestarting"));
            string targetDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var psi = new ProcessStartInfo
            {
                FileName = updaterExe,
                UseShellExecute = false,
                WorkingDirectory = extractDir,
            };
            psi.ArgumentList.Add("--apply-update");
            psi.ArgumentList.Add(Environment.ProcessId.ToString());
            psi.ArgumentList.Add(targetDir);
            Process.Start(psi);
        }
        catch
        {
            TryCleanupTempUpdate(tempRoot);
            throw;
        }
    }

    public static int ApplyUpdateMode(int parentPid, string targetDir)
    {
        try
        {
            try
            {
                using Process parent = Process.GetProcessById(parentPid);
                if (string.Equals(parent.ProcessName, "ERTextEditor", StringComparison.OrdinalIgnoreCase))
                    parent.WaitForExit(15000);
            }
            catch
            {
                // Parent process already exited or PID recycled
            }

            string sourceDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Directory.CreateDirectory(targetDir);

            foreach (string srcFile in Directory.GetFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                string relPath = Path.GetRelativePath(sourceDir, srcFile);
                if (IsProtectedUserPath(relPath))
                    continue;

                string dstFile = Path.Combine(targetDir, relPath);
                string? dstParent = Path.GetDirectoryName(dstFile);
                if (!string.IsNullOrEmpty(dstParent))
                    Directory.CreateDirectory(dstParent);
                CopyWithRetry(srcFile, dstFile);
            }

            string tempRoot = Directory.GetParent(sourceDir)?.FullName ?? "";
            string relaunchExe = Path.Combine(targetDir, "ERTextEditor.exe");
            var psi = new ProcessStartInfo
            {
                FileName = relaunchExe,
                UseShellExecute = false,
                WorkingDirectory = targetDir,
            };
            if (!string.IsNullOrEmpty(tempRoot))
            {
                psi.ArgumentList.Add("--cleanup-update");
                psi.ArgumentList.Add(tempRoot);
            }
            Process.Start(psi);
            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                DiagnosticLogger.Error("Update", "ApplyUpdateMode failed", ex);
            }
            catch
            {
            }
            MessageBox.Show(
                $"Failed to apply update:\n{ex.Message}",
                "ERTextEditor Update Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return 1;
        }
    }

    public static void TryCleanupTempUpdate(string? tempDir)
    {
        if (string.IsNullOrWhiteSpace(tempDir))
            return;

        try
        {
            string fullTempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullCandidate = Path.GetFullPath(tempDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string? parent = Path.GetDirectoryName(fullCandidate);
            string leaf = Path.GetFileName(fullCandidate);
            if (string.Equals(parent, fullTempRoot, StringComparison.OrdinalIgnoreCase) &&
                leaf.StartsWith(TempDirPrefix, StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(fullCandidate))
            {
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    try
                    {
                        Directory.Delete(fullCandidate, recursive: true);
                        return;
                    }
                    catch (IOException) when (attempt < 9)
                    {
                        Thread.Sleep(300);
                    }
                    catch (UnauthorizedAccessException) when (attempt < 9)
                    {
                        Thread.Sleep(300);
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static string? ParseExpectedHash(string sumsText, string fileName)
    {
        foreach (string rawLine in sumsText.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length < 64) continue;
            string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && string.Equals(parts[1].TrimStart('*'), fileName, StringComparison.OrdinalIgnoreCase))
            {
                string hash = parts[0].Trim();
                if (hash.Length == 64 && IsHexString(hash))
                    return hash;
            }
        }
        return null;
    }

    private static bool IsHexString(string s)
    {
        foreach (char c in s)
        {
            if (!Uri.IsHexDigit(c))
                return false;
        }
        return true;
    }

    private static void ExtractZipSafely(string zipPath, string destDir)
    {
        Directory.CreateDirectory(destDir);
        string fullDestTrimmed = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string fullDest = fullDestTrimmed + Path.DirectorySeparatorChar;

        long totalExtracted = 0;
        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string destPath = Path.GetFullPath(Path.Combine(destDir, entry.FullName));
            if (string.Equals(destPath, fullDestTrimmed, StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(entry.Name))
                    continue;
                throw new InvalidDataException("Unsafe zip entry path detected.");
            }
            if (!destPath.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe zip entry path detected.");

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destPath);
                continue;
            }

            if (entry.Length > MaxExtractedBytes || totalExtracted > MaxExtractedBytes - Math.Max(0, entry.Length))
                throw new InvalidDataException("Update archive extracted size exceeds safety limit.");

            string? parent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            using Stream entryStream = entry.Open();
            using FileStream outFs = new(destPath, FileMode.Create, FileAccess.Write, FileShare.None);
            byte[] buf = new byte[81920];
            int read;
            while ((read = entryStream.Read(buf, 0, buf.Length)) > 0)
            {
                totalExtracted += read;
                if (totalExtracted > MaxExtractedBytes)
                    throw new InvalidDataException("Update archive extracted size exceeds safety limit.");
                outFs.Write(buf, 0, read);
            }
        }
    }

    private static bool IsProtectedUserPath(string relPath)
    {
        string norm = relPath.Replace('/', '\\').TrimStart('\\');
        int slash = norm.IndexOf('\\');
        string topSeg = slash >= 0 ? norm[..slash] : norm;
        if (string.Equals(topSeg, "profiles", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(topSeg, "logs", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(topSeg, "build", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string fileName = Path.GetFileName(norm);
        if (string.Equals(fileName, "config.json", StringComparison.OrdinalIgnoreCase))
            return true;
        if (fileName.StartsWith("overrides", StringComparison.OrdinalIgnoreCase) &&
            fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return false;
    }

    private static void CopyWithRetry(string srcFile, string dstFile)
    {
        for (int attempt = 0; attempt < 25; attempt++)
        {
            string tmpDst = $"{dstFile}.update_{Guid.NewGuid():N}.tmp";
            try
            {
                File.Copy(srcFile, tmpDst, overwrite: true);
                File.Move(tmpDst, dstFile, overwrite: true);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 24)
            {
                try { if (File.Exists(tmpDst)) File.Delete(tmpDst); } catch { }
                Thread.Sleep(200);
            }
            catch
            {
                try { if (File.Exists(tmpDst)) File.Delete(tmpDst); } catch { }
                throw;
            }
        }
    }
}
