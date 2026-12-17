using System.Buffers.Binary;
using System.Text;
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
                Console.WriteLine($"Built {s.ArchiveKey}: {s.AppliedCount} edit(s) [{s.SourceAlgo} -> {s.OutputAlgo}], layers={s.MergedLayerCount}, bytes={s.ByteSize}, path={s.OutputPath}");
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
        if (!UpdateService.IsVersionNewer("v1.2.0", new Version(1, 1, 1)))
            throw new InvalidOperationException("IsVersionNewer failed on v1.2.0 > 1.1.1");
        if (UpdateService.IsVersionNewer("1.1.1", new Version(1, 2, 0)))
            throw new InvalidOperationException("IsVersionNewer failed on 1.1.1 <= 1.2.0");
        Console.WriteLine($"Validated {Localization.Locales.Count} embedded UI locales and UpdateService checks.");

        // 1. Validate DLC01/02 metadata helpers & TextValidator crash-risk detection
        if (!TextMetadata.GetFmgLabel("WeaponName_dlc02.fmg", "en").EndsWith("[DLC2]", StringComparison.Ordinal))
            throw new InvalidOperationException("Expected [DLC2] label suffix for WeaponName_dlc02.fmg.");
        if (TextMetadata.GetFamilyForFmg("WeaponCaption_dlc02.fmg") != "Weapon" || !TextMetadata.IsWeaponCopyFmg("WeaponCaption_dlc02.fmg"))
            throw new InvalidOperationException("DLC02 family or IsWeaponCopyFmg lookup failed.");
        if (!TextMetadata.IsPlaceholderText("ERR dummy", int.MaxValue))
            throw new InvalidOperationException("Expected ERR dummy to be treated as placeholder.");

        if (TextValidator.Validate("Deals %d damage (100%%) <?icon@1?>", "Deals %d damage (99%%) <?icon@1?>", "en").HasWarnings)
            throw new InvalidOperationException("Safe format validation produced unexpected warning.");
        if (TextValidator.Validate("%null%", "Clean text", "en").HasWarnings)
            throw new InvalidOperationException("%null% produced false warning.");
        if (!TextValidator.Validate("Cost: %d", "Cost: %s", "en").HasCrashRisk)
            throw new InvalidOperationException("%d -> %s must raise CrashRisk.");
        if (!TextValidator.Validate("Plain", "Oops %s", "en").HasCrashRisk)
            throw new InvalidOperationException("Extra %s must raise CrashRisk.");
        if (TextValidator.Validate("HP: %d", "HP: high", "en").Issues.All(i => i.Code != "PrintfMissing"))
            throw new InvalidOperationException("Missing %d must raise PrintfMissing warning.");
        if (TextValidator.Validate("<font color='#fff'>Hi</font>", "<font color='#fff'>Hi", "en").Issues.All(i => i.Code != "HtmlFont"))
            throw new InvalidOperationException("Unclosed <font> must raise HtmlFont warning.");
        if (!TextValidator.Validate("Hello", "Hello\0World", "en").HasCrashRisk)
            throw new InvalidOperationException("Embedded NUL must raise CrashRisk.");
        if (TextValidator.Validate("Wanderer {} joined ({})", "Игрок {} зашёл ({})", "en", checkBracePlaceholders: true).HasCrashRisk)
            throw new InvalidOperationException("Valid {} placeholders produced unexpected CrashRisk.");
        if (!TextValidator.Validate("Wanderer {} joined", "Игрок зашёл", "en", checkBracePlaceholders: true).HasCrashRisk)
            throw new InvalidOperationException("Missing {} placeholder must raise CrashRisk.");
        if (!TextValidator.Validate("Wanderer {} joined", "Игрок { зашёл", "en", checkBracePlaceholders: true).HasCrashRisk)
            throw new InvalidOperationException("Stray '{' must raise CrashRisk.");
        Console.WriteLine("Validated DLC01/02 metadata helpers and TextValidator crash-risk rules (incl. {}).");

        // 2. Synthetic BND4 edge cases: FMG v1 + LongOffsets (40-byte entries) + non-Unicode ASCII BND4
        VerifySyntheticBnd4Variants(oodle);

        // 3. Direct Vanilla BHD5/BDT reading across 4 scripts (RU, EN, ZH, JP)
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

        // 4. Real-world mod overlay / 3-way merge check (e.g. ERR mod + zz_NightreignRevive)
        if (!string.IsNullOrWhiteSpace(modDir))
        {
            var realCfg = new AppConfig
            {
                GameDir = gameDir,
                ModOverlayDir = modDir,
                OutputDir = outDir,
                Language = "rusru",
                Compression = "krak",
            };
            var mergedItem = ModProject.LoadMergedArchive(realCfg, bhd5, oodle, "rusru", "item")
                ?? throw new InvalidDataException("Expected merged item archive.");
            var mergedMenu = ModProject.LoadMergedArchive(realCfg, bhd5, oodle, "rusru", "menu")
                ?? throw new InvalidDataException("Expected merged menu archive.");

            if (mergedItem.Fmgs.TryGetValue("WeaponName_dlc02.fmg", out var dlc02Weapons) && dlc02Weapons.Count > 1)
                throw new InvalidDataException("ERR consolidated WeaponName_dlc02.fmg was unexpectedly overwritten.");

            if (modDir.Contains("NightreignRevive", StringComparison.OrdinalIgnoreCase) &&
                (!mergedMenu.Fmgs["EventTextForTalk.fmg"].ContainsKey(22000003) ||
                 !mergedMenu.Fmgs["TutorialTitle.fmg"].ContainsKey(7510004)))
            {
                throw new InvalidDataException("NightreignRevive additions missing after 3-way merge.");
            }
            Console.WriteLine($"Real multi-mod merge ok: item layers=[{string.Join(", ", mergedItem.ActiveLayers)}], menu layers=[{string.Join(", ", mergedMenu.ActiveLayers)}], menuConflicts={mergedMenu.Conflicts.Count}");
        }

        // 5. Synthetic 2-mod 3-way merge + conflict detection + legacy pre-1.12 migration tests
        VerifySyntheticMultiModAndLegacyMigration(bhd5, oodle, gameDir, outDir);

        // 6. Seamless Co-op locale load, edit, backup (.orig), and round-trip build
        string? scDir = SeamlessCoopLocale.FindLocaleDirectory("", gameDir, modDir);
        if (scDir is not null)
        {
            var scLoaded = SeamlessCoopLocale.Load(scDir, "rusru")
                ?? throw new InvalidDataException($"Failed to load Seamless Co-op locale from {scDir}");
            if (!scLoaded.Entries.TryGetValue("MODGOODSNAME_HOSTINGITEM", out string? origPot) || scLoaded.Entries.Count < 100)
                throw new InvalidDataException($"Unexpected Seamless Co-op entries count={scLoaded.Entries.Count}");

            string scTestOut = Path.Combine(outDir, "_seamless_test_locale");
            Directory.CreateDirectory(scTestOut);
            File.WriteAllText(Path.Combine(scTestOut, "russian.json"), "{\"MODGOODSNAME_HOSTINGITEM\": \"Existing\"}\n");
            var scOv = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
            {
                [SeamlessCoopLocale.ItemsCategory] = new(StringComparer.Ordinal) { ["MODGOODSNAME_HOSTINGITEM"] = "Тестовый горшок" },
            };
            var scBuilt = SeamlessCoopLocale.BuildLocaleFile(scLoaded, scOv, scTestOut)
                ?? throw new InvalidDataException("Seamless Co-op BuildLocaleFile returned null.");
            if (!File.Exists(Path.Combine(scTestOut, "russian.json.orig")))
                throw new InvalidDataException("Expected .orig backup when overwriting Seamless Co-op locale file.");
            var scReloaded = SeamlessCoopLocale.Load(scTestOut, "rusru");
            if (scReloaded is null || scReloaded.Entries["MODGOODSNAME_HOSTINGITEM"] != "Existing")
                throw new InvalidDataException("Expected Load() to prefer .orig baseline.");
            Console.WriteLine($"Validated Seamless Co-op locale: dir={scDir}, keys={scLoaded.Entries.Count}, MODGOODSNAME_HOSTINGITEM='{origPot}', builtBytes={scBuilt.ByteSize}");
        }

        // 7. End-to-end KRAK build + round-trip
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

        var summaries = ModProject.BuildMod(cfg, ov, bhd5, oodle, outDir, seamlessOutDirOverride: Path.Combine(outDir, "_seamless_out"));
        foreach (var s in summaries)
        {
            Console.WriteLine($"Built {s.ArchiveKey}: {s.SourceAlgo} -> {s.OutputAlgo}, applied={s.AppliedCount}, layers={s.MergedLayerCount}, bytes={s.ByteSize}, path={s.OutputPath}");
            if (s.ArchiveKey != SeamlessCoopLocale.ArchiveKey && s.OutputAlgo != "KRAK")
                throw new InvalidDataException($"Expected KRAK output, got {s.OutputAlgo}");
        }

        Console.WriteLine("SELF-TEST PASSED");
        return 0;
    }

    private static void VerifySyntheticBnd4Variants(OodleNative oodle)
    {
        // Build a synthetic FMG v1 blob
        byte[] fmgV1 = BuildSyntheticFmgV1(new Dictionary<int, string> { [100] = "V1 Entry" });
        var parsedV1 = Bnd4Fmg.ParseFmg(fmgV1);
        if (!parsedV1.TryGetValue(100, out string? v1Text) || v1Text != "V1 Entry")
            throw new InvalidDataException("FMG v1 parsing failed.");

        // Build an uncompressed non-Unicode BND4 with 64-bit long data offsets (rawFmt = 0x2E | 0x10 = 0x3E, bitBigEndian=0)
        byte[] rawBnd = BuildSyntheticBnd4AsciiLongOffsets("TestTable.fmg", fmgV1);
        var loaded = Bnd4Fmg.LoadArchiveFmgs(rawBnd, oodle);
        if (!loaded.TryGetValue("TestTable.fmg", out var tbl) || tbl[100] != "V1 Entry")
            throw new InvalidDataException("Non-Unicode LongOffsets BND4 load failed.");

        var patchRes = Bnd4Fmg.PatchMsgBnd(
            rawBnd,
            new Dictionary<string, Dictionary<int, string>> { ["TestTable.fmg"] = new() { [100] = "Patched V2" } },
            oodle,
            preferKrak: true);
        var reparsed = Bnd4Fmg.LoadArchiveFmgs(patchRes.OutputBytes, oodle);
        if (reparsed["TestTable.fmg"][100] != "Patched V2")
            throw new InvalidDataException("Patched synthetic LongOffsets BND4 verification failed.");
        Console.WriteLine("Validated FMG v1 + non-Unicode + 64-bit LongOffsets BND4 round-trip.");
    }

    private static void VerifySyntheticMultiModAndLegacyMigration(
        Bhd5Reader bhd5,
        OodleNative oodle,
        string gameDir,
        string outDir)
    {
        if (!bhd5.TryReadMsgArchive("engus", "item", out byte[] vanillaRaw, out _))
            throw new FileNotFoundException("Missing engus vanilla item archive.");

        string synthRoot = Path.Combine(outDir, "_synth_mods");
        string modADir = Path.Combine(synthRoot, "ModA");
        string modBDir = Path.Combine(synthRoot, "ModB");
        string legacyDir = Path.Combine(synthRoot, "LegacyMod");
        Directory.CreateDirectory(Path.Combine(modADir, "msg", "engus"));
        Directory.CreateDirectory(Path.Combine(modBDir, "msg", "engus"));
        Directory.CreateDirectory(Path.Combine(legacyDir, "msg", "engus"));

        var patchA = Bnd4Fmg.PatchMsgBnd(
            vanillaRaw,
            new Dictionary<string, Dictionary<int, string>>
            {
                ["WeaponName.fmg"] = new() { [9040000] = "ModA Sword", [1000000] = "Shared ModA" },
            },
            oodle,
            preferKrak: true);
        File.WriteAllBytes(Path.Combine(modADir, "msg", "engus", "item_dlc02.msgbnd.dcx"), patchA.OutputBytes);

        var patchB = Bnd4Fmg.PatchMsgBnd(
            vanillaRaw,
            new Dictionary<string, Dictionary<int, string>>
            {
                ["WeaponName.fmg"] = new() { [1010000] = "ModB Dagger", [1000000] = "Shared ModB" },
            },
            oodle,
            preferKrak: true);
        File.WriteAllBytes(Path.Combine(modBDir, "msg", "engus", "item_dlc02.msgbnd.dcx"), patchB.OutputBytes);

        var mergeCfg = new AppConfig
        {
            GameDir = gameDir,
            ModOverlayDir = $"{modADir};{modBDir}",
            OutputDir = outDir,
            Language = "engus",
            Compression = "krak",
        };
        var merged = ModProject.LoadMergedArchive(mergeCfg, bhd5, oodle, "engus", "item")
            ?? throw new InvalidDataException("Synthetic 2-mod merge returned null.");

        if (merged.Fmgs["WeaponName.fmg"][9040000] != "ModA Sword")
            throw new InvalidDataException("3-way merge lost ModA-only edit!");
        if (merged.Fmgs["WeaponName.fmg"][1010000] != "ModB Dagger")
            throw new InvalidDataException("3-way merge lost ModB-only edit!");
        if (merged.Fmgs["WeaponName.fmg"][1000000] != "Shared ModB")
            throw new InvalidDataException("3-way merge did not let ModB win overlapping edit!");
        if (!merged.Conflicts.ContainsKey(("WeaponName.fmg", 1000000)))
            throw new InvalidDataException("3-way merge failed to record conflict on WeaponName#1000000.");

        // Legacy pre-1.12 mod migration test (item.msgbnd.dcx -> item_dlc02.msgbnd.dcx)
        var patchLegacy = Bnd4Fmg.PatchMsgBnd(
            vanillaRaw,
            new Dictionary<string, Dictionary<int, string>>
            {
                ["WeaponName.fmg"] = new() { [9040000] = "Legacy Sword" },
            },
            oodle,
            preferKrak: true);
        File.WriteAllBytes(Path.Combine(legacyDir, "msg", "engus", "item.msgbnd.dcx"), patchLegacy.OutputBytes);

        var legacyCfg = new AppConfig
        {
            GameDir = gameDir,
            ModOverlayDir = legacyDir,
            OutputDir = outDir,
            Language = "engus",
            Compression = "krak",
        };
        var migrated = ModProject.LoadMergedArchive(legacyCfg, bhd5, oodle, "engus", "item")
            ?? throw new InvalidDataException("Legacy migration returned null.");
        if (migrated.OutputFileName != "item_dlc02.msgbnd.dcx" ||
            migrated.Fmgs["WeaponName.fmg"][9040000] != "Legacy Sword" ||
            migrated.Fmgs["WeaponName.fmg"].Count < 100)
        {
            throw new InvalidDataException("Legacy item.msgbnd.dcx -> item_dlc02.msgbnd.dcx migration failed.");
        }

        Console.WriteLine("Validated synthetic 3-way merge, conflict tracking, and legacy mod migration.");
    }

    private static byte[] BuildSyntheticFmgV1(Dictionary<int, string> entries)
    {
        var sorted = entries.OrderBy(kv => kv.Key).ToList();
        int minHeader = 0x1C;
        int rangesOff = minHeader;
        int strOffTbl = rangesOff + sorted.Count * 12;
        int strDataStart = strOffTbl + sorted.Count * 4;

        using var blobMs = new MemoryStream();
        var offsets = new int[sorted.Count];
        for (int i = 0; i < sorted.Count; i++)
        {
            offsets[i] = strDataStart + (int)blobMs.Position;
            byte[] utf16 = Encoding.Unicode.GetBytes(sorted[i].Value);
            blobMs.Write(utf16);
            blobMs.WriteByte(0);
            blobMs.WriteByte(0);
        }

        int totalSize = strDataStart + (int)blobMs.Length;
        byte[] data = new byte[totalSize];
        data[0x02] = 1; // v1
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0x04, 4), totalSize);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0x0C, 4), sorted.Count);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0x10, 4), sorted.Count);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(0x14, 4), strOffTbl);

        for (int i = 0; i < sorted.Count; i++)
        {
            int rp = rangesOff + i * 12;
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(rp, 4), i);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(rp + 4, 4), sorted[i].Key);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(rp + 8, 4), sorted[i].Key);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(strOffTbl + i * 4, 4), offsets[i]);
        }
        blobMs.ToArray().CopyTo(data, strDataStart);
        return data;
    }

    private static byte[] BuildSyntheticBnd4AsciiLongOffsets(string fileName, byte[] blob)
    {
        byte[] nameBytes = Encoding.UTF8.GetBytes(fileName + "\0");
        int headerSize = 0x40;
        int entryHeaderSize = 40; // flags(8)+compSize(8)+uncompSize(8)+longOffset(8)+id(4)+nameOffset(4)
        int nameOffset = headerSize + entryHeaderSize;
        int dataStart = ((nameOffset + nameBytes.Length + 15) / 16) * 16;

        byte[] bnd = new byte[dataStart + blob.Length];
        "BND4"u8.CopyTo(bnd.AsSpan(0, 4));
        bnd[0x0A] = 0; // bitBigEndian = false
        BinaryPrimitives.WriteInt32LittleEndian(bnd.AsSpan(0x0C, 4), 1);
        BinaryPrimitives.WriteInt64LittleEndian(bnd.AsSpan(0x10, 8), headerSize);
        BinaryPrimitives.WriteInt64LittleEndian(bnd.AsSpan(0x20, 8), entryHeaderSize);
        BinaryPrimitives.WriteInt64LittleEndian(bnd.AsSpan(0x28, 8), dataStart);
        bnd[0x30] = 0; // Unicode = false (UTF-8/ASCII)
        bnd[0x31] = 0x3E; // IDs | Names1 | Names2 | LongOffsets | Compression

        int o = headerSize;
        bnd[o] = 0x40;
        BinaryPrimitives.WriteInt32LittleEndian(bnd.AsSpan(o + 4, 4), -1);
        BinaryPrimitives.WriteInt64LittleEndian(bnd.AsSpan(o + 8, 8), blob.Length);
        BinaryPrimitives.WriteInt64LittleEndian(bnd.AsSpan(o + 16, 8), blob.Length);
        BinaryPrimitives.WriteInt64LittleEndian(bnd.AsSpan(o + 24, 8), dataStart);
        BinaryPrimitives.WriteInt32LittleEndian(bnd.AsSpan(o + 32, 4), 10);
        BinaryPrimitives.WriteInt32LittleEndian(bnd.AsSpan(o + 36, 4), nameOffset);

        nameBytes.CopyTo(bnd, nameOffset);
        blob.CopyTo(bnd, dataStart);
        return bnd;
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
