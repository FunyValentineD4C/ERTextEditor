using ERTextEditor.Core;
using ERTextEditor.UI;

namespace ERTextEditor;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--self-test")
            return RunSelfTest(args);

        if (args.Length > 0 && args[0] == "--build")
            return RunHeadlessBuild();

        if (args.Length >= 3 && args[0] == "--apply-update" && int.TryParse(args[1], out int parentPid))
            return UpdateService.ApplyUpdateMode(parentPid, args[2]);

        if (args.Length >= 2 && args[0] == "--cleanup-update")
        {
            string tempDir = args[1];
            _ = Task.Run(async () =>
            {
                await Task.Delay(500);
                UpdateService.TryCleanupTempUpdate(tempDir);
            });
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    private static int RunHeadlessBuild()
    {
        try
        {
            var cfg = ModProject.LoadConfig();
            var overrides = ModProject.LoadOverrides(cfg.Language);
            string? gameDir = GameLocator.FindGameDirectory(cfg.GameDir);
            using var oodle = OodleNative.TryLoad(GameLocator.FindOodleDll(gameDir));
            Bhd5Reader? bhd5 = (gameDir is not null && GameLocator.IsValidGameDirectory(gameDir))
                ? Bhd5Reader.Open(gameDir)
                : null;

            var summaries = ModProject.BuildMod(cfg, overrides, bhd5, oodle);
            foreach (var s in summaries)
            {
                Console.WriteLine($"Built {s.ArchiveKey}: {s.AppliedCount} edit(s) [{s.SourceAlgo} -> {s.OutputAlgo}], bytes={s.ByteSize}, path={s.OutputPath}");
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static int RunSelfTest(string[] args)
    {
        string gameDir = GetArg(args, "--game") ?? "";
        string modDir = GetArg(args, "--mod") ?? "";
        string outDir = GetArg(args, "--out") ?? Path.Combine(Path.GetTempPath(), "er_text_editor_selftest");

        if (!GameLocator.IsValidGameDirectory(gameDir))
        {
            Console.Error.WriteLine($"Invalid game directory: {gameDir}");
            return 2;
        }

        using var oodle = OodleNative.TryLoad(GameLocator.FindOodleDll(gameDir));
        if (oodle is null || !oodle.SupportsCompression)
        {
            Console.Error.WriteLine("oo2core_6_win64.dll not found or missing OodleLZ_Compress.");
            return 3;
        }

        var bhd5 = Bhd5Reader.Open(gameDir);
        var langs = bhd5.GetAvailableLanguages();
        Console.WriteLine($"Available vanilla languages ({langs.Count}): {string.Join(", ", langs)}");
        if (langs.Count < 10)
            throw new InvalidOperationException("Expected at least 10 vanilla languages in Data0.bhd.");

        // 0. Validate all 15 embedded UI localizations & UpdateService version parsing
        if (Localization.Locales.Count != 15)
            throw new InvalidDataException($"Expected 15 UI locales, found {Localization.Locales.Count}.");
        var enLoc = Localization.GetRawLocale("en") ?? throw new InvalidDataException("Missing en locale.");
        foreach (var locInfo in Localization.Locales)
        {
            var loc = Localization.GetRawLocale(locInfo.Code) ?? throw new InvalidDataException($"Missing {locInfo.Code}");
            foreach (string k in enLoc.Ui.Keys)
                if (!loc.Ui.ContainsKey(k))
                    throw new InvalidDataException($"Locale '{locInfo.Code}' missing ui key '{k}'.");
            foreach (string k in enLoc.Fmg.Keys)
                if (!loc.Fmg.ContainsKey(k))
                    throw new InvalidDataException($"Locale '{locInfo.Code}' missing fmg key '{k}'.");
            foreach (string k in enLoc.Tabs.Keys)
                if (!loc.Tabs.ContainsKey(k))
                    throw new InvalidDataException($"Locale '{locInfo.Code}' missing tab key '{k}'.");
        }
        if (!UpdateService.IsVersionNewer("v1.1.0", new Version(1, 0, 2)))
            throw new InvalidOperationException("IsVersionNewer failed on v1.1.0 > 1.0.2");
        if (UpdateService.IsVersionNewer("1.0.2", new Version(1, 1, 0)))
            throw new InvalidOperationException("IsVersionNewer failed on 1.0.2 <= 1.1.0");
        if (!UpdateService.IsVersionNewer("v1.1.1", new Version(1, 1, 0)))
            throw new InvalidOperationException("IsVersionNewer failed on v1.1.1 > 1.1.0");
        Console.WriteLine($"Validated {Localization.Locales.Count} embedded UI locales and UpdateService version checks.");

        // 1. Verify direct Vanilla BHD5/BDT reading across multiple scripts (RU, EN, ZH, JP)
        var expectedRivers = new Dictionary<string, string>
        {
            ["rusru"] = "Реки крови",
            ["engus"] = "Rivers of Blood",
            ["zhocn"] = "尸山血海",
            ["jpnjp"] = "屍山血河",
        };
        foreach (var (lang, expectedName) in expectedRivers)
        {
            if (!bhd5.TryReadMsgArchive(lang, "item", out byte[] raw, out string fname))
                throw new FileNotFoundException($"Missing vanilla archive for {lang}");
            var fmgs = Bnd4Fmg.LoadArchiveFmgs(raw, oodle);
            string actual = fmgs["WeaponName.fmg"][9040000];
            Console.WriteLine($"Vanilla [{lang}] {fname} WeaponName#9040000 = {actual}");
            if (actual != expectedName)
                throw new InvalidDataException($"Mismatch for {lang}: got '{actual}', expected '{expectedName}'.");
        }

        // 2. Verify mod overlay + DCX_KRAK build (if --mod provided, else Vanilla)
        var cfg = new AppConfig
        {
            GameDir = gameDir,
            ModOverlayDir = modDir,
            OutputDir = outDir,
            Language = "rusru",
            Compression = "krak",
        };
        var ov = new OverridesDocument();
        ov.Item["WeaponName.fmg"] = new Dictionary<string, string> { ["9040000"] = "Реки Мемов" };
        ov.Menu["GR_MenuText.fmg"] = new Dictionary<string, string> { ["131104"] = "ПОТРАЧЕНО" };

        var summaries = ModProject.BuildMod(cfg, ov, bhd5, oodle, outDir);
        foreach (var s in summaries)
        {
            Console.WriteLine($"Built {s.ArchiveKey}: {s.SourceAlgo} -> {s.OutputAlgo}, applied={s.AppliedCount}, bytes={s.ByteSize}, path={s.OutputPath}");
            if (s.OutputAlgo != "KRAK")
                throw new InvalidDataException($"Expected KRAK output, got {s.OutputAlgo}");
        }

        Console.WriteLine("SELF-TEST PASSED");
        return 0;
    }

    private static string? GetArg(string[] args, string flag)
    {
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == flag)
                return args[i + 1];
        }
        return null;
    }
}
