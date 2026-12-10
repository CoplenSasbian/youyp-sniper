using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace YouypSniper.Domain;

public sealed record CatalogItem(string Name, string Weapon, string Category, string Rarity, string ImageUrl);

/// <summary>全量饰品目录（CS2 所有皮肤，与"现在能不能租"无关）。
/// 数据来自 ByMykel/CSGO-API 中文数据集，已精简落盘为 data/catalog.json。</summary>
public static class SkinCatalog
{
    public static readonly string[] Categories = { "步枪", "手枪", "微型冲锋枪", "重型武器", "匕首", "手套", "装备" };

    sealed class Dto
    {
        [JsonPropertyName("n")] public string? n { get; set; }
        [JsonPropertyName("w")] public string? w { get; set; }
        [JsonPropertyName("c")] public string? c { get; set; }
        [JsonPropertyName("r")] public string? r { get; set; }
        [JsonPropertyName("i")] public string? i { get; set; }
    }

    static List<CatalogItem>? _items;
    public static string LoadedFrom { get; private set; } = "";
    public static string? Error { get; private set; }

    public static IReadOnlyList<CatalogItem> Items => _items ?? (IReadOnlyList<CatalogItem>)Array.Empty<CatalogItem>();

    public static bool EnsureLoaded(string root, string? explicitPath = null)
    {
        if (_items != null) return true;
        foreach (var p in new[]
                 {
                     explicitPath,
                     Path.Combine(root, "data", "catalog.json"),
                     Path.Combine(AppContext.BaseDirectory, "data", "catalog.json"),
                 })
        {
            if (string.IsNullOrWhiteSpace(p) || !File.Exists(p)) continue;
            try
            {
                var dtos = JsonSerializer.Deserialize<List<Dto>>(File.ReadAllText(p));
                if (dtos == null) continue;
                _items = dtos.Where(d => !string.IsNullOrWhiteSpace(d.n))
                    .Select(d => new CatalogItem(d.n!, d.w ?? "", d.c ?? "", d.r ?? "", d.i ?? ""))
                    .ToList();
                LoadedFrom = p;
                return true;
            }
            catch (Exception ex) { Error = ex.Message; }
        }
        Error ??= "未找到 data/catalog.json";
        return false;
    }

    static Dictionary<string, CatalogItem>? _byName;

    /// <summary>按皮肤全名查目录条目（可取图片）。</summary>
    public static CatalogItem? Find(string name)
    {
        if (_items == null) return null;
        _byName ??= _items.GroupBy(i => i.Name).ToDictionary(g => g.Key, g => g.First());
        return _byName.GetValueOrDefault(name);
    }

    public static IReadOnlyList<string> AllWeapons =>
        (_items ?? new List<CatalogItem>()).Select(i => i.Weapon).Where(w => w.Length > 0).Distinct().ToList();

    public static List<string> WeaponsOf(IEnumerable<CatalogItem> items) =>
        items.Select(i => i.Weapon).Where(w => w.Length > 0)
            .GroupBy(w => w).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCulture)
            .Select(g => g.Key).ToList();

    public static IEnumerable<CatalogItem> Filter(string keyword, ISet<string> categories, ISet<string> weapons, ISet<string> rarities)
    {
        foreach (var it in Items)
        {
            if (keyword.Length > 0 && it.Name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (categories.Count > 0 && !categories.Contains(it.Category)) continue;
            if (weapons.Count > 0 && !weapons.Contains(it.Weapon)) continue;
            if (rarities.Count > 0 && !rarities.Contains(it.Rarity)) continue;
            yield return it;
        }
    }
}

/// <summary>愿望清单条目：某款皮肤（或整把武器任一款皮肤）+ 可接受的磨损集合。</summary>
public sealed class WishItem
{
    public const string KindSkin = "skin";
    public const string KindWeapon = "weapon";

    public string Name { get; set; } = "";
    public List<string> Wears { get; set; } = new();
    /// <summary>skin = 指定皮肤；weapon = 该武器下任意皮肤（如"刺刀"有就行）。</summary>
    public string Kind { get; set; } = KindSkin;

    public bool IsWeapon => Kind == KindWeapon;
    public string KindText => IsWeapon ? "整把武器" : "指定皮肤";
    public string Display => (IsWeapon ? Name + "（任意皮肤）" : Name)
        + (Wears.Count == 0 ? "" : " · " + string.Join("/", Wears));
}
