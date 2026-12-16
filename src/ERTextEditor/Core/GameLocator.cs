using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ERTextEditor.Core;

public static class GameLocator
{
    private static readonly Regex VdfPathRegex = new("\"path\"\\s+\"([^\"]+)\"", RegexOptions.Compiled);
    private static readonly Regex BatExeRegex = new("--exe\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? FindGameDirectory(string? configuredDir = null)
    {
        if (IsValidGameDirectory(configuredDir))
            return configuredDir!;

        foreach (string cand in EnumerateCandidateGameDirs())
        {
            if (IsValidGameDirectory(cand))
                return cand;
        }
        return null;
    }

    public static string? FindOodleDll(string? gameDir)
    {
        if (!string.IsNullOrWhiteSpace(gameDir))
        {
            string p = Path.Combine(gameDir, "oo2core_6_win64.dll");
            if (File.Exists(p))
                return p;
        }

        string nextToExe = Path.Combine(AppContext.BaseDirectory, "oo2core_6_win64.dll");
        if (File.Exists(nextToExe))
            return nextToExe;

        string? detected = FindGameDirectory();
        if (detected is not null)
        {
            string p = Path.Combine(detected, "oo2core_6_win64.dll");
            if (File.Exists(p))
                return p;
        }
        return null;
    }

    public static bool IsValidGameDirectory(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            return false;

        return File.Exists(Path.Combine(dir, "Data0.bhd")) &&
               File.Exists(Path.Combine(dir, "Data0.bdt"));
    }

    private static IEnumerable<string> EnumerateCandidateGameDirs()
    {
        // 1. Walk up from app directory to detect nearby modpack launchers if present.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int depth = 0; depth < 4 && dir is not null; depth++, dir = dir.Parent)
        {
            string[] bats;
            try
            {
                bats = Directory.GetFiles(dir.FullName, "*.bat");
            }
            catch
            {
                continue;
            }

            foreach (string bat in bats)
            {
                string content;
                try
                {
                    content = File.ReadAllText(bat);
                }
                catch
                {
                    continue;
                }

                Match m = BatExeRegex.Match(content);
                if (m.Success)
                {
                    string? exeDir = Path.GetDirectoryName(m.Groups[1].Value);
                    if (!string.IsNullOrWhiteSpace(exeDir))
                        yield return exeDir;
                }
            }
        }

        // 2. Steam Registry + libraryfolders.vdf
        foreach (string steamRoot in GetSteamRoots())
        {
            yield return Path.Combine(steamRoot, "steamapps", "common", "ELDEN RING", "Game");

            string vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf))
                continue;

            string text;
            try
            {
                text = File.ReadAllText(vdf);
            }
            catch
            {
                continue;
            }

            foreach (Match m in VdfPathRegex.Matches(text))
            {
                string lib = m.Groups[1].Value.Replace("\\\\", "\\");
                yield return Path.Combine(lib, "steamapps", "common", "ELDEN RING", "Game");
            }
        }

        // 3. Common drive-root fallback without hardcoding drive letters
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
                continue;
            string root = drive.RootDirectory.FullName;
            yield return Path.Combine(root, "SteamLibrary", "steamapps", "common", "ELDEN RING", "Game");
            yield return Path.Combine(root, "Program Files (x86)", "Steam", "steamapps", "common", "ELDEN RING", "Game");
            yield return Path.Combine(root, "Games", "ELDEN RING", "Game");
        }
    }

    private static IEnumerable<string> GetSteamRoots()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryKey(RegistryHive hive, RegistryView view, string subKey, string valueName)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(subKey);
                if (key?.GetValue(valueName) is string path && Directory.Exists(path))
                    roots.Add(path);
            }
            catch
            {
            }
        }

        TryKey(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        TryKey(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath");
        TryKey(RegistryHive.CurrentUser, RegistryView.Default, @"Software\Valve\Steam", "SteamPath");

        return roots;
    }
}
