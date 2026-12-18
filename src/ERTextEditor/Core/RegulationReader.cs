using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ERTextEditor.Core;

public sealed record ParamHintResult(
    string Summary,
    string? ShortLinkFallback,
    string? DevRowName,
    string? SearchTag);

public sealed record UnnamedParamCandidate(
    string ArchiveKey,
    string FmgName,
    int Tid,
    string HintSummary,
    string DevRowName,
    bool IsModOnly);

/// <summary>
/// Strictly read-only regulation.bin decryptor and param cross-reference helper for ER 1.12+.
/// Reads weapon/armor/talisman/goods/gem/spell/skill/NPC/SpEffect stats so modders and translators
/// can identify IDs even before text exists. Never throws on missing or unrecognized formats.
/// </summary>
public sealed class RegulationIndex
{
    public string SourcePath { get; }
    public string SourceLabel { get; }
    public int TotalIndexedRows { get; }
    public bool HasVanillaComparison { get; }

    private readonly Dictionary<int, WeaponInfo> _weapons = new();
    private readonly Dictionary<int, ProtectorInfo> _protectors = new();
    private readonly Dictionary<int, AccessoryInfo> _accessories = new();
    private readonly Dictionary<int, GoodsInfo> _goods = new();
    private readonly Dictionary<int, GemInfo> _gems = new();
    private readonly Dictionary<int, MagicInfo> _magics = new();
    private readonly Dictionary<int, SwordArtInfo> _swordArts = new();
    private readonly Dictionary<int, SpEffectInfo> _spEffects = new();
    private readonly Dictionary<int, List<NpcVariantInfo>> _npcByNameId = new();
    private readonly Dictionary<int, List<int>> _weaponsByWeaponEffectMsg = new();
    private readonly Dictionary<int, List<int>> _gemsByGemEffectMsg = new();
    private readonly Dictionary<int, List<int>> _weaponsByArtId = new();
    private readonly Dictionary<int, List<int>> _gemsByArtId = new();
    private readonly Dictionary<int, List<ActionBtnInfo>> _actionBtnsByTextId = new();
    private readonly Dictionary<int, List<TutorialInfo>> _tutorialsByTextId = new();
    private readonly Dictionary<int, List<MapPointInfo>> _mapPointsByTextId = new();
    private readonly Dictionary<int, List<BonfireInfo>> _bonfiresByTextId = new();
    private readonly Dictionary<string, HashSet<int>> _vanillaIdsByBaseFmg = new(StringComparer.OrdinalIgnoreCase);

    internal readonly record struct WeaponInfo(
        int Id, string RowName, byte Category, ushort WepType, float Weight,
        ushort AtkPhys, ushort AtkMag, ushort AtkFire, ushort AtkLit, ushort AtkHoly,
        byte ReqStr, byte ReqDex, byte ReqInt, byte ReqFai, byte ReqArc,
        int SwordArtId, int SpMsg0, int SpMsg1, int SpMsg2, ushort IconId);

    internal readonly record struct ProtectorInfo(
        int Id, string RowName, byte Category, float Weight, float ToughnessRate,
        float CutPhys, float CutMag, float CutFire, float CutLit, float CutHoly,
        int ResidentSp, ushort IconIdM);

    internal readonly record struct AccessoryInfo(int Id, string RowName, float Weight, int RefId, ushort IconId);
    internal readonly record struct GoodsInfo(int Id, string RowName, byte GoodsType, short MaxNum, byte Rarity, int RefId, ushort IconId);
    internal readonly record struct GemInfo(int Id, string RowName, int SwordArtId, int SpId0, int SpMsg0, int SpMsg1, ushort IconId);
    internal readonly record struct MagicInfo(int Id, string RowName, byte BehaviorType, short FpCost, short StamCost, byte Slots, byte ReqInt, byte ReqFai, byte ReqArc, short IconId, int RefId1);
    internal readonly record struct SwordArtInfo(int Id, string RowName, short FpL1, short FpL2, short FpR1, short FpR2);
    internal readonly record struct SpEffectInfo(int Id, string RowName, int IconId, float Endurance, float MaxHpRate, float PhysAtkRate, ushort StateInfo);
    internal readonly record struct NpcVariantInfo(int NpcId, string RowName, uint Hp, uint Runes, byte NpcType);
    internal readonly record struct ActionBtnInfo(int Id, float Radius);
    internal readonly record struct TutorialInfo(int Id, byte MenuType, ushort ImageId);
    internal readonly record struct MapPointInfo(int Id, byte AreaNo);
    internal readonly record struct BonfireInfo(int Id);

    private RegulationIndex(string sourcePath, string sourceLabel, bool hasVanillaComparison)
    {
        SourcePath = sourcePath;
        SourceLabel = sourceLabel;
        HasVanillaComparison = hasVanillaComparison;
    }

    public int NpcNameGroupCount => _npcByNameId.Count;

    private bool IsInVanilla(string baseFmgName, int tid)
    {
        return _vanillaIdsByBaseFmg.TryGetValue(baseFmgName, out var set) && set.Contains(tid);
    }

