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
            progress?.Report(Localization.GetUi(uiLang, "UpdateDownloading"));
            using (HttpResponseMessage zipResp = await Http.GetAsync(info.ZipDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                zipResp.EnsureSuccessStatusCode();
                await using Stream netStream = await zipResp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using FileStream fs = new(zipPath, FileMode.Create, FileAccess.Write, FileShare.None);
                await netStream.CopyToAsync(fs, ct).ConfigureAwait(false);
            }

            progress?.Report(Localization.GetUi(uiLang, "UpdateExtracting"));
            if (!string.IsNullOrEmpty(info.Sha256SumsUrl))
            {
                string sumsText = await Http.GetStringAsync(info.Sha256SumsUrl, ct).ConfigureAwait(false);
                string? expectedHash = ParseExpectedHash(sumsText, ZipAssetName);
                if (expectedHash is not null)
                {
                    await using FileStream fs = File.OpenRead(zipPath);
                    string actualHash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false));
                    if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(Localization.GetUi(uiLang, "UpdateVerifyFailed"));
                }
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
            using Process parent = Process.GetProcessById(parentPid);
            parent.WaitForExit(15000);
        }
        catch
        {
            // Parent process already exited
        }

        string sourceDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        Directory.CreateDirectory(targetDir);

        foreach (string srcFile in Directory.GetFiles(sourceDir))
        {
            string name = Path.GetFileName(srcFile);
            if (IsUserDataFile(name))
                continue;

            string dstFile = Path.Combine(targetDir, name);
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

    public static void TryCleanupTempUpdate(string? tempDir)
    {
        if (string.IsNullOrWhiteSpace(tempDir))
            return;

        try
        {
            string fullTempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullCandidate = Path.GetFullPath(tempDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string leaf = Path.GetFileName(fullCandidate);
            if (fullCandidate.StartsWith(fullTempRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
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
                return parts[0].Trim();
        }
        return null;
    }

    private static void ExtractZipSafely(string zipPath, string destDir)
    {
        Directory.CreateDirectory(destDir);
        string fullDest = Path.GetFullPath(destDir);
        if (!fullDest.EndsWith(Path.DirectorySeparatorChar))
            fullDest += Path.DirectorySeparatorChar;

        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            string destPath = Path.GetFullPath(Path.Combine(destDir, entry.FullName));
            if (!destPath.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe zip entry path detected.");

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destPath);
                continue;
            }

            string? parent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);
            entry.ExtractToFile(destPath, overwrite: true);
        }
    }

    private static bool IsUserDataFile(string fileName)
    {
        if (string.Equals(fileName, "config.json", StringComparison.OrdinalIgnoreCase))
            return true;
        if (fileName.StartsWith("overrides", StringComparison.OrdinalIgnoreCase) &&
            fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static void CopyWithRetry(string srcFile, string dstFile)
    {
        for (int attempt = 0; attempt < 25; attempt++)
        {
            try
            {
                File.Copy(srcFile, dstFile, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 24)
            {
                Thread.Sleep(200);
            }
            catch (UnauthorizedAccessException) when (attempt < 24)
            {
                Thread.Sleep(200);
            }
        }
    }
}
