using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ERTextEditor.Core;

public sealed class ProfileInfo
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("created_utc")]
    public string CreatedUtc { get; set; } = "";
}

public sealed class ProfilesManifest
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("active_profile")]
    public string ActiveProfile { get; set; } = ProfileManager.DefaultProfileId;

    [JsonPropertyName("profiles")]
    public List<ProfileInfo> Profiles { get; set; } = new();
}

/// <summary>
/// Manages isolated text-edit profiles under profiles/&lt;id&gt;/overrides_&lt;lang&gt;.json
/// and handles non-destructive one-time migration from v1.3.0 root overrides_*.json files.
/// </summary>
public static class ProfileManager
{
    public const string DefaultProfileId = "default";
    public const string DefaultProfileName = "Default";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static string ResolveBaseDir(string? baseDirOverride)
        => string.IsNullOrWhiteSpace(baseDirOverride) ? AppContext.BaseDirectory : baseDirOverride;

    public static string GetProfilesRoot(string? baseDirOverride = null)
        => Path.Combine(ResolveBaseDir(baseDirOverride), "profiles");

    public static string GetManifestPath(string? baseDirOverride = null)
        => Path.Combine(GetProfilesRoot(baseDirOverride), "profiles.json");

    public static string GetProfileDir(string profileId, string? baseDirOverride = null)
        => Path.Combine(GetProfilesRoot(baseDirOverride), SanitizeId(profileId));