    public ParamHintResult? GetHint(string fmgName, int tid, Func<string, int, string?>? nameLookup = null)
    {
        string baseFmg = TextMetadata.SplitDlcSuffix(fmgName).BaseName;
        switch (baseFmg)
        {
            case "WeaponName.fmg":
            case "WeaponInfo.fmg":
            case "WeaponCaption.fmg":
                return FormatWeaponHint(tid, nameLookup);

            case "WeaponEffect.fmg":
                return FormatWeaponEffectHint(tid, nameLookup);

            case "ProtectorName.fmg":
            case "ProtectorInfo.fmg":
            case "ProtectorCaption.fmg":
                return FormatProtectorHint(tid);

            case "AccessoryName.fmg":
            case "AccessoryInfo.fmg":
            case "AccessoryCaption.fmg":
                return FormatAccessoryHint(tid);

            case "GoodsName.fmg":
            case "GoodsInfo.fmg":
            case "GoodsInfo2.fmg":
            case "GoodsCaption.fmg":
            case "GoodsDialog.fmg":
                return FormatGoodsHint(tid);

            case "GemName.fmg":
            case "GemInfo.fmg":
            case "GemCaption.fmg":
                return FormatGemHint(tid, nameLookup);

            case "GemEffect.fmg":
                return FormatGemEffectHint(tid, nameLookup);

            case "MagicName.fmg":
            case "MagicInfo.fmg":
            case "MagicCaption.fmg":
                return FormatMagicHint(tid);

            case "ArtsName.fmg":
            case "ArtsCaption.fmg":
                return FormatSwordArtHint(tid, nameLookup);

            case "NpcName.fmg":
                return FormatNpcHint(tid);

            case "ActionButtonText.fmg":
                if (_actionBtnsByTextId.TryGetValue(tid, out var abList) && abList.Count > 0)
                {
                    string ids = string.Join(", ", abList.Take(4).Select(x => $"#{x.Id}"));
                    string extra = abList.Count > 4 ? $" (+{abList.Count - 4})" : "";
                    return new ParamHintResult($"ActionButtonParam {ids}{extra} | Radius {abList[0].Radius:F1}m", null, null, null);
                }
                return null;

            case "TutorialTitle.fmg":
            case "TutorialBody.fmg":
                if (_tutorialsByTextId.TryGetValue(tid, out var tutList) && tutList.Count > 0)
                {
                    var t = tutList[0];
                    return new ParamHintResult($"TutorialParam #{t.Id} | MenuType {t.MenuType} | Image #{t.ImageId}", null, null, null);
                }
                return null;

            case "PlaceName.fmg":
                return FormatPlaceHint(tid);

            default:
                return null;
        }
    }

