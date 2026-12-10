using System;
using System.Collections.Generic;
using System.Linq;

using ZoneItem = YouypSniper.Domain.Poll.ZoneItem;

namespace YouypSniper.Domain;

/// <summary>多维护品筛选（对齐官网 /market 的筛选维度）：武器 / 磨损 / 品质 / ★ / StatTrak / 关键词 / 排序。
/// 纯逻辑，不依赖 UI，可用 --filterselftest 验证。</summary>
public sealed class SkinFilter
{
    public static readonly string[] AllWears = { "崭新出厂", "略有磨损", "久经沙场", "破损不堪", "战痕累累" };
    public static readonly string[] AllRarities = { "违禁", "隐秘", "保密", "受限", "军规级", "工业级", "消费级" };

    public string Keyword { get; set; } = "";
    public HashSet<string> Weapons { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Wears { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Rarities { get; } = new(StringComparer.Ordinal);
    public bool StarOnly { get; set; }
    public bool StatTrakOnly { get; set; }
    public bool ExcludeStatTrak { get; set; }
    public string Sort { get; set; } = "默认";

    /// <summary>名称 → 武器族，如 "M4A1消音版 | 印花集 (久经沙场)" → "M4A1消音版"；"熊刀（★） | ..." → "熊刀"。</summary>
    public static string WeaponOf(string name)
    {
        string s = name ?? "";
        int bar = s.IndexOf('|');
        if (bar > 0) s = s[..bar];
        s = s.Replace("（★）", "").Replace("(★)", "").Replace("★", "");
        s = s.Replace("StatTrak™", "").Replace("StatTrak", "");
        return s.Trim();
    }

    public static bool IsStatTrak(ZoneItem i) =>
        (i.Name ?? "").Contains("StatTrak", StringComparison.OrdinalIgnoreCase);

    public static int RarityRank(string rarity)
    {
        int idx = Array.IndexOf(AllRarities, rarity ?? "");
        return idx < 0 ? AllRarities.Length : idx;
    }

    static double PriceOf(ZoneItem i) =>
        double.TryParse(i.LeaseUnitPrice, out var v) ? v : 0;

    public bool Matches(ZoneItem item)
    {
        string name = item.Name ?? "";
        if (Keyword.Length > 0 && name.IndexOf(Keyword, StringComparison.OrdinalIgnoreCase) < 0) return false;
        if (Weapons.Count > 0 && !Weapons.Contains(WeaponOf(name))) return false;
        if (Wears.Count > 0 && !Wears.Contains(item.Wear ?? "")) return false;
        if (Rarities.Count > 0 && !Rarities.Contains(item.Rarity ?? "")) return false;
        if (StarOnly && !name.Contains('★')) return false;
        bool st = IsStatTrak(item);
        if (StatTrakOnly && !st) return false;
        if (ExcludeStatTrak && st) return false;
        return true;
    }

    public IEnumerable<T> Apply<T>(IEnumerable<T> items, Func<T, ZoneItem> sel)
    {
        var q = items.Where(x => Matches(sel(x)));
        return Sort switch
        {
            "名称" => q.OrderBy(x => sel(x).Name, StringComparer.CurrentCulture),
            "稀有度" => q.OrderBy(x => RarityRank(sel(x).Rarity)).ThenBy(x => sel(x).Name, StringComparer.CurrentCulture),
            "价格↑" => q.OrderBy(x => PriceOf(sel(x))).ThenBy(x => sel(x).Name, StringComparer.CurrentCulture),
            "价格↓" => q.OrderByDescending(x => PriceOf(sel(x))).ThenBy(x => sel(x).Name, StringComparer.CurrentCulture),
            _ => q,
        };
    }

    public void Reset()
    {
        Keyword = "";
        Weapons.Clear();
        Wears.Clear();
        Rarities.Clear();
        StarOnly = false;
        StatTrakOnly = false;
        ExcludeStatTrak = false;
        Sort = "默认";
    }

    /// <summary>离线自检：用合成数据验证各维度组合。</summary>
    public static (int Pass, int Fail, List<string> Lines) SelfTest()
    {
        var data = new List<ZoneItem>
        {
            Z(1, "AK-47 | 抽象派 1337 (略有磨损)", "略有磨损", "保密"),
            Z(2, "AK-47 | 二西莫夫 (久经沙场)", "久经沙场", "保密"),
            Z(3, "AK-47 | 红线 (略有磨损)", "略有磨损", "军规级"),
            Z(4, "M4A1消音版 | 印花集 (久经沙场)", "久经沙场", "保密"),
            Z(5, "M4A4 | 咆哮 (崭新出厂)", "崭新出厂", "违禁"),
            Z(6, "熊刀（★） | 森林 DDPAT (略有磨损)", "略有磨损", "隐秘"),
            Z(7, "专业手套（★） | 黑皮书 (略有磨损)", "略有磨损", "隐秘"),
            Z(8, "StatTrak™ AK-47 | 表面淬火 (崭新出厂)", "崭新出厂", "保密"),
            Z(9, "沙漠之鹰 | 印花集 (久经沙场)", "久经沙场", "受限"),
            Z(10, "StatTrak™ M4A4 | 咆哮 (略有磨损)", "略有磨损", "违禁"),
        };
        int pass = 0, fail = 0;
        var lines = new List<string>();
        void Check(string name, int expect, int actual)
        {
            bool ok = expect == actual;
            if (ok) pass++; else fail++;
            lines.Add((ok ? "[PASS] " : "[FAIL] ") + name + " 期望=" + expect + " 实际=" + actual);
        }
        int Count(Action<SkinFilter> cfg)
        {
            var f = new SkinFilter();
            cfg(f);
            return f.Apply(data, x => x).Count();
        }

        Check("无筛选", 10, Count(_ => { }));
        Check("关键词 AK", 5, Count(f => f.Keyword = "AK"));
        Check("武器 AK-47（含 StatTrak 同名族）", 4, Count(f => f.Weapons.Add("AK-47")));
        Check("武器 M4A4", 2, Count(f => f.Weapons.Add("M4A4")));
        Check("磨损 略有磨损", 5, Count(f => f.Wears.Add("略有磨损")));
        Check("磨损 两档（或）", 8, Count(f => { f.Wears.Add("略有磨损"); f.Wears.Add("久经沙场"); }));
        Check("品质 保密", 4, Count(f => f.Rarities.Add("保密")));
        Check("★ 刀/手套", 2, Count(f => f.StarOnly = true));
        Check("StatTrak", 2, Count(f => f.StatTrakOnly = true));
        Check("排除 StatTrak", 8, Count(f => f.ExcludeStatTrak = true));
        Check("组合：AK-47 + 久经沙场", 1, Count(f => { f.Weapons.Add("AK-47"); f.Wears.Add("久经沙场"); }));
        Check("组合：★ + 隐秘", 2, Count(f => { f.StarOnly = true; f.Rarities.Add("隐秘"); }));

        var sorted = new SkinFilter { Sort = "稀有度" }.Apply(data, x => x).ToList();
        Check("排序：稀有度首位=违禁", 1, sorted.First().Rarity == "违禁" ? 1 : 0);
        var byName = new SkinFilter { Sort = "名称" }.Apply(data, x => x).ToList();
        bool nameSorted = byName.Select(x => x.Name).SequenceEqual(byName.Select(x => x.Name).OrderBy(x => x, StringComparer.CurrentCulture));
        Check("排序：名称有序", 1, nameSorted ? 1 : 0);
        Check("WeaponOf 去 ★", 1, WeaponOf("熊刀（★） | 森林 DDPAT (略有磨损)") == "熊刀" ? 1 : 0);
        Check("WeaponOf 去 StatTrak", 1, WeaponOf("StatTrak™ AK-47 | 表面淬火 (崭新出厂)") == "AK-47" ? 1 : 0);

        return (pass, fail, lines);
    }

    static ZoneItem Z(long id, string name, string wear, string rarity) =>
        new(id, name, wear, null, "0", rarity);
}
