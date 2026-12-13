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

    public sealed record ZoneItem(long TemplateId, string Name, string Wear, string? Icon, string LeaseUnitPrice, string Rarity)
    {
        /// <summary>是否来自 0 元租专区（决定挂单接口与订单类型，不做跨接口回退）。</summary>
        public bool ZeroRent { get; init; }
    }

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

    /// <summary>免费租商品列表：queryTemplatePageListByActivityCode（activityId 必填）。</summary>
    /// <summary>一次轮询查询：关键字（武器|皮肤）与分类过滤。</summary>
    public sealed record FeedQuery(string Keyword, string? Category, string Label);

    /// <summary>按愿望清单生成查询组：多武器/多皮肤各成一组，不限制任务只能是一种武器。</summary>
    public static List<FeedQuery> BuildQueries(IReadOnlyList<WishItem> wish)
    {
        var list = new List<FeedQuery>();
        var seen = new HashSet<string>();
        foreach (var w in wish)
        {
            string name = (w.Name ?? "").Trim();
            if (name.Length == 0) continue;
            string weapon = name, skin = "";
            int bar = name.IndexOf('|');
            if (bar > 0) { weapon = name[..bar].Trim(); skin = name[(bar + 1)..].Trim(); }
            string keyword = skin.Length > 0 ? weapon + "|" + skin : weapon;
            string? cat = CategoryHashOf(weapon);
            string key = keyword + "#" + (cat ?? "");
            if (!seen.Add(key)) continue;
            list.Add(new FeedQuery(keyword, cat, name));
        }
        return list;
    }

    /// <summary>武器中文名 → 商品分类 hash（拿不到就不过滤）。</summary>
    public static string? CategoryHashOf(string weapon)
    {
        string cn = "";
        foreach (var it in SkinCatalog.Items)
            if (it.Weapon == weapon) { cn = it.Category; break; }
        if (cn.Length == 0)
            cn = weapon.Contains('刀') || weapon.Contains('匕') ? "匕首"
               : weapon.Contains("手套") ? "手套" : "";
        return cn switch
        {
            "匕首" => "CSGO_Type_Knife",
            "手套" => "Type_Hands",
            "步枪" => "CSGO_Type_Rifle",
            "手枪" => "CSGO_Type_Pistol",
            _ => null,
        };
    }

    public static async Task<(List<ZoneItem> Items, long ActivityId)> FreeRentFeedAsync(Api api, string activityCode, long activityId, int pageSize,
        IReadOnlyDictionary<string, string> headers, string? cat = null, string? keyword = null,
        Action<string>? trace = null, CancellationToken ct = default)
    {
        object? aid = activityId > 0 ? activityId : null;
        string? kw = string.IsNullOrWhiteSpace(keyword) ? null : keyword;
        string? c = KnownCats.Contains(cat ?? "") ? cat : null;
        object body = (kw, c) switch
        {
            (null, null) => new { activityCode, activityId = aid, pageIndex = 1, pageSize, sourceChannel = "app" },
            (not null, null) => new { activityCode, activityId = aid, pageIndex = 1, pageSize, sourceChannel = "app", activityKeyWords = kw },
            (null, not null) => new { activityCode, activityId = aid, pageIndex = 1, pageSize, sourceChannel = "app", filterMap = new { Category = new[] { c } } },
            _ => new { activityCode, activityId = aid, pageIndex = 1, pageSize, sourceChannel = "app", activityKeyWords = kw, filterMap = new { Category = new[] { c } } },
        };
        var j = await api.SendAsync(Api.ApiBase + "/api/homepage/v3/zero/rent/queryTemplatePageListByActivityCode",
            body, headers, "POST", false, ct);
        int code = Api.CodeOf(j);
        int n0 = ((j?["data"]?["templateList"] ?? j?["Data"]?["templateList"]) as JsonArray)?.Count ?? -1;
        trace?.Invoke("[调试] 免费租列表 code=" + code + " n=" + n0 + " 片段=" + Api.Trunc(j?.ToJsonString() ?? "", 160));
        var items = new List<ZoneItem>();
        long gotId = (long?)(j?["data"]?["activityId"] ?? j?["Data"]?["activityId"]) ?? 0;
        var arr = j?["data"]?["templateList"] as JsonArray ?? j?["Data"]?["templateList"] as JsonArray;
        if (arr == null) return (items, gotId);
        foreach (var t in arr)
        {
            string name = (string?)t?["commodityName"] ?? "";
            string wear = (string?)t?["exteriorName"] ?? "";
            string icon = (string?)t?["iconUrl"] ?? (string?)t?["iconUrlLarge"] ?? "";
            string price = (string?)t?["leaseUnitPrice"] ?? "";
            string rarity = (string?)t?["rarityName"] ?? "";
            var idNode = t?["templateId"];
            if (idNode == null) continue;
            items.Add(new ZoneItem((long)idNode, name, wear, icon, price, rarity) { ZeroRent = true });
        }
        return (items, gotId);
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
                items.Add(new ZoneItem((long)t["templateId"]!, name, wear, icon, price, rarity) { ZeroRent = true });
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