    public List<UnnamedParamCandidate> FindUnnamedParamEntries(
        Dictionary<string, MergedArchive> mergedArchives,
        OverridesDocument overrides,
        Func<string, int, string?>? nameLookup = null)
    {
        var results = new List<UnnamedParamCandidate>();
        mergedArchives.TryGetValue("item", out MergedArchive? itemArchive);

        bool HasTextInMergedOrOverrides(string baseFmgName, int tid)
        {
            string tidStr = tid.ToString(CultureInfo.InvariantCulture);
            foreach (string candFmg in new[]
            {
                baseFmgName,
                TextMetadata.ApplyDlcSuffix(baseFmgName, "_dlc01"),
                TextMetadata.ApplyDlcSuffix(baseFmgName, "_dlc02"),
            })
            {
                if (overrides.IsDeleted("item", candFmg, tidStr))
                    return true;
                if (overrides.Item.TryGetValue(candFmg, out var ovMap) && ovMap.TryGetValue(tidStr, out string? ovVal) && !string.IsNullOrWhiteSpace(ovVal))
                    return true;
                if (itemArchive is not null && itemArchive.Fmgs.TryGetValue(candFmg, out var fmgMap) && fmgMap.TryGetValue(tid, out string? txt))
                {
                    string trimmed = txt.Trim();
                    if (!string.IsNullOrEmpty(trimmed) && !trimmed.Equals("%null%", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        void ScanTable(string fmgName, IEnumerable<int> ids)
        {
            foreach (int tid in ids.OrderBy(x => x))
            {
                if (tid <= 0) continue;
                if (HasTextInMergedOrOverrides(fmgName, tid))
                    continue;
                var hint = GetHint(fmgName, tid, nameLookup);
                bool isModOnly = HasVanillaComparison && !IsInVanilla(fmgName, tid);
                results.Add(new UnnamedParamCandidate(
                    "item",
                    fmgName,
                    tid,
                    hint?.Summary ?? fmgName,
                    hint?.DevRowName ?? "",
                    isModOnly));
            }
        }

        ScanTable("WeaponName.fmg", _weapons.Keys.Where(id => id > 0 && id % 10000 == 0));
        ScanTable("ProtectorName.fmg", _protectors.Keys);
        ScanTable("AccessoryName.fmg", _accessories.Keys);
        ScanTable("GoodsName.fmg", _goods.Keys);
        ScanTable("GemName.fmg", _gems.Keys);
        ScanTable("ArtsName.fmg", _swordArts.Keys);
        ScanTable("NpcName.fmg", _npcByNameId.Keys);

        return results;
    }

    private ParamHintResult? FormatWeaponHint(int tid, Func<string, int, string?>? nameLookup)
    {
        if (!_weapons.TryGetValue(tid, out var w))
        {
            int baseId = (tid / 10000) * 10000;
            if (baseId == tid || !_weapons.TryGetValue(baseId, out w))
                return null;
        }

        string typeName = RegulationReader.GetWeaponTypeName(w.WepType);
        var parts = new List<string> { typeName, $"Wt {w.Weight:0.0}" };

        var reqs = new List<string>(5);
        if (w.ReqStr > 0) reqs.Add($"STR {w.ReqStr}");
        if (w.ReqDex > 0) reqs.Add($"DEX {w.ReqDex}");
        if (w.ReqInt > 0) reqs.Add($"INT {w.ReqInt}");
        if (w.ReqFai > 0) reqs.Add($"FAI {w.ReqFai}");
        if (w.ReqArc > 0) reqs.Add($"ARC {w.ReqArc}");
        if (reqs.Count > 0)
            parts.Add($"Req: {string.Join(" ", reqs)}");

        var atks = new List<string>(5);
        if (w.AtkPhys > 0) atks.Add($"Phys {w.AtkPhys}");
        if (w.AtkMag > 0) atks.Add($"Mag {w.AtkMag}");
        if (w.AtkFire > 0) atks.Add($"Fire {w.AtkFire}");
        if (w.AtkLit > 0) atks.Add($"Lit {w.AtkLit}");
        if (w.AtkHoly > 0) atks.Add($"Holy {w.AtkHoly}");
        if (atks.Count > 0)
            parts.Add($"Atk: {string.Join(" / ", atks)}");

        if (w.SwordArtId > 0)
        {
            string? artName = nameLookup?.Invoke("ArtsName.fmg", w.SwordArtId);
            parts.Add(string.IsNullOrWhiteSpace(artName) ? $"Skill #{w.SwordArtId}" : $"Skill: {artName} (#{w.SwordArtId})");
        }
        if (!string.IsNullOrWhiteSpace(w.RowName))
            parts.Add($"[{w.RowName}]");

        return new ParamHintResult(
            string.Join(" | ", parts),
            typeName,
            string.IsNullOrWhiteSpace(w.RowName) ? null : w.RowName,
            $"{typeName} {w.RowName}".Trim());
    }

    private ParamHintResult? FormatWeaponEffectHint(int tid, Func<string, int, string?>? nameLookup)
    {
        if (!_weaponsByWeaponEffectMsg.TryGetValue(tid, out var wepIds) || wepIds.Count == 0)
            return null;
        string list = FormatLinkedIds("WeaponName.fmg", wepIds, nameLookup, maxShow: 4);
        string? firstWep = nameLookup?.Invoke("WeaponName.fmg", wepIds[0]);
        return new ParamHintResult($"Weapon spEffectMsgId -> {list}", firstWep, null, firstWep);
    }

    private ParamHintResult? FormatProtectorHint(int tid)
    {
        if (!_protectors.TryGetValue(tid, out var p))
            return null;

        string slot = RegulationReader.GetProtectorCategoryName(p.Category);
        int poise = (int)Math.Round(p.ToughnessRate * 1000f);
        static double Neg(float rate) => Math.Round((1.0 - rate) * 100.0, 1);

        var parts = new List<string>
        {
            $"Armor ({slot})",
            $"Wt {p.Weight:0.0}",
            $"Poise {poise}",
            $"Neg: Phys {Neg(p.CutPhys):0.0}% Mag {Neg(p.CutMag):0.0}% Fire {Neg(p.CutFire):0.0}% Lit {Neg(p.CutLit):0.0}% Holy {Neg(p.CutHoly):0.0}%",
        };
        if (!string.IsNullOrWhiteSpace(p.RowName))
            parts.Add($"[{p.RowName}]");
        return new ParamHintResult(string.Join(" | ", parts), slot, string.IsNullOrWhiteSpace(p.RowName) ? null : p.RowName, $"{slot} {p.RowName}".Trim());
    }

    private ParamHintResult? FormatAccessoryHint(int tid)
    {
        if (!_accessories.TryGetValue(tid, out var a))
            return null;
        var parts = new List<string> { "Talisman", $"Wt {a.Weight:0.0}" };
        if (a.RefId > 0)
        {
            if (_spEffects.TryGetValue(a.RefId, out var sp))
                parts.Add($"SpEffect #{a.RefId} (Icon {sp.IconId}, Dur {sp.Endurance:0.#}s)");
            else
                parts.Add($"SpEffect #{a.RefId}");
        }
        if (!string.IsNullOrWhiteSpace(a.RowName))
            parts.Add($"[{a.RowName}]");
        return new ParamHintResult(string.Join(" | ", parts), "Talisman", string.IsNullOrWhiteSpace(a.RowName) ? null : a.RowName, a.RowName);
    }

    private ParamHintResult? FormatGoodsHint(int tid)
    {
        if (!_goods.TryGetValue(tid, out var g))
            return null;
        string kind = RegulationReader.GetGoodsTypeName(g.GoodsType);
        var parts = new List<string> { kind };
        if (_magics.TryGetValue(tid, out var m))
        {
            parts.Add($"FP {m.FpCost}");
            if (m.StamCost > 0) parts.Add($"Stam {m.StamCost}");
            if (m.Slots > 0) parts.Add($"Slots {m.Slots}");
            var reqs = new List<string>(3);
            if (m.ReqInt > 0) reqs.Add($"INT {m.ReqInt}");
            if (m.ReqFai > 0) reqs.Add($"FAI {m.ReqFai}");
            if (m.ReqArc > 0) reqs.Add($"ARC {m.ReqArc}");
            if (reqs.Count > 0)
                parts.Add($"Req: {string.Join(" ", reqs)}");
        }
        if (g.MaxNum > 0) parts.Add($"Max {g.MaxNum}");
        if (g.Rarity > 0) parts.Add($"Rarity {g.Rarity}");
        if (g.RefId > 0) parts.Add($"Ref SpEffect #{g.RefId}");
        if (!string.IsNullOrWhiteSpace(g.RowName)) parts.Add($"[{g.RowName}]");
        return new ParamHintResult(string.Join(" | ", parts), kind, string.IsNullOrWhiteSpace(g.RowName) ? null : g.RowName, $"{kind} {g.RowName}".Trim());
    }

    private ParamHintResult? FormatGemHint(int tid, Func<string, int, string?>? nameLookup)
    {
        if (!_gems.TryGetValue(tid, out var g))
            return null;
        var parts = new List<string> { "Ash of War" };
        if (g.SwordArtId > 0)
        {
            string? artName = nameLookup?.Invoke("ArtsName.fmg", g.SwordArtId);
            parts.Add(string.IsNullOrWhiteSpace(artName) ? $"Skill #{g.SwordArtId}" : $"Skill: {artName} (#{g.SwordArtId})");
        }
        if (g.SpId0 > 0) parts.Add($"SpEffect #{g.SpId0}");
        if (!string.IsNullOrWhiteSpace(g.RowName)) parts.Add($"[{g.RowName}]");
        return new ParamHintResult(string.Join(" | ", parts), "Ash of War", string.IsNullOrWhiteSpace(g.RowName) ? null : g.RowName, g.RowName);
    }

    private ParamHintResult? FormatGemEffectHint(int tid, Func<string, int, string?>? nameLookup)
    {
        if (!_gemsByGemEffectMsg.TryGetValue(tid, out var gemIds) || gemIds.Count == 0)
            return null;
        string list = FormatLinkedIds("GemName.fmg", gemIds, nameLookup, maxShow: 4);
        string? firstGem = nameLookup?.Invoke("GemName.fmg", gemIds[0]);
        return new ParamHintResult($"Gem spEffectMsgId -> {list}", firstGem, null, firstGem);
    }

    private ParamHintResult? FormatMagicHint(int tid)
    {
        if (!_magics.TryGetValue(tid, out var m))
            return null;
        string kind = m.BehaviorType switch
        {
            0 => "Sorcery",
            1 => "Incantation",
            2 => "Pyromancy",
            _ => $"Magic Type {m.BehaviorType}",
        };
        var parts = new List<string> { kind, $"FP {m.FpCost}", $"Stam {m.StamCost}", $"Slots {m.Slots}" };
        var reqs = new List<string>(3);
        if (m.ReqInt > 0) reqs.Add($"INT {m.ReqInt}");
        if (m.ReqFai > 0) reqs.Add($"FAI {m.ReqFai}");
        if (m.ReqArc > 0) reqs.Add($"ARC {m.ReqArc}");
        if (reqs.Count > 0)
            parts.Add($"Req: {string.Join(" ", reqs)}");
        if (!string.IsNullOrWhiteSpace(m.RowName))
            parts.Add($"[{m.RowName}]");
        return new ParamHintResult(string.Join(" | ", parts), kind, string.IsNullOrWhiteSpace(m.RowName) ? null : m.RowName, $"{kind} {m.RowName}".Trim());
    }

    private ParamHintResult? FormatSwordArtHint(int tid, Func<string, int, string?>? nameLookup)
    {
        bool hasArt = _swordArts.TryGetValue(tid, out var s);
        _weaponsByArtId.TryGetValue(tid, out var wepUsers);
        _gemsByArtId.TryGetValue(tid, out var gemUsers);
        if (!hasArt && wepUsers is null && gemUsers is null)
            return null;

        var parts = new List<string> { "Skill" };
        if (hasArt)
        {
            var fpParts = new List<string>(4);
            if (s.FpL1 > 0) fpParts.Add($"L1={s.FpL1}");
            if (s.FpL2 > 0) fpParts.Add($"L2={s.FpL2}");
            if (s.FpR1 > 0) fpParts.Add($"R1={s.FpR1}");
            if (s.FpR2 > 0) fpParts.Add($"R2={s.FpR2}");
            if (fpParts.Count > 0)
                parts.Add($"FP: {string.Join(", ", fpParts)}");
        }
        if (wepUsers is { Count: > 0 })
            parts.Add($"Weapons: {FormatLinkedIds("WeaponName.fmg", wepUsers, nameLookup, maxShow: 3)}");
        if (gemUsers is { Count: > 0 })
            parts.Add($"AoW: {FormatLinkedIds("GemName.fmg", gemUsers, nameLookup, maxShow: 3)}");
        if (hasArt && !string.IsNullOrWhiteSpace(s.RowName))
            parts.Add($"[{s.RowName}]");

        string? fallback = wepUsers is { Count: > 0 } ? nameLookup?.Invoke("WeaponName.fmg", wepUsers[0]) : null;
        return new ParamHintResult(string.Join(" | ", parts), fallback, hasArt && !string.IsNullOrWhiteSpace(s.RowName) ? s.RowName : null, hasArt ? s.RowName : null);
    }

    private ParamHintResult? FormatNpcHint(int tid)
    {
        if (!_npcByNameId.TryGetValue(tid, out var variants) || variants.Count == 0)
            return null;

        uint minHp = variants.Min(v => v.Hp);
        uint maxHp = variants.Max(v => v.Hp);
        uint maxRunes = variants.Max(v => v.Runes);
        string hpStr = minHp == maxHp ? $"HP {minHp:N0}" : $"HP {minHp:N0}–{maxHp:N0}";
        var parts = new List<string> { "NPC/Boss", hpStr };
        if (maxRunes > 0)
            parts.Add($"Runes {maxRunes:N0}");
        string paramIds = string.Join(", ", variants.Take(3).Select(v => $"#{v.NpcId}"));
        if (variants.Count > 3)
            paramIds += $" (+{variants.Count - 3})";
        parts.Add($"NpcParam {paramIds}");
        string? rowName = variants.Select(v => v.RowName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
        if (!string.IsNullOrWhiteSpace(rowName))
            parts.Add($"[{rowName}]");

        return new ParamHintResult(string.Join(" | ", parts), hpStr, rowName, rowName);
    }

    private ParamHintResult? FormatPlaceHint(int tid)
    {
        var parts = new List<string>();
        if (_bonfiresByTextId.TryGetValue(tid, out var bonfires) && bonfires.Count > 0)
        {
            string bIds = string.Join(", ", bonfires.Take(3).Select(b => $"#{b.Id}"));
            parts.Add($"Site of Grace (BonfireWarpParam {bIds})");
        }
        if (_mapPointsByTextId.TryGetValue(tid, out var maps) && maps.Count > 0)
        {
            string mIds = string.Join(", ", maps.Take(3).Select(m => $"#{m.Id}"));
            parts.Add($"MapPoint {mIds} (Area {maps[0].AreaNo})");
        }
        if (parts.Count == 0)
            return null;
        return new ParamHintResult(string.Join(" | ", parts), parts[0], null, null);
    }

    private static string FormatLinkedIds(string fmgName, List<int> ids, Func<string, int, string?>? nameLookup, int maxShow)
    {
        var items = new List<string>(Math.Min(ids.Count, maxShow));
        foreach (int id in ids.Take(maxShow))
        {
            string? nm = nameLookup?.Invoke(fmgName, id);
            items.Add(string.IsNullOrWhiteSpace(nm) ? $"#{id}" : $"{nm} (#{id})");
        }
        if (ids.Count > maxShow)
            items.Add($"+{ids.Count - maxShow} more");
        return string.Join(", ", items);
    }

    internal static RegulationIndex BuildFromRawParams(
        string sourcePath,
        string sourceLabel,
        Dictionary<string, byte[]> rawParams,
        Dictionary<string, byte[]>? vanillaRawParams)
    {
        bool hasVanillaComp = vanillaRawParams is not null && vanillaRawParams.Count > 0;
        var idx = new RegulationIndex(sourcePath, sourceLabel, hasVanillaComp);
        int totalRows = 0;

        if (rawParams.TryGetValue("EquipParamWeapon.param", out byte[]? wBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(wBlob))
            {
                totalRows++;
                int artId = ReadI32(r.Data, 408, -1);
                int sp0 = ReadI32(r.Data, 580, -1);
                int sp1 = ReadI32(r.Data, 584, -1);
                int sp2 = ReadI32(r.Data, 588, -1);
                var info = new WeaponInfo(
                    r.Id, r.RowName,
                    ReadU8(r.Data, 230), ReadU16(r.Data, 422), ReadF32(r.Data, 16),
                    ReadU16(r.Data, 200), ReadU16(r.Data, 202), ReadU16(r.Data, 204), ReadU16(r.Data, 206), ReadU16(r.Data, 396),
                    ReadU8(r.Data, 242), ReadU8(r.Data, 243), ReadU8(r.Data, 244), ReadU8(r.Data, 245), ReadU8(r.Data, 405),
                    artId, sp0, sp1, sp2, ReadU16(r.Data, 190));
                idx._weapons[r.Id] = info;

                if (r.Id % 10000 == 0)
                {
                    if (artId > 0) AddMulti(idx._weaponsByArtId, artId, r.Id);
                    if (sp0 > 0) AddMulti(idx._weaponsByWeaponEffectMsg, sp0, r.Id);
                    if (sp1 > 0) AddMulti(idx._weaponsByWeaponEffectMsg, sp1, r.Id);
                    if (sp2 > 0) AddMulti(idx._weaponsByWeaponEffectMsg, sp2, r.Id);
                }
            }
        }

        if (rawParams.TryGetValue("EquipParamProtector.param", out byte[]? pBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(pBlob))
            {
                totalRows++;
                idx._protectors[r.Id] = new ProtectorInfo(
                    r.Id, r.RowName, ReadU8(r.Data, 214), ReadF32(r.Data, 36), ReadF32(r.Data, 20),
                    ReadF32(r.Data, 228, 1f), ReadF32(r.Data, 244, 1f), ReadF32(r.Data, 248, 1f), ReadF32(r.Data, 252, 1f), ReadF32(r.Data, 284, 1f),
                    ReadI32(r.Data, 40, -1), ReadU16(r.Data, 166));
            }
        }

        if (rawParams.TryGetValue("EquipParamAccessory.param", out byte[]? aBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(aBlob))
            {
                totalRows++;
                idx._accessories[r.Id] = new AccessoryInfo(r.Id, r.RowName, ReadF32(r.Data, 12), ReadI32(r.Data, 4, -1), ReadU16(r.Data, 38));
            }
        }

        if (rawParams.TryGetValue("EquipParamGoods.param", out byte[]? gBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(gBlob))
            {
                totalRows++;
                idx._goods[r.Id] = new GoodsInfo(
                    r.Id, r.RowName, ReadU8(r.Data, 62), ReadI16(r.Data, 58), ReadU8(r.Data, 120),
                    ReadI32(r.Data, 4, -1), ReadU16(r.Data, 48));
            }
        }

        if (rawParams.TryGetValue("EquipParamGem.param", out byte[]? gemBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(gemBlob))
            {
                totalRows++;
                int artId = ReadI32(r.Data, 24, -1);
                int spMsg0 = ReadI32(r.Data, 64, -1);
                int spMsg1 = ReadI32(r.Data, 68, -1);
                idx._gems[r.Id] = new GemInfo(r.Id, r.RowName, artId, ReadI32(r.Data, 8, -1), spMsg0, spMsg1, ReadU16(r.Data, 4));
                if (artId > 0) AddMulti(idx._gemsByArtId, artId, r.Id);
                if (spMsg0 > 0) AddMulti(idx._gemsByGemEffectMsg, spMsg0, r.Id);
                if (spMsg1 > 0) AddMulti(idx._gemsByGemEffectMsg, spMsg1, r.Id);
            }
        }

        if (rawParams.TryGetValue("Magic.param", out byte[]? magBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(magBlob))
            {
                totalRows++;
                idx._magics[r.Id] = new MagicInfo(
                    r.Id, r.RowName, ReadU8(r.Data, 38), ReadI16(r.Data, 16), ReadI16(r.Data, 18),
                    ReadU8(r.Data, 33), ReadU8(r.Data, 34), ReadU8(r.Data, 35), ReadU8(r.Data, 14),
                    ReadI16(r.Data, 20), ReadI32(r.Data, 104, -1));
            }
        }

        if (rawParams.TryGetValue("SwordArtsParam.param", out byte[]? saBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(saBlob))
            {
                totalRows++;
                idx._swordArts[r.Id] = new SwordArtInfo(
                    r.Id, r.RowName, ReadI16(r.Data, 16), ReadI16(r.Data, 18), ReadI16(r.Data, 20), ReadI16(r.Data, 22));
            }
        }

        if (rawParams.TryGetValue("SpEffectParam.param", out byte[]? spBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(spBlob))
            {
                totalRows++;
                idx._spEffects[r.Id] = new SpEffectInfo(
                    r.Id, r.RowName, ReadI32(r.Data, 0, -1), ReadF32(r.Data, 8), ReadF32(r.Data, 16, 1f),
                    ReadF32(r.Data, 72, 1f), ReadU16(r.Data, 342));
            }
        }

        if (rawParams.TryGetValue("NpcParam.param", out byte[]? npcBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(npcBlob))
            {
                totalRows++;
                int nameId = ReadI32(r.Data, 12, -1);
                if (nameId > 0)
                {
                    AddMulti(idx._npcByNameId, nameId, new NpcVariantInfo(
                        r.Id, r.RowName, ReadU32(r.Data, 36), ReadU32(r.Data, 44), ReadU8(r.Data, 306)));
                }
            }
        }

        if (rawParams.TryGetValue("ActionButtonParam.param", out byte[]? abBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(abBlob))
            {
                totalRows++;
                int textId = ReadI32(r.Data, 52, -1);
                if (textId > 0)
                    AddMulti(idx._actionBtnsByTextId, textId, new ActionBtnInfo(r.Id, ReadF32(r.Data, 12)));
            }
        }

        if (rawParams.TryGetValue("TutorialParam.param", out byte[]? tutBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(tutBlob))
            {
                totalRows++;
                int textId = ReadI32(r.Data, 16, -1);
                if (textId > 0)
                    AddMulti(idx._tutorialsByTextId, textId, new TutorialInfo(r.Id, ReadU8(r.Data, 4), ReadU16(r.Data, 8)));
            }
        }

        if (rawParams.TryGetValue("WorldMapPointParam.param", out byte[]? mpBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(mpBlob))
            {
                totalRows++;
                byte areaNo = ReadU8(r.Data, 32);
                var mp = new MapPointInfo(r.Id, areaNo);
                foreach (int off in new[] { 48, 60, 72 })
                {
                    int tid = ReadI32(r.Data, off, -1);
                    if (tid > 0) AddMulti(idx._mapPointsByTextId, tid, mp);
                }
            }
        }

        if (rawParams.TryGetValue("BonfireWarpParam.param", out byte[]? bfBlob))
        {
            foreach (var r in RegulationReader.ParseParamRows(bfBlob))
            {
                totalRows++;
                var bf = new BonfireInfo(r.Id);
                foreach (int off in new[] { 48, 60 })
                {
                    int tid = ReadI32(r.Data, off, -1);
                    if (tid > 0) AddMulti(idx._bonfiresByTextId, tid, bf);
                }
            }
        }

        if (vanillaRawParams is not null)
        {
            void IndexVanilla(string paramName, string fmgName, int nameIdOffset = -1)
            {
                if (!vanillaRawParams.TryGetValue(paramName, out byte[]? vBlob))
                    return;
                if (!idx._vanillaIdsByBaseFmg.TryGetValue(fmgName, out var set))
                {
                    set = new HashSet<int>();
                    idx._vanillaIdsByBaseFmg[fmgName] = set;
                }
                foreach (var r in RegulationReader.ParseParamRows(vBlob, readRowNames: false))
                {
                    if (nameIdOffset >= 0)
                    {
                        int nid = ReadI32(r.Data, nameIdOffset, -1);
                        if (nid > 0) set.Add(nid);
                    }
                    else if (r.Id > 0)
                    {
                        set.Add(r.Id);
                    }
                }
            }

            IndexVanilla("EquipParamWeapon.param", "WeaponName.fmg");
            IndexVanilla("EquipParamProtector.param", "ProtectorName.fmg");
            IndexVanilla("EquipParamAccessory.param", "AccessoryName.fmg");
            IndexVanilla("EquipParamGoods.param", "GoodsName.fmg");
            IndexVanilla("EquipParamGem.param", "GemName.fmg");
            IndexVanilla("Magic.param", "MagicName.fmg");
            IndexVanilla("SwordArtsParam.param", "ArtsName.fmg");
            IndexVanilla("NpcParam.param", "NpcName.fmg", nameIdOffset: 12);
        }

        return new RegulationIndex(sourcePath, sourceLabel, idx, totalRows);
    }

    private RegulationIndex(string sourcePath, string sourceLabel, RegulationIndex built, int totalRows)
    {
        SourcePath = sourcePath;
        SourceLabel = sourceLabel;
        TotalIndexedRows = totalRows;
        HasVanillaComparison = built.HasVanillaComparison;
        _weapons = built._weapons;
        _protectors = built._protectors;
        _accessories = built._accessories;
        _goods = built._goods;
        _gems = built._gems;
        _magics = built._magics;
        _swordArts = built._swordArts;
        _spEffects = built._spEffects;
        _npcByNameId = built._npcByNameId;
        _weaponsByWeaponEffectMsg = built._weaponsByWeaponEffectMsg;
        _gemsByGemEffectMsg = built._gemsByGemEffectMsg;
        _weaponsByArtId = built._weaponsByArtId;
        _gemsByArtId = built._gemsByArtId;
        _actionBtnsByTextId = built._actionBtnsByTextId;
        _tutorialsByTextId = built._tutorialsByTextId;
        _mapPointsByTextId = built._mapPointsByTextId;
        _bonfiresByTextId = built._bonfiresByTextId;
        _vanillaIdsByBaseFmg = built._vanillaIdsByBaseFmg;
    }

    private static void AddMulti<T>(Dictionary<int, List<T>> map, int key, T val)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = new List<T>(1);
            map[key] = list;
        }
        list.Add(val);
    }

    private static byte ReadU8(ReadOnlySpan<byte> s, int off, byte def = 0)
        => (uint)off < (uint)s.Length ? s[off] : def;

    private static ushort ReadU16(ReadOnlySpan<byte> s, int off, ushort def = 0)
        => (uint)off + 2 <= (uint)s.Length ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(off, 2)) : def;

    private static short ReadI16(ReadOnlySpan<byte> s, int off, short def = 0)
        => (uint)off + 2 <= (uint)s.Length ? BinaryPrimitives.ReadInt16LittleEndian(s.Slice(off, 2)) : def;

    private static int ReadI32(ReadOnlySpan<byte> s, int off, int def = 0)
        => (uint)off + 4 <= (uint)s.Length ? BinaryPrimitives.ReadInt32LittleEndian(s.Slice(off, 4)) : def;

    private static uint ReadU32(ReadOnlySpan<byte> s, int off, uint def = 0)
        => (uint)off + 4 <= (uint)s.Length ? BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(off, 4)) : def;

    private static float ReadF32(ReadOnlySpan<byte> s, int off, float def = 0f)
        => (uint)off + 4 <= (uint)s.Length ? BinaryPrimitives.ReadSingleLittleEndian(s.Slice(off, 4)) : def;
}

public static class RegulationReader
{
    private static readonly byte[] AesKey = Convert.FromHexString("99BFFC366A6BC8C6F5827D093602D676C42892A01C207FB024D3AF4E493FEF99");

    private static readonly HashSet<string> TargetParamNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "EquipParamWeapon.param",
        "EquipParamProtector.param",
        "EquipParamAccessory.param",
        "EquipParamGoods.param",
        "EquipParamGem.param",
        "Magic.param",
        "SwordArtsParam.param",
        "NpcParam.param",
        "SpEffectParam.param",
        "ActionButtonParam.param",
        "TutorialParam.param",
        "WorldMapPointParam.param",
        "BonfireWarpParam.param",
    };

    private static readonly HashSet<string> PrimaryCompareParamNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "EquipParamWeapon.param",
        "EquipParamProtector.param",
        "EquipParamAccessory.param",
        "EquipParamGoods.param",
        "EquipParamGem.param",
        "Magic.param",
        "SwordArtsParam.param",
        "NpcParam.param",
    };

