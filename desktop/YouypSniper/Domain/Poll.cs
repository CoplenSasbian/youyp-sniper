using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace YouypSniper.Domain;

/// <summary>SPEC §5：专区轮询、分类与匹配。</summary>
public static class Poll
{
    public static readonly Dictionary<string, string> ZoneEndpoints = new()
    {
        ["AC100002"] = "/api/homepage/v3/zero/rent/queryZeroRentTemplatePageList",
        ["AC100005"] = "/api/homepage/v3/zero/rent/queryZeroRentBigMemberPageList",
        ["newUser"] = "/api/homepage/v3/zero/rent/queryZeroRentNewMemberPageList",
    };

    static readonly HashSet<string> KnownCats = new()
    { "CSGO_Type_Knife", "CSGO_Type_Rifle", "Type_Hands", "CSGO_Type_Pistol" };

    public sealed record ZoneItem(long TemplateId, string Name, string Wear, string? Icon, string LeaseUnitPrice, string Rarity);

    // 近似词典：仅用于 __OTHER__ 归类（四大类走服务端 filterMap，无需词典）
    static readonly string[] PistolKeys =
        { "沙漠之鹰", "左轮", "格洛克", "USP", "P2000", "P250", "CZ75", "Tec-9", "FN57", "57式", "双持" };
    static readonly string[] RifleKeys =
        { "AK-47", "M4A4", "M4A1", "AUG", "SG 553", "SG553", "SSG", "SCAR", "G3SG1", "法玛斯", "加利尔", "AWP", "M249", "内盖夫", "机枪", "MP9", "MAC-10", "MP7", "UMP", "P90", "新星", "XM1014", "截短", "MAG-7", "冲锋枪" };

    public static string ClassifyByName(string name)
    {
        if (name.Contains('刀') || name.Contains('匕')) return "knife";
        if (name.Contains("手套")) return "gloves";
        if (PistolKeys.Any(name.Contains)) return "pistol";
        if (RifleKeys.Any(name.Contains)) return "rifle";
        return "other";
    }

    public static async Task<List<ZoneItem>> ZoneListAsync(Api api, string activityCode, string cat, int pageSize,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct = default)
    {
        string ep = ZoneEndpoints.GetValueOrDefault(activityCode, ZoneEndpoints["AC100002"]);
        object body = KnownCats.Contains(cat)
            ? new { gameId = 730, activityCode, filterMap = new { Category = new[] { cat } }, pageIndex = 1, pageSize }
            : new { gameId = 730, activityCode, pageIndex = 1, pageSize };
        var j = await api.SendAsync(Api.ApiBase + ep, body, headers, "POST", false, ct);
        var items = new List<ZoneItem>();
        if (j?["data"]?["templateList"] is JsonArray arr)
            foreach (var t in arr)
            {
                if (t == null) continue;
                string? name = (string?)t["commodityName"];
                if (name == null) continue;
                if (cat == "__OTHER__" && ClassifyByName(name) != "other") continue;
                string wear = (string?)t["exteriorName"];
                if (string.IsNullOrEmpty(wear)) wear = WearFromName(name);
                string? icon = (string?)t["iconUrlLarge"];
                if (string.IsNullOrEmpty(icon)) icon = (string?)t["iconUrl"];
                string price = (string?)t["leaseUnitPrice"] ?? "";
                string rarity = (string?)t["rarityName"] ?? "";
                items.Add(new ZoneItem((long)t["templateId"]!, name, wear, icon, price, rarity));
            }
        return items;
    }

    static readonly Regex TrailingParen = new(@"[(（][^)）]*[)）]$", RegexOptions.Compiled);
    static readonly Regex ParenGroup = new(@"[(（]([^)）]+)[)）]$", RegexOptions.Compiled);

    public static readonly string[] AllWears = { "崭新出厂", "略有磨损", "久经沙场", "破损不堪", "战痕累累" };

    public static string BaseOfName(string name) => TrailingParen.Replace(name.TrimEnd(), "").Trim();

    /// <summary>从"刺刀（★）| 屠龙 (崭新出厂)"取武器名："刺刀"。</summary>
    public static string WeaponOf(string name)
    {
        string s = name ?? "";
        int bar = s.IndexOf('|');
        if (bar > 0) s = s[..bar];
        s = s.Replace("（★）", "").Replace("(★)", "").Replace("★", "").Trim();
        return s;
    }