    public static ProfilesManifest InitializeAndMigrate(string? preferredActiveId = null, string? baseDirOverride = null)
    {
        string baseDir = ResolveBaseDir(baseDirOverride);
        string profilesRoot = GetProfilesRoot(baseDir);
        string manifestPath = GetManifestPath(baseDir);

        if (!File.Exists(manifestPath))
        {
            Directory.CreateDirectory(profilesRoot);
            string defaultDir = GetProfileDir(DefaultProfileId, baseDir);
            Directory.CreateDirectory(defaultDir);

            int migrated = 0;
            try
            {
                foreach (string legacyFile in Directory.GetFiles(baseDir, "overrides_*.json", SearchOption.TopDirectoryOnly))
                {
                    string fileName = Path.GetFileName(legacyFile);
                    string dst = Path.Combine(defaultDir, fileName);
                    if (!File.Exists(dst))
                    {
                        File.Copy(legacyFile, dst, overwrite: false);
                        migrated++;
                    }
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Warn("Profile", $"Legacy overrides migration encountered a non-fatal issue: {ex.Message}");
            }

            var fresh = new ProfilesManifest
            {
                Version = 1,
                ActiveProfile = DefaultProfileId,
                Profiles = new List<ProfileInfo>
                {
                    new()
                    {
                        Id = DefaultProfileId,
                        Name = DefaultProfileName,
                        CreatedUtc = DateTime.UtcNow.ToString("O"),
                    },
                },
            };
            SaveManifest(fresh, baseDir);
            DiagnosticLogger.Info("Profile", $"Initialized profiles and migrated {migrated} legacy override file(s) into '{DefaultProfileName}'.");
            return fresh;
        }

        var manifest = LoadManifestRaw(manifestPath);
        bool dirty = false;

        if (manifest.Profiles.Count == 0)
        {
            manifest.Profiles.Add(new ProfileInfo
            {
                Id = DefaultProfileId,
                Name = DefaultProfileName,
                CreatedUtc = DateTime.UtcNow.ToString("O"),
            });
            dirty = true;
        }

        foreach (var p in manifest.Profiles)
        {
            p.Id = SanitizeId(p.Id);
            if (string.IsNullOrWhiteSpace(p.Name))
            {
                p.Name = p.Id;
                dirty = true;
            }
            if (string.IsNullOrWhiteSpace(p.CreatedUtc))
            {
                p.CreatedUtc = DateTime.UtcNow.ToString("O");
                dirty = true;
            }
        }

        if (!string.IsNullOrWhiteSpace(preferredActiveId) &&
            manifest.Profiles.Any(p => string.Equals(p.Id, preferredActiveId, StringComparison.OrdinalIgnoreCase)) &&
            !string.Equals(manifest.ActiveProfile, preferredActiveId, StringComparison.OrdinalIgnoreCase))
        {
            manifest.ActiveProfile = manifest.Profiles.First(p => string.Equals(p.Id, preferredActiveId, StringComparison.OrdinalIgnoreCase)).Id;
            dirty = true;
        }

        if (!manifest.Profiles.Any(p => string.Equals(p.Id, manifest.ActiveProfile, StringComparison.OrdinalIgnoreCase)))
        {
            manifest.ActiveProfile = manifest.Profiles[0].Id;
            dirty = true;
        }

        Directory.CreateDirectory(GetProfileDir(manifest.ActiveProfile, baseDir));
        if (dirty)
            SaveManifest(manifest, baseDir);

        return manifest;
    }

    public static ProfilesManifest LoadManifest(string? baseDirOverride = null)
        => InitializeAndMigrate(null, baseDirOverride);

    public static void SaveManifest(ProfilesManifest manifest, string? baseDirOverride = null)
    {
        string profilesRoot = GetProfilesRoot(baseDirOverride);
        Directory.CreateDirectory(profilesRoot);
        WriteAtomicText(GetManifestPath(baseDirOverride), JsonSerializer.Serialize(manifest, JsonOptions) + Environment.NewLine);
    }

    public static ProfileInfo GetActiveProfile(string? baseDirOverride = null)
    {
        var manifest = InitializeAndMigrate(null, baseDirOverride);
        return manifest.Profiles.FirstOrDefault(p => string.Equals(p.Id, manifest.ActiveProfile, StringComparison.OrdinalIgnoreCase))
            ?? manifest.Profiles[0];
    }

    public static ProfileInfo SetActiveProfile(string profileId, string? baseDirOverride = null)
    {
        var manifest = InitializeAndMigrate(null, baseDirOverride);
        var target = manifest.Profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Profile '{profileId}' not found.");

        manifest.ActiveProfile = target.Id;
        Directory.CreateDirectory(GetProfileDir(target.Id, baseDirOverride));
        SaveManifest(manifest, baseDirOverride);
        DiagnosticLogger.Action("Profile", $"Active profile set to '{target.Name}' ({target.Id}).");
        return target;
    }

    public static ProfileInfo CreateProfile(string name, string? cloneFromProfileId = null, string? baseDirOverride = null)
    {
        string trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0)
            throw new ArgumentException("Profile name cannot be empty.", nameof(name));

        var manifest = InitializeAndMigrate(null, baseDirOverride);
        if (manifest.Profiles.Any(p => string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"A profile named '{trimmed}' already exists.");

        string slug = BuildSlug(trimmed);
        string id = slug;
        int suffix = 2;
        while (manifest.Profiles.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) ||
               Directory.Exists(GetProfileDir(id, baseDirOverride)))
        {
            id = $"{slug}_{suffix++}";
        }

        string dstDir = GetProfileDir(id, baseDirOverride);
        Directory.CreateDirectory(dstDir);

        if (!string.IsNullOrWhiteSpace(cloneFromProfileId))
        {
            string srcDir = GetProfileDir(cloneFromProfileId, baseDirOverride);
            if (Directory.Exists(srcDir))
            {
                foreach (string srcFile in Directory.GetFiles(srcDir, "overrides_*.json", SearchOption.TopDirectoryOnly))
                {
                    File.Copy(srcFile, Path.Combine(dstDir, Path.GetFileName(srcFile)), overwrite: true);
                }
            }
        }

        var info = new ProfileInfo
        {
            Id = id,
            Name = trimmed,
            CreatedUtc = DateTime.UtcNow.ToString("O"),
        };
        manifest.Profiles.Add(info);
        SaveManifest(manifest, baseDirOverride);
        DiagnosticLogger.Action("Profile", $"Created profile '{info.Name}' ({info.Id}), clonedFrom={(string.IsNullOrWhiteSpace(cloneFromProfileId) ? "none" : cloneFromProfileId)}.");
        return info;
    }

    public static ProfileInfo RenameProfile(string profileId, string newName, string? baseDirOverride = null)
    {
        string trimmed = (newName ?? "").Trim();
        if (trimmed.Length == 0)
            throw new ArgumentException("Profile name cannot be empty.", nameof(newName));

        var manifest = InitializeAndMigrate(null, baseDirOverride);
        var target = manifest.Profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Profile '{profileId}' not found.");

        if (manifest.Profiles.Any(p => !string.Equals(p.Id, target.Id, StringComparison.OrdinalIgnoreCase) &&
                                        string.Equals(p.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"A profile named '{trimmed}' already exists.");
        }

        string oldName = target.Name;
        target.Name = trimmed;
        SaveManifest(manifest, baseDirOverride);
        DiagnosticLogger.Action("Profile", $"Renamed profile ({target.Id}): '{oldName}' -> '{trimmed}'.");
        return target;
    }

    public static string DeleteProfile(string profileId, string? baseDirOverride = null)
    {
        var manifest = InitializeAndMigrate(null, baseDirOverride);
        if (manifest.Profiles.Count <= 1)
            throw new InvalidOperationException("Cannot delete the last remaining profile.");

        int idx = manifest.Profiles.FindIndex(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase));
        if (idx < 0)
            throw new KeyNotFoundException($"Profile '{profileId}' not found.");

        var removed = manifest.Profiles[idx];
        manifest.Profiles.RemoveAt(idx);
        if (string.Equals(manifest.ActiveProfile, removed.Id, StringComparison.OrdinalIgnoreCase))
            manifest.ActiveProfile = manifest.Profiles[0].Id;

        SaveManifest(manifest, baseDirOverride);

        try
        {
            string dir = GetProfileDir(removed.Id, baseDirOverride);
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Profile", $"Could not delete directory for '{removed.Id}': {ex.Message}");
        }

        DiagnosticLogger.Action("Profile", $"Deleted profile '{removed.Name}' ({removed.Id}); active is now '{manifest.ActiveProfile}'.");
        return manifest.ActiveProfile;
    }