    internal readonly record struct ParamRow(int Id, string RowName, byte[] Data);

    public static (string FullPath, string SourceLabel)? FindRegulationPath(string? modOverlayDir, string? gameDir)
    {
        if (!string.IsNullOrWhiteSpace(modOverlayDir))
        {
            string[] dirs = modOverlayDir.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (int i = dirs.Length - 1; i >= 0; i--)
            {
                string root = dirs[i].TrimEnd('\\', '/');
                string cand = Path.Combine(root, "regulation.bin");
                if (File.Exists(cand))
                {
                    string modName = Path.GetFileName(root);
                    if (string.IsNullOrWhiteSpace(modName))
                        modName = "Mod";
                    return (cand, $"{modName}/regulation.bin");
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(gameDir))
        {
            string vCand = Path.Combine(gameDir, "regulation.bin");
            if (File.Exists(vCand))
                return (vCand, "Vanilla regulation.bin");
        }

        return null;
    }

    public static string? FindVanillaRegulationPath(string? gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir))
            return null;
        string p = Path.Combine(gameDir, "regulation.bin");
        return File.Exists(p) ? p : null;
    }

    public static RegulationIndex? TryLoad(string? modOverlayDir, string? gameDir, OodleNative? oodle)
    {
        try
        {
            var found = FindRegulationPath(modOverlayDir, gameDir);
            if (found is null)
                return null;

            var sw = Stopwatch.StartNew();
            byte[] decBytes = ReadAndDecryptRegulation(found.Value.FullPath);
            var rawParams = Bnd4Fmg.LoadRawEntries(decBytes, oodle, TargetParamNames);
            if (rawParams.Count == 0)
            {
                DiagnosticLogger.Warn("Regulation", $"No target .param files found inside {found.Value.FullPath}");
                return null;
            }

            Dictionary<string, byte[]>? vanillaParams = null;
            string? vanillaPath = FindVanillaRegulationPath(gameDir);
            if (vanillaPath is not null && !PathsEqual(vanillaPath, found.Value.FullPath))
            {
                try
                {
                    byte[] vDec = ReadAndDecryptRegulation(vanillaPath);
                    vanillaParams = Bnd4Fmg.LoadRawEntries(vDec, oodle, PrimaryCompareParamNames);
                }
                catch (Exception vex)
                {
                    DiagnosticLogger.Warn("Regulation", $"Vanilla regulation.bin comparison skipped: {vex.Message}");
                }
            }

            var index = RegulationIndex.BuildFromRawParams(found.Value.FullPath, found.Value.SourceLabel, rawParams, vanillaParams);
            DiagnosticLogger.Info(
                "Regulation",
                $"Loaded {found.Value.SourceLabel} in {sw.ElapsedMilliseconds}ms: params={rawParams.Count}, rows={index.TotalIndexedRows:N0}, vanillaDiff={index.HasVanillaComparison}");
            return index;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("Regulation", $"Failed to load regulation.bin (non-fatal): {ex.Message}");
            return null;
        }
    }