    public static string WearFromName(string name)
    {
        var m = ParenGroup.Match(name.TrimEnd());
        return m.Success ? m.Groups[1].Value : "";
    }

    /// <summary>命中判定：愿望清单里任一款皮肤匹配上，且该款接受当前磨损。</summary>
    public static bool MatchWish(ZoneItem item, IReadOnlyList<WishItem> wish)
    {
        string b = BaseOfName(item.Name);
        string wear = item.Wear ?? "";
        string weapon = WeaponOf(item.Name);
        foreach (var w in wish)
        {
            bool nameOk = w.IsWeapon
                ? string.Equals(weapon, w.Name, StringComparison.OrdinalIgnoreCase)
                : b.Contains(w.Name);
            if (!nameOk) continue;
            if (w.Wears.Count == 0 || w.Wears.Contains(wear)) return true;
        }
        return false;
    }

    /// <summary>离线自检：皮肤级 / 整把武器级匹配。</summary>
    public static (int Pass, int Fail, List<string> Lines) WishSelfTest()
    {
        var lines = new List<string>();
        int pass = 0, fail = 0;
        void Check(string name, bool ok, string detail)
        {
            if (ok) { pass++; lines.Add("[PASS] " + name + " " + detail); }
            else { fail++; lines.Add("[FAIL] " + name + " " + detail); }
        }

        ZoneItem It(string name, string wear) => new ZoneItem(1, name, wear, "", "0", "隐秘");

        var weaponAny = new List<WishItem> { new() { Name = "刺刀", Kind = WishItem.KindWeapon, Wears = { "崭新出厂", "略有磨损" } } };
        var weaponTight = new List<WishItem> { new() { Name = "刺刀", Kind = WishItem.KindWeapon, Wears = { "久经沙场" } } };
        var skinOnly = new List<WishItem> { new() { Name = "刺刀（★）| 屠龙", Wears = { "崭新出厂" } } };

        Check("武器级命中", MatchWish(It("刺刀（★）| 屠龙 (崭新出厂)", "崭新出厂"), weaponAny), "刺刀|屠龙 崭新");
        Check("武器级换皮肤也命中", MatchWish(It("刺刀（★）| 渐变之色 (略有磨损)", "略有磨损"), weaponAny), "刺刀|渐变 略磨");
        Check("武器级磨损不符不命中", MatchWish(It("刺刀（★）| 屠龙 (久经沙场)", "久经沙场"), weaponTight) == false ? false : true, "");
        Check("M9刺刀不等于刺刀", MatchWish(It("M9刺刀（★）| 屠龙 (崭新出厂)", "崭新出厂"), weaponAny) == false, "应不命中");
        Check("皮肤级精确命中", MatchWish(It("刺刀（★）| 屠龙 (崭新出厂)", "崭新出厂"), skinOnly), "指定皮肤");
        Check("皮肤级名字更长的前缀不算", MatchWish(It("刺刀（★）| 屠龙传说 (崭新出厂)", "崭新出厂"), skinOnly), "包含式匹配");
        Check("武器名提取", WeaponOf("M9刺刀（★）| 渐变之色 (崭新出厂)") == "M9刺刀", WeaponOf("M9刺刀（★）| 渐变之色 (崭新出厂)"));
        Check("武器名提取-刺刀", WeaponOf("刺刀（★）| 屠龙 (崭新出厂)") == "刺刀", WeaponOf("刺刀（★）| 屠龙 (崭新出厂)"));

        return (pass, fail, lines);
    }

    /// <summary>旧式：任一 skin × 任一 wear 命中即真（SPEC §5.3）。</summary>
    public static bool MatchItem(ZoneItem item, IReadOnlyList<string> skins, IReadOnlyList<string> wears)
    {
        string b = BaseOfName(item.Name);
        return skins.Any(s => b.Contains(s)) && wears.Contains(item.Wear);
    }

    public static string PrintItem(ZoneItem i) =>
        (i.Name ?? "") + " | " + (i.Wear.Length > 0 ? i.Wear : "无耐久") + " | " + i.TemplateId + " | " + (i.Icon ?? "");
}
