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

        DiagnosticLogger.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            var cfg = TryLoadConfigSafe();
            DiagnosticLogger.Crash("UIThread", e.Exception);
            string dumpPath = DiagnosticLogger.WriteCrashDump("UIThread", e.Exception, cfg);
            string uiLang = cfg?.UiLanguage ?? "en";
            try
            {
                string title = UiStrings.T(uiLang, "CrashDialogTitle");
                string msg = string.Format(
                    UiStrings.T(uiLang, "CrashDialogMsg"),
                    e.Exception.Message,
                    string.IsNullOrWhiteSpace(dumpPath) ? DiagnosticLogger.CurrentLogPath : dumpPath);
                MessageBox.Show(msg, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch
            {
                MessageBox.Show(e.Exception.ToString(), "ERTextEditor Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                DiagnosticLogger.Crash("AppDomain", ex);
                DiagnosticLogger.WriteCrashDump("AppDomain", ex, TryLoadConfigSafe());
            }
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            DiagnosticLogger.Error("UnobservedTask", "Unobserved background task exception", e.Exception);
            e.SetObserved();
        };

        ApplicationConfiguration.Initialize();
        DarkTheme.EnableProcessDarkMode();
        Application.Run(new MainForm());
        return 0;
    }

    private static AppConfig? TryLoadConfigSafe()
    {
        try
        {
            return ModProject.LoadConfig();
        }
        catch
        {
            return null;
        }
    }

    private static int RunHeadlessBuild()
    {
        DiagnosticLogger.Initialize();
        try
        {
            var cfg = ModProject.LoadConfig();
            DiagnosticLogger.Action("HeadlessBuild", $"Starting build: lang={cfg.Language}, comp={cfg.Compression}, profile={cfg.ActiveProfile}");
            var overrides = ModProject.LoadOverrides(cfg.Language, cfg.ActiveProfile);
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
            DiagnosticLogger.Info("HeadlessBuild", $"Completed build: archives={summaries.Count}");
            return 0;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Error("HeadlessBuild", "Headless build failed", ex);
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

        // 7. Stage 2 checks: EditHistory, Add/Delete IDs, CSV/XML/JSON round-trip, & TranslationHelper
        VerifyStage2Features(bhd5, oodle, gameDir, outDir);

        // 7b. DiagnosticLogger checks: rotation, privacy redaction, crash dump, and report export
        VerifyDiagnostics(outDir, gameDir, modDir);

        // 7c. Stage 3 checks: regulation.bin read-only decryption, param hints, reverse links, and unnamed ID audit
        VerifyStage3Regulation(bhd5, oodle, gameDir, modDir);

        // 7d. Profiles & v1.3.0 migration checks
        VerifyProfilesAndMigration(outDir);

        // 7e. Automatic NPC dialogue speaker mapping checks
        VerifyNpcDialogueMapping(bhd5, oodle);

        // 7f. Audit regression tests (validator, parser bounds, import/export, backups, sanitization)
        VerifyAuditRegressions(outDir, bhd5, oodle);

        // 8. End-to-end KRAK build + round-trip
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

    private static void VerifyStage2Features(Bhd5Reader bhd5, OodleNative oodle, string gameDir, string outDir)
    {
        // 1. EditHistory Undo / Redo
        var hist = new EditHistory();
        hist.Push(new EditBatch("Test", new List<EditAtom>
        {
            new("item", "WeaponName.fmg", "9040000", null, "A", false, false),
        }));
        if (!hist.CanUndo || hist.CanRedo)
            throw new InvalidOperationException("EditHistory initial state wrong.");
        var popped = hist.PopUndo() ?? throw new InvalidOperationException("PopUndo returned null.");
        if (popped.Changes[0].NewOverride != "A" || hist.CanUndo || !hist.CanRedo)
            throw new InvalidOperationException("EditHistory PopUndo state wrong.");
        var redone = hist.PopRedo() ?? throw new InvalidOperationException("PopRedo returned null.");
        if (redone.Changes[0].NewOverride != "A" || !hist.CanUndo || hist.CanRedo)
            throw new InvalidOperationException("EditHistory PopRedo state wrong.");

        // 2. Bnd4Fmg Add ID + Delete ID round-trip
        byte[] fmgV1 = BuildSyntheticFmgV1(new Dictionary<int, string> { [100] = "ToDelete", [200] = "Keep" });
        byte[] rawBnd = BuildSyntheticBnd4AsciiLongOffsets("TestTable.fmg", fmgV1);
        var patchRes = Bnd4Fmg.PatchMsgBnd(
            rawBnd,
            new Dictionary<string, Dictionary<int, string>> { ["TestTable.fmg"] = new() { [99000000] = "AddedWeapon" } },
            oodle,
            preferKrak: true,
            fmgDeletions: new Dictionary<string, HashSet<int>> { ["TestTable.fmg"] = new() { 100 } });
        var reparsed = Bnd4Fmg.LoadArchiveFmgs(patchRes.OutputBytes, oodle);
        if (reparsed["TestTable.fmg"].ContainsKey(100) ||
            reparsed["TestTable.fmg"][200] != "Keep" ||
            reparsed["TestTable.fmg"][99000000] != "AddedWeapon")
        {
            throw new InvalidDataException("Stage-2 Add/Delete ID round-trip failed.");
        }

        // 3. ImportExportService JSON, multi-line/quoted CSV, & WitchyBND XML
        string ioDir = Path.Combine(outDir, "_io_stage2");
        Directory.CreateDirectory(ioDir);

        var ov = new OverridesDocument();
        ov.Item["WeaponName.fmg"] = new() { ["9040000"] = "Quoted \"Katana\", Line1\nLine2" };
        ov.SetDeleted("menu", "GR_MenuText.fmg", "131104", true);
        string jsonPath = Path.Combine(ioDir, "test.json");
        ImportExportService.ExportJson(jsonPath, ov);
        var ovIn = ImportExportService.ImportJson(jsonPath);
        if (ovIn.Item["WeaponName.fmg"]["9040000"] != "Quoted \"Katana\", Line1\nLine2" || !ovIn.IsDeleted("menu", "GR_MenuText.fmg", "131104"))
            throw new InvalidDataException("JSON import/export round-trip failed.");

        string csvPath = Path.Combine(ioDir, "test.csv");
        ImportExportService.ExportCsv(csvPath, new[]
        {
            ("item", "WeaponName.fmg", "9040000", "Rivers of Blood", "Quoted \"Katana\", Line1\nLine2"),
        });
        var csvIn = ImportExportService.ImportCsv(csvPath);
        if (csvIn.Count != 1 || csvIn[0].EditedText != "Quoted \"Katana\", Line1\nLine2")
            throw new InvalidDataException("CSV multi-line/quote round-trip failed.");

        string xmlDir = Path.Combine(ioDir, "xml");
        ImportExportService.ExportWitchyXmlFolder(xmlDir, new Dictionary<string, Dictionary<int, string>>
        {
            ["WeaponName.fmg"] = new() { [9040000] = "XML Katana", [999] = "%null%" },
        });
        var (xmlFmgName, xmlEntries) = ImportExportService.ImportWitchyXmlFile(Path.Combine(xmlDir, "WeaponName.fmg.xml"));
        if (xmlFmgName != "WeaponName.fmg" || xmlEntries[9040000] != "XML Katana" || xmlEntries.ContainsKey(999))
            throw new InvalidDataException("WitchyBND XML round-trip failed.");

        // 4. TranslationHelper reference map & missing ID detection
        var refCfg = new AppConfig { GameDir = gameDir, Language = "rusru", ReferenceLanguage = "engus" };
        var refMap = TranslationHelper.LoadReferenceMap(refCfg, bhd5, oodle, "engus", gameDir);
        if (!refMap.TryGetValue(("item", "WeaponName.fmg", "9040000"), out string? refRivers) || refRivers != "Rivers of Blood")
            throw new InvalidDataException("TranslationHelper.LoadReferenceMap missing engus Rivers of Blood.");

        var syntheticTarget = new Dictionary<string, MergedArchive>(StringComparer.OrdinalIgnoreCase)
        {
            ["item"] = new MergedArchive
            {
                ArchiveKey = "item",
                OutputFileName = "item_dlc02.msgbnd.dcx",
                TemplateRawBytes = Array.Empty<byte>(),
                TemplateAlgo = "KRAK",
                Fmgs = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase)
                {
                    ["WeaponName.fmg"] = new Dictionary<int, string>(),
                },
                ChangedFromTemplate = new(),
                EntrySources = new(),
                Conflicts = new(),
                ActiveLayers = new(),
            },
        };
        var missing = TranslationHelper.FindMissingIdsFromLanguage(refCfg, bhd5, oodle, "engus", syntheticTarget, new OverridesDocument());
        if (!missing.Any(m => m.FmgName == "WeaponName.fmg" && m.Tid == 9040000 && m.EnglishText == "Rivers of Blood"))
            throw new InvalidDataException("TranslationHelper.FindMissingIdsFromLanguage failed to detect missing WeaponName#9040000.");

        Console.WriteLine("Validated Stage 2: EditHistory, Add/Delete IDs, JSON/CSV/WitchyXML I/O, and TranslationHelper.");
    }

    private static void VerifyStage3Regulation(Bhd5Reader bhd5, OodleNative oodle, string gameDir, string modDir)
    {
        var reg = RegulationReader.TryLoad(modDir, gameDir, oodle)
            ?? throw new InvalidOperationException("Failed to load regulation.bin in Stage 3 self-test.");
        if (reg.TotalIndexedRows <= 10000)
            throw new InvalidDataException($"Unexpected low TotalIndexedRows={reg.TotalIndexedRows}");
        if (!string.IsNullOrWhiteSpace(modDir) && File.Exists(Path.Combine(gameDir, "regulation.bin")) && !reg.HasVanillaComparison)
            throw new InvalidOperationException("Expected HasVanillaComparison=true when both mod and vanilla regulation.bin exist.");

        var wHint = reg.GetHint("WeaponName.fmg", 9040000, (fmg, id) => fmg == "ArtsName.fmg" && id == 1177 ? "Corpse Piler" : null)
            ?? throw new InvalidOperationException("Missing WeaponName#9040000 hint.");
        if (!wHint.Summary.Contains("Katana", StringComparison.Ordinal) ||
            !wHint.Summary.Contains("1177", StringComparison.Ordinal) ||
            !wHint.Summary.Contains("Corpse Piler", StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Unexpected WeaponName#9040000 hint: {wHint.Summary}");
        }

        if (reg.GetHint("WeaponName_dlc02.fmg", 9040000) is null)
            throw new InvalidOperationException("Expected DLC02 weapon hint lookup to normalize to base table.");

        var effHint = reg.GetHint("WeaponEffect.fmg", 6501, (fmg, id) => fmg == "WeaponName.fmg" && id == 1040000 ? "BanditKnife" : null)
            ?? throw new InvalidOperationException("Expected reverse WeaponEffect#6501 link to weapons.");
        if (!effHint.Summary.Contains("BanditKnife", StringComparison.Ordinal) || !effHint.Summary.Contains("1040000", StringComparison.Ordinal))
            throw new InvalidDataException($"Unexpected WeaponEffect#6501 hint: {effHint.Summary}");

        if (reg.NpcNameGroupCount <= 300)
            throw new InvalidDataException($"Unexpected low NpcNameGroupCount={reg.NpcNameGroupCount}");

        var vanillaReg = RegulationReader.TryLoad("", gameDir, oodle)
            ?? throw new InvalidOperationException("Expected vanilla regulation.bin to load.");
        if (vanillaReg.TotalIndexedRows <= 5000)
            throw new InvalidDataException($"Unexpected low vanilla TotalIndexedRows={vanillaReg.TotalIndexedRows}");

        var itemMerged = ModProject.LoadMergedArchive(new AppConfig { GameDir = gameDir, ModOverlayDir = modDir, Language = "rusru" }, bhd5, oodle, "rusru", "item")
            ?? throw new InvalidDataException("Missing item archive for unnamed param check.");
        var unnamed = reg.FindUnnamedParamEntries(
            new Dictionary<string, MergedArchive>(StringComparer.OrdinalIgnoreCase) { ["item"] = itemMerged },
            new OverridesDocument());

        if (RegulationReader.TryLoad(@"Z:\nonexistent_dir_xyz", @"Z:\nonexistent_dir_xyz", oodle) is not null)
            throw new InvalidOperationException("Expected null when regulation.bin paths do not exist.");

        Console.WriteLine($"Validated Stage 3: regulation.bin ({reg.SourceLabel}, rows={reg.TotalIndexedRows:N0}, npcGroups={reg.NpcNameGroupCount}, unnamed={unnamed.Count}), param hints, reverse links, and fallback safety.");
    }

    private static void VerifyProfilesAndMigration(string outDir)
    {
        string profTestRoot = Path.Combine(outDir, "_profiles_test");
        if (Directory.Exists(profTestRoot))
            Directory.Delete(profTestRoot, recursive: true);
        Directory.CreateDirectory(profTestRoot);

        // Simulate v1.3.0 legacy root overrides files before profiles existed
        var legacyRu = new OverridesDocument();
        legacyRu.Item["WeaponName.fmg"] = new() { ["9040000"] = "Легаси Реки" };
        File.WriteAllText(
            Path.Combine(profTestRoot, "overrides_rusru.json"),
            System.Text.Json.JsonSerializer.Serialize(legacyRu));

        var legacyEn = new OverridesDocument();
        legacyEn.Menu["GR_MenuText.fmg"] = new() { ["131104"] = "LEGACY DIED" };
        File.WriteAllText(
            Path.Combine(profTestRoot, "overrides_engus.json"),
            System.Text.Json.JsonSerializer.Serialize(legacyEn));

        var manifest = ProfileManager.InitializeAndMigrate(baseDirOverride: profTestRoot);
        if (manifest.ActiveProfile != ProfileManager.DefaultProfileId || manifest.Profiles.Count != 1)
            throw new InvalidOperationException("Expected initial profile manifest with Default active.");

        // Both legacy files migrated to Default, and original root files preserved intact
        if (!File.Exists(Path.Combine(profTestRoot, "overrides_rusru.json")))
            throw new InvalidOperationException("Migration should preserve legacy root overrides as backup.");
        var loadedRu = ModProject.LoadOverrides("rusru", ProfileManager.DefaultProfileId, profTestRoot);
        var loadedEn = ModProject.LoadOverrides("engus", ProfileManager.DefaultProfileId, profTestRoot);
        if (loadedRu.Item["WeaponName.fmg"]["9040000"] != "Легаси Реки" || loadedEn.Menu["GR_MenuText.fmg"]["131104"] != "LEGACY DIED")
            throw new InvalidDataException("Migrated v1.3.0 overrides mismatch.");

        // Idempotency check: newer edit in Default must NOT be overwritten by legacy file on 2nd init
        loadedRu.Item["WeaponName.fmg"]["9040000"] = "Обновлённый Дефолт";
        ModProject.SaveOverrides("rusru", loadedRu, ProfileManager.DefaultProfileId, profTestRoot);
        ProfileManager.InitializeAndMigrate(baseDirOverride: profTestRoot);
        if (ModProject.LoadOverrides("rusru", ProfileManager.DefaultProfileId, profTestRoot).Item["WeaponName.fmg"]["9040000"] != "Обновлённый Дефолт")
            throw new InvalidOperationException("Second InitializeAndMigrate overwrote Default profile.");

        // Create empty profile -> 0 edits
        var clean = ProfileManager.CreateProfile("Чистый", cloneFromProfileId: null, baseDirOverride: profTestRoot);
        if (ModProject.LoadOverrides("rusru", clean.Id, profTestRoot).CountAll() != 0)
            throw new InvalidOperationException("Clean profile must start empty.");

        // Clone profile -> inherits all languages independently
        var cloned = ProfileManager.CreateProfile("Альт Вариант", cloneFromProfileId: ProfileManager.DefaultProfileId, baseDirOverride: profTestRoot);
        var clonedRu = ModProject.LoadOverrides("rusru", cloned.Id, profTestRoot);
        if (clonedRu.Item["WeaponName.fmg"]["9040000"] != "Обновлённый Дефолт")
            throw new InvalidOperationException("Cloned profile missing copied rusru edits.");
        clonedRu.Item["WeaponName.fmg"]["9040000"] = "Только в клоне";
        ModProject.SaveOverrides("rusru", clonedRu, cloned.Id, profTestRoot);
        if (ModProject.LoadOverrides("rusru", ProfileManager.DefaultProfileId, profTestRoot).Item["WeaponName.fmg"]["9040000"] != "Обновлённый Дефолт")
            throw new InvalidOperationException("Editing cloned profile leaked into Default profile.");

        // Rename, Switch, Delete + guard against deleting last profile
        ProfileManager.RenameProfile(clean.Id, "Второй", profTestRoot);
        ProfileManager.SetActiveProfile(cloned.Id, profTestRoot);
        if (ProfileManager.GetActiveProfile(profTestRoot).Id != cloned.Id)
            throw new InvalidOperationException("SetActiveProfile failed.");

        string afterDel1 = ProfileManager.DeleteProfile(cloned.Id, profTestRoot);
        if (afterDel1 == cloned.Id)
            throw new InvalidOperationException("DeleteProfile left deleted profile active.");
        ProfileManager.DeleteProfile(clean.Id, profTestRoot);

        bool threwLast = false;
        try { ProfileManager.DeleteProfile(ProfileManager.DefaultProfileId, profTestRoot); }
        catch (InvalidOperationException) { threwLast = true; }
        if (!threwLast)
            throw new InvalidOperationException("Must prevent deleting the last remaining profile.");

        Console.WriteLine("Validated Profiles: v1.3.0 legacy migration, create/clone/rename/switch/delete isolation.");
    }

    private static void VerifyDiagnostics(string outDir, string gameDir, string modDir)
    {
        string diagRoot = Path.Combine(outDir, "_diag_test");
        if (Directory.Exists(diagRoot))
            Directory.Delete(diagRoot, recursive: true);

        DiagnosticLogger.Initialize(diagRoot);
        DiagnosticLogger.Info("SelfTest", "Session 1 startup check");
        DiagnosticLogger.Initialize(diagRoot);
        if (!File.Exists(DiagnosticLogger.PreviousLogPath))
            throw new InvalidOperationException("Expected ERTextEditor.prev.log after second Initialize().");

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\', '/');
        string samplePrivatePath = Path.Combine(userProfile, "SecretDocs", "test.txt");
        DiagnosticLogger.Info("SelfTest", $"Info probe path: {samplePrivatePath}");
        DiagnosticLogger.Action("SelfTest", "Action probe triggered");
        DiagnosticLogger.Warn("SelfTest", "Warning probe triggered");
        DiagnosticLogger.Error("SelfTest", $"Error near {samplePrivatePath}", new InvalidOperationException("Synthetic test exception"));

        string dumpPath = DiagnosticLogger.WriteCrashDump(
            "SelfTest",
            new InvalidOperationException($"Synthetic crash test at {samplePrivatePath}"),
            new AppConfig { GameDir = gameDir, ModOverlayDir = modDir, Language = "rusru", UiLanguage = "en" });
        if (string.IsNullOrWhiteSpace(dumpPath) || !File.Exists(dumpPath))
            throw new InvalidOperationException("Expected WriteCrashDump to create crash dump file.");
        string dumpText = File.ReadAllText(dumpPath);
        if (!dumpText.Contains("Synthetic crash test", StringComparison.Ordinal))
            throw new InvalidDataException("Crash dump missing expected exception message.");

        var diagCfg = new AppConfig
        {
            GameDir = gameDir,
            ModOverlayDir = modDir,
            OutputDir = outDir,
            Language = "rusru",
            UiLanguage = "en",
            ReferenceLanguage = "engus",
        };
        var diagOv = new OverridesDocument();
        diagOv.Item["WeaponName.fmg"] = new Dictionary<string, string> { ["9040000"] = "SecretUserEditShouldNotLeakInReport" };
        var snapshot = new DiagnosticWorkspaceSnapshot
        {
            TotalEntries = 47000,
            FilteredEntries = 100,
            PresentFmgCount = 39,
            SourcesDesc = "Vanilla Data0.bdt + Reforged",
            OodleLoaded = true,
            OodleCanCompress = true,
            Bhd5Loaded = true,
            ConflictCount = 1,
            ConflictSamples = new List<string> { "EventTextForTalk.fmg #100 (mod vs zz_NightreignRevive)" },
            ValidationIssueSamples = new List<string> { "WeaponName.fmg #9040000: Warning sample" },
        };

        string reportPath = Path.Combine(diagRoot, "test_report.txt");
        DiagnosticLogger.ExportReport(reportPath, diagCfg, diagOv, snapshot);
        string report = File.ReadAllText(reportPath);

        foreach (string header in new[]
        {
            "=== 1. ENVIRONMENT ===",
            "=== 2. CONFIGURATION",
            "=== 3. FILESYSTEM & ARCHIVE PROBE ===",
            "=== 4. WORKSPACE & OVERRIDES SUMMARY ===",
            "=== 5. LATEST CRASH DUMP ===",
            "=== 6. PREVIOUS SESSION LOG ===",
            "=== 7. CURRENT SESSION LOG ===",
        })
        {
            if (!report.Contains(header, StringComparison.Ordinal))
                throw new InvalidDataException($"Diagnostic report missing section: {header}");
        }

        if (report.Contains("SecretUserEditShouldNotLeakInReport", StringComparison.Ordinal))
            throw new InvalidDataException("Diagnostic report should not dump raw override text values.");
        if (!report.Contains("%USERPROFILE%", StringComparison.Ordinal))
            throw new InvalidDataException("Diagnostic report missing redacted %USERPROFILE% marker.");
        if (userProfile.Length > 3 && report.Contains(userProfile, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Diagnostic report leaked unredacted UserProfile path.");

        Console.WriteLine("Validated DiagnosticLogger: rotation, path redaction, crash dump, and report export.");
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

    private static void VerifyNpcDialogueMapping(Bhd5Reader bhd5, OodleNative oodle)
    {
        Dictionary<int, string> LoadNpcNames(string lang, out Dictionary<int, string> talkMsgs)
        {
            if (!bhd5.TryReadMsgArchive(lang, "item", out byte[] itemRaw, out _) ||
                !bhd5.TryReadMsgArchive(lang, "menu", out byte[] menuRaw, out _))
            {
                throw new FileNotFoundException($"Missing vanilla archives for {lang}");
            }

            var itemFmgs = Bnd4Fmg.LoadArchiveFmgs(itemRaw, oodle);
            var menuFmgs = Bnd4Fmg.LoadArchiveFmgs(menuRaw, oodle);

            var npcs = new Dictionary<int, string>();
            foreach (string fmg in new[] { "NpcName.fmg", "NpcName_dlc01.fmg", "NpcName_dlc02.fmg" })
            {
                if (itemFmgs.TryGetValue(fmg, out var tbl))
                {
                    foreach (var (k, v) in tbl)
                        npcs[k] = v;
                }
            }

            talkMsgs = new Dictionary<int, string>();
            foreach (string fmg in new[] { "TalkMsg.fmg", "TalkMsg_dlc01.fmg", "TalkMsg_dlc02.fmg" })
            {
                if (menuFmgs.TryGetValue(fmg, out var tbl))
                {
                    foreach (var (k, v) in tbl)
                        talkMsgs[k] = v;
                }
            }
            return npcs;
        }

        var ruNpc = LoadNpcNames("rusru", out var ruTalk);
        var enNpc = LoadNpcNames("engus", out var enTalk);
        string? LookupRu(int id) => ruNpc.TryGetValue(id, out string? v) ? v : null;
        string? LookupEn(int id) => enNpc.TryGetValue(id, out string? v) ? v : null;

        var ruGideon = NpcDialogueMapper.ResolveSpeaker(324001000, LookupRu)
            ?? throw new InvalidOperationException("Failed to resolve Russian Gideon speaker.");
        if (ruGideon.SpeakerKey != "npc:324" || !ruGideon.DisplayName.Contains("Гидеон", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Unexpected Russian Gideon mapping: {ruGideon}");

        int ruGideonCount = ruTalk
            .Where(kv => !TextMetadata.IsPlaceholderText(kv.Value, kv.Key))
            .Count(kv => NpcDialogueMapper.ResolveSpeaker(kv.Key, LookupRu)?.SpeakerKey == "npc:324");
        if (ruGideonCount < 240)
            throw new InvalidDataException($"Expected >= 240 Gideon lines in rusru, found {ruGideonCount}");

        var enGideon = NpcDialogueMapper.ResolveSpeaker(324001000, LookupEn)
            ?? throw new InvalidOperationException("Failed to resolve English Gideon speaker.");
        if (!enGideon.DisplayName.Contains("Gideon", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Unexpected English Gideon mapping: {enGideon}");

        // Collision guards
        var ru101 = NpcDialogueMapper.ResolveSpeaker(101001000, LookupRu)
            ?? throw new InvalidOperationException("Failed to resolve speaker 101.");
        if (ru101.SpeakerKey != "npc:101" || ru101.DisplayName.Contains("Поток", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"101 collision guard failed (rusru): {ru101}");
        var en101 = NpcDialogueMapper.ResolveSpeaker(101001000, LookupEn)
            ?? throw new InvalidOperationException("Failed to resolve English speaker 101.");
        if (en101.DisplayName.Contains("Torrent", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"101 collision guard failed (engus): {en101}");

        var ru320 = NpcDialogueMapper.ResolveSpeaker(320001000, LookupRu)
            ?? throw new InvalidOperationException("Failed to resolve Russian Roderika.");
        var en320 = NpcDialogueMapper.ResolveSpeaker(320001000, LookupEn)
            ?? throw new InvalidOperationException("Failed to resolve English Roderika.");
        if (!ru320.DisplayName.Contains("Родерика", StringComparison.OrdinalIgnoreCase) ||
            !en320.DisplayName.Contains("Roderika", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"320 Roderika mapping failed: ru='{ru320.DisplayName}', en='{en320.DisplayName}'");
        }

        var enDlc107 = NpcDialogueMapper.ResolveSpeaker(1070600000, LookupEn)
            ?? throw new InvalidOperationException("Failed to resolve DLC 107.");
        if (enDlc107.SpeakerKey != "npc:dlc107" || enDlc107.DisplayName.Contains("Dragon-Man", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"DLC 107 collision guard failed: {enDlc107}");

        // Shared speaker block splits
        void AssertSplit(int tid, string expectedKey)
        {
            var sp = NpcDialogueMapper.ResolveSpeaker(tid, LookupEn)
                ?? throw new InvalidOperationException($"Null split speaker for {tid}");
            if (sp.SpeakerKey != expectedKey)
                throw new InvalidDataException($"Split mismatch for {tid}: got '{sp.SpeakerKey}', expected '{expectedKey}'");
        }
        AssertSplit(310001000, "npc:310_irina");
        AssertSplit(310021000, "npc:310_hyetta");
        AssertSplit(318001000, "npc:318_yura");
        AssertSplit(318080000, "npc:318_shabriri");

        // Boss & DLC speaker assertions (English)
        void AssertEnContains(int tid, string expectedKey, string expectedSubstr)
        {
            var sp = NpcDialogueMapper.ResolveSpeaker(tid, LookupEn)
                ?? throw new InvalidOperationException($"Null speaker for {tid}");
            if (sp.SpeakerKey != expectedKey || !sp.DisplayName.Contains(expectedSubstr, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Boss/DLC mismatch for {tid}: got key='{sp.SpeakerKey}', name='{sp.DisplayName}', expected='{expectedKey}' / '{expectedSubstr}'");
        }
        AssertEnContains(203900000, "npc:203", "Malenia");
        AssertEnContains(204001000, "npc:204", "Morgott");
        AssertEnContains(209900000, "npc:209", "Mohg");
        AssertEnContains(1010300000, "npc:dlc101", "Messmer");
        AssertEnContains(1040200000, "npc:dlc104", "Midra");
        AssertEnContains(1130100000, "npc:dlc113", "Queelign");
        int firstAnsbach = enTalk.Keys.First(id => id >= 1_000_000_000 && id / 10_000_000 == 116);
        int firstLeda = enTalk.Keys.First(id => id >= 1_000_000_000 && id / 10_000_000 == 118);
        AssertEnContains(firstAnsbach, "npc:dlc116", "Ansbach");
        AssertEnContains(firstLeda, "npc:dlc118", "Leda");
        AssertEnContains(1200100000, "npc:dlc120", "Ymir");
        AssertEnContains(1250200000, "npc:dlc125", "Dryleaf");

        // Reverse NpcName -> SpeakerKey checks
        if (NpcDialogueMapper.TryGetSpeakerKeyForNpcNameId(132400) != "npc:324" ||
            NpcDialogueMapper.TryGetSpeakerKeyForNpcNameId(902120000) != "npc:203" ||
            NpcDialogueMapper.TryGetSpeakerKeyForNpcNameId(141600) != "npc:dlc116" ||
            NpcDialogueMapper.TryGetSpeakerKeyForNpcNameId(110100) is not null)
        {
            throw new InvalidOperationException("Reverse NpcName -> SpeakerKey check failed.");
        }

        // Coverage across non-placeholder TalkMsg rows
        var nonPlaceholder = enTalk.Where(kv => !TextMetadata.IsPlaceholderText(kv.Value, kv.Key)).ToList();
        int mapped = nonPlaceholder.Count(kv => NpcDialogueMapper.ResolveSpeaker(kv.Key, LookupEn) is not null);
        double pct = nonPlaceholder.Count > 0 ? (mapped * 100.0) / nonPlaceholder.Count : 0.0;
        if (pct < 98.0)
            throw new InvalidDataException($"TalkMsg speaker coverage {pct:F2}% below 98.0% threshold ({mapped}/{nonPlaceholder.Count}).");

        Console.WriteLine($"Validated NpcDialogueMapper: Gideon(ru)={ruGideonCount} lines, coverage={mapped}/{nonPlaceholder.Count} ({pct:F1}%), splits/bosses/DLC/reverse OK.");
    }

    private static void VerifyAuditRegressions(string outDir, Bhd5Reader bhd5, OodleNative oodle)
    {
        // 1. TextValidator %n, %*d, %S, and unchanged angle-bracket false-positive guard
        if (!TextValidator.Validate("HP: %d", "HP: %n", "en").HasCrashRisk)
            throw new InvalidOperationException("%d -> %n must trigger CrashRisk.");
        if (!TextValidator.Validate("Val: %d", "Val: %*d", "en").HasCrashRisk)
            throw new InvalidOperationException("%*d must trigger CrashRisk.");
        if (!TextValidator.Validate("Name: %s", "Name: %d", "en").HasCrashRisk ||
            !TextValidator.Validate("Name: %S", "Name: %d", "en").HasCrashRisk)
            throw new InvalidOperationException("%S/%s -> %d must trigger CrashRisk.");
        if (TextValidator.Validate("HP < 50% -> ok", "HP < 50% -> fine", "en").HasWarnings)
            throw new InvalidOperationException("Unchanged angle brackets produced false-positive TagBracket warning.");

        // 2. NormalizeSearch single-pass equivalence
        string norm = TextMetadata.NormalizeSearch("  \r\nЁжик\u00A0и\tМеч  ");
        if (norm != "ежик и меч")
            throw new InvalidDataException($"NormalizeSearch mismatch: '{norm}'");

        // 3. ImportExportService edge cases (null JSON dicts, case-insensitivity, 4-col CSV header, mid-field quotes, XML ctrl chars)
        string regDir = Path.Combine(outDir, "_audit_regressions");
        if (Directory.Exists(regDir))
            Directory.Delete(regDir, recursive: true);
        Directory.CreateDirectory(regDir);

        string nullJsonPath = Path.Combine(regDir, "null_fields.json");
        File.WriteAllText(nullJsonPath, "{\"item\":{\"WeaponName.fmg\":{\"9040000\":\"Katana\"}},\"deleted\":null}");
        var impDoc = ImportExportService.ImportJson(nullJsonPath);
        if (impDoc.Deleted is null || impDoc.Menu is null || impDoc.Item["weaponname.fmg"]["9040000"] != "Katana")
            throw new InvalidDataException("ImportJson null-coalescing / IgnoreCase normalization failed.");

        string csv4Path = Path.Combine(regDir, "four_col.csv");
        File.WriteAllText(csv4Path, "Archive,FmgName,IdKey,EditedText\nitem,WeaponName.fmg,9040000,5\" blade\n");
        var csv4Rows = ImportExportService.ImportCsv(csv4Path);
        if (csv4Rows.Count != 1 || csv4Rows[0].IdKey != "9040000" || csv4Rows[0].EditedText != "5\" blade")
            throw new InvalidDataException($"CSV 4-col / unquoted quote regression failed: count={csv4Rows.Count}");

        string xmlSanDir = Path.Combine(regDir, "xml_ctrl");
        ImportExportService.ExportWitchyXmlFolder(xmlSanDir, new Dictionary<string, Dictionary<int, string>>
        {
            ["GoodsName.fmg"] = new() { [1] = "LineA\u0007Bell\nLineB" },
        });
        var (_, xmlSanEntries) = ImportExportService.ImportWitchyXmlFile(Path.Combine(xmlSanDir, "GoodsName.fmg.xml"));
        if (xmlSanEntries[1] != "LineABell\nLineB")
            throw new InvalidDataException("XML control character sanitization failed.");

        // 4. Path sanitization, corrupt override backup, reserved Windows profile IDs
        string safeLang = ModProject.SanitizeLangCode("..\\..\\evil");
        if (safeLang.Contains('.') || safeLang.Contains('\\') || safeLang.Contains('/'))
            throw new InvalidDataException($"SanitizeLangCode failed: '{safeLang}'");

        string profRoot = Path.Combine(regDir, "prof_corrupt");
        ProfileManager.InitializeAndMigrate(baseDirOverride: profRoot);
        var conProf = ProfileManager.CreateProfile("con", baseDirOverride: profRoot);
        if (string.Equals(conProf.Id, "con", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("ProfileManager failed to avoid Windows reserved device name 'con'.");

        string ovPath = ModProject.GetOverridesPath("rusru", ProfileManager.DefaultProfileId, profRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(ovPath)!);
        File.WriteAllText(ovPath, "{broken json!!!");
        _ = ModProject.LoadOverrides("rusru", ProfileManager.DefaultProfileId, profRoot);
        if (Directory.GetFiles(Path.GetDirectoryName(ovPath)!, "*.corrupt_*.bak").Length == 0)
            throw new InvalidDataException("Corrupt overrides backup (.corrupt_*.bak) was not created.");

        // 5. Seamless Co-op malformed JSON fallback
        string scBadDir = Path.Combine(regDir, "sc_bad");
        Directory.CreateDirectory(scBadDir);
        File.WriteAllText(Path.Combine(scBadDir, "english.json"), "{ invalid");
        if (SeamlessCoopLocale.Load(scBadDir, "engus") is not null)
            throw new InvalidDataException("Expected null when Seamless Co-op JSON is corrupt.");

        // 6. DcxCodec.PeekAlgorithm & malformed DCX bounds check
        if (!bhd5.TryReadMsgArchive("engus", "item", out byte[] sampleDcx, out _))
            throw new FileNotFoundException("Missing engus archive for PeekAlgorithm test.");
        string peeked = DcxCodec.PeekAlgorithm(sampleDcx);
        if (peeked is not ("KRAK" or "ZSTD" or "DFLT" or "NONE"))
            throw new InvalidDataException($"Unexpected PeekAlgorithm result: {peeked}");

        bool threwTruncated = false;
        try { DcxCodec.Decompress(new byte[76], oodle, out _); }
        catch (InvalidDataException) { threwTruncated = true; }
        if (!threwTruncated)
            throw new InvalidOperationException("Expected InvalidDataException for malformed 76-byte buffer.");

        Console.WriteLine("Validated audit regressions: TextValidator, ImportExport, backups/sanitization, Seamless fallback, and parser bounds OK.");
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