    private static bool PathsEqual(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static byte[] ReadAndDecryptRegulation(string path)
    {
        byte[] raw = File.ReadAllBytes(path);
        if (raw.Length < 32)
            throw new InvalidDataException($"regulation.bin too short ({raw.Length} bytes).");

        // Some mod tools ship decrypted regulation.bin (starts directly with DCX or BND4)
        if ((raw[0] == (byte)'D' && raw[1] == (byte)'C' && raw[2] == (byte)'X' && raw[3] == 0) ||
            (raw[0] == (byte)'B' && raw[1] == (byte)'N' && raw[2] == (byte)'D' && raw[3] == (byte)'4'))
        {
            return raw;
        }

        byte[] iv = raw.AsSpan(0, 16).ToArray();
        int ctLen = ((raw.Length - 16) / 16) * 16;
        if (ctLen < 16)
            throw new InvalidDataException("Encrypted regulation.bin payload too short.");

        using var aes = Aes.Create();
        aes.Key = AesKey;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.None;

        using var dec = aes.CreateDecryptor();
        byte[] plain = dec.TransformFinalBlock(raw, 16, ctLen);
        return plain;
    }

    internal static List<ParamRow> ParseParamRows(byte[] blob, bool readRowNames = true)
    {
        var rows = new List<ParamRow>();
        if (blob.Length < 0x40)
            return rows;

        uint strOff = BinaryPrimitives.ReadUInt32LittleEndian(blob.AsSpan(0x00, 4));
        ushort rowCnt = BinaryPrimitives.ReadUInt16LittleEndian(blob.AsSpan(0x0A, 2));
        byte fmt2d = blob[0x2D];
        byte fmt2e = blob[0x2E];
        ulong dataOff = BinaryPrimitives.ReadUInt64LittleEndian(blob.AsSpan(0x30, 8));

        if (rowCnt == 0 || (fmt2d & 0x80) == 0)
            return rows;
        if (dataOff < 0x40UL + (ulong)rowCnt * 24UL || strOff <= dataOff || strOff > (ulong)blob.Length)
            return rows;

        int stride = (int)((strOff - dataOff) / rowCnt);
        if (stride <= 0)
            return rows;

        bool unicodeNames = (fmt2e & 0x01) != 0;
        rows.Capacity = rowCnt;

        for (int i = 0; i < rowCnt; i++)
        {
            int metaOff = 0x40 + i * 24;
            long rid64 = BinaryPrimitives.ReadInt64LittleEndian(blob.AsSpan(metaOff, 8));
            ulong roff = BinaryPrimitives.ReadUInt64LittleEndian(blob.AsSpan(metaOff + 8, 8));
            ulong noff = BinaryPrimitives.ReadUInt64LittleEndian(blob.AsSpan(metaOff + 16, 8));

            if (rid64 < int.MinValue || rid64 > int.MaxValue)
                continue;
            if (roff > (ulong)blob.Length || (ulong)stride > (ulong)blob.Length - roff)
                continue;

            string rname = "";
            if (readRowNames && noff >= (ulong)strOff && noff < (ulong)blob.Length)
                rname = ReadParamRowName(blob, (int)noff, unicodeNames);

            byte[] rowData = blob.AsSpan((int)roff, stride).ToArray();
            rows.Add(new ParamRow((int)rid64, rname, rowData));
        }
        return rows;
    }

    private static string ReadParamRowName(byte[] blob, int offset, bool unicode)
    {
        if (offset < 0 || offset >= blob.Length)
            return "";

        int maxEnd = Math.Min(blob.Length, offset + 240);
        if (unicode)
        {
            int end = offset;
            while (end + 1 < maxEnd && (blob[end] != 0 || blob[end + 1] != 0))
                end += 2;
            if (end <= offset)
                return "";
            return Encoding.Unicode.GetString(blob, offset, end - offset).Trim();
        }
        else
        {
            int end = offset;
            while (end < maxEnd && blob[end] != 0)
                end++;
            if (end <= offset)
                return "";
            return Encoding.UTF8.GetString(blob, offset, end - offset).Trim();
        }
    }

    internal static string GetWeaponTypeName(ushort wepType) => wepType switch
    {
        0 => "Weapon",
        1 => "Dagger",
        3 => "Straight Sword",
        5 => "Greatsword",
        7 => "Colossal Sword",
        9 => "Curved Sword",
        11 => "Curved Greatsword",
        13 => "Katana",
        14 => "Twinblade",
        15 => "Thrusting Sword",
        16 => "Heavy Thrusting Sword",
        17 => "Axe",
        19 => "Greataxe",
        21 => "Hammer",
        23 => "Great Hammer",
        24 => "Flail",
        25 => "Spear",
        28 => "Heavy Spear",
        29 => "Halberd",
        31 => "Scythe",
        35 => "Fist",
        37 => "Claw",
        39 => "Whip",
        41 => "Colossal Weapon",
        50 => "Light Bow",
        51 => "Bow",
        53 => "Greatbow",
        55 => "Crossbow",
        56 => "Ballista",
        57 => "Glintstone Staff",
        61 => "Sacred Seal",
        65 => "Small Shield",
        67 => "Medium Shield",
        69 => "Greatshield",
        81 => "Arrow",
        83 => "Greatarrow",
        85 => "Bolt",
        86 => "Ballista Bolt",
        87 => "Torch",
        88 => "Hand-to-Hand",
        89 => "Perfume Bottle",
        90 => "Thrusting Shield",
        91 => "Throwing Blade",
        92 => "Reverse-hand Blade",
        93 => "Light Greatsword",
        94 => "Great Katana",
        95 => "Beast Claw",
        _ => $"Weapon Type {wepType}",
    };

    internal static string GetProtectorCategoryName(byte cat) => cat switch
    {
        0 => "Head",
        1 => "Chest",
        2 => "Arms",
        3 => "Legs",
        4 => "Hair",
        _ => $"Slot {cat}",
    };

    internal static string GetGoodsTypeName(byte goodsType) => goodsType switch
    {
        0 => "Consumable / Normal Item",
        1 => "Key Item",
        2 => "Crafting Material",
        3 => "Remembrance",
        5 => "Sorcery",
        7 => "Spirit Ashes (Lesser)",
        8 => "Spirit Ashes (Greater)",
        9 => "Flask of Wondrous Physick",
        10 => "Crystal Tear",
        11 => "Regenerative Material",
        12 => "Info Item",
        14 => "Upgrade Material",
        15 => "Great Rune",
        16 => "Incantation",
        17 => "Self Buff (Sorcery)",
        18 => "Self Buff (Incantation)",
        _ => $"Item Type {goodsType}",
    };
}