    public static (int LangEdits, int TotalEdits) CountProfileEdits(string profileId, string currentLang, string? baseDirOverride = null)
    {
        string dir = GetProfileDir(profileId, baseDirOverride);
        if (!Directory.Exists(dir))
            return (0, 0);

        string safeLang = ModProject.SanitizeLangCode(currentLang);
        string curFileName = $"overrides_{safeLang}.json";
        int langEdits = 0;
        int totalEdits = 0;

        try
        {
            foreach (string file in Directory.GetFiles(dir, "overrides_*.json", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var doc = JsonSerializer.Deserialize<OverridesDocument>(File.ReadAllText(file), JsonOptions);
                    if (doc is null) continue;
                    int cnt = doc.CountAll();
                    totalEdits += cnt;
                    if (string.Equals(Path.GetFileName(file), curFileName, StringComparison.OrdinalIgnoreCase))
                        langEdits = cnt;
                }
                catch
                {
                }
            }
        }
        catch
        {
        }

        return (langEdits, totalEdits);
    }

    private static ProfilesManifest LoadManifestRaw(string manifestPath)
    {
        string? json = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                json = File.ReadAllText(manifestPath);
                break;
            }
            catch (IOException) when (attempt < 2)
            {
                Thread.Sleep(100);
            }
        }

        if (json is not null)
        {
            try
            {
                var doc = JsonSerializer.Deserialize<ProfilesManifest>(json, JsonOptions);
                if (doc is not null)
                {
                    doc.Profiles ??= new List<ProfileInfo>();
                    return doc;
                }
            }
            catch (JsonException ex)
            {
                DiagnosticLogger.Error("Profile", $"Corrupt profiles.json at '{manifestPath}'; preserving backup and scanning folders.", ex);
                ModProject.TryBackupCorruptFile(manifestPath);
            }
        }

        var recovered = new ProfilesManifest();
        string? profilesRoot = Path.GetDirectoryName(manifestPath);
        if (!string.IsNullOrWhiteSpace(profilesRoot) && Directory.Exists(profilesRoot))
        {
            foreach (string subDir in Directory.GetDirectories(profilesRoot).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                string folder = Path.GetFileName(subDir);
                if (string.IsNullOrWhiteSpace(folder)) continue;
                string id = SanitizeId(folder);
                if (recovered.Profiles.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)))
                    continue;
                recovered.Profiles.Add(new ProfileInfo
                {
                    Id = id,
                    Name = string.Equals(id, DefaultProfileId, StringComparison.OrdinalIgnoreCase) ? DefaultProfileName : folder,
                    CreatedUtc = DateTime.UtcNow.ToString("O"),
                });
            }
        }
        return recovered;
    }

    private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "prn", "aux", "nul",
        "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    };

    private static string SanitizeId(string? id)
    {
        string raw = string.IsNullOrWhiteSpace(id) ? DefaultProfileId : id.Trim();
        var sb = new StringBuilder(raw.Length);
        foreach (char ch in raw)
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch == '_' || ch == '-')
                sb.Append(char.ToLowerInvariant(ch));
        }
        string clean = sb.Length > 0 ? sb.ToString() : DefaultProfileId;
        if (WindowsReservedNames.Contains(clean))
            clean += "_p";
        return clean;
    }

    private static string BuildSlug(string name)
    {
        var sb = new StringBuilder(name.Length);
        bool lastDash = false;
        foreach (char ch in name)
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
                lastDash = false;
            }
            else if ((char.IsWhiteSpace(ch) || ch == '-' || ch == '_') && sb.Length > 0 && !lastDash)
            {
                sb.Append('_');
                lastDash = true;
            }
        }
        string slug = sb.ToString().Trim('_');
        if (slug.Length == 0)
            slug = "profile";
        if (slug.Length > 28)
            slug = slug[..28].Trim('_');
        if (slug.Length == 0)
            slug = "profile";
        if (WindowsReservedNames.Contains(slug))
            slug += "_p";
        return slug;
    }

    private static void WriteAtomicText(string targetPath, string text)
    {
        ModProject.WriteAtomicText(targetPath, text);
    }
}
