using System.Text.Json;
using System.IO;

namespace YouypSniper.Domain;

public sealed class CredentialsCfg
{
    public string tokenFile { get; set; } = "reference/token_app.txt";
    public string sidFile { get; set; } = "reference/sid.txt";
}

public sealed class ActivityCfg
{
    public string @default { get; set; } = "AC100002";
}

public sealed class WishCfg
{
    public string name { get; set; } = "";
    public List<string> wears { get; set; } = new();
    /// <summary>skin | weapon（旧配置缺省视为 skin）。</summary>
    public string kind { get; set; } = "skin";
}

public sealed class MatchCfg
{
    // 旧格式（全局 skins × wears），仅为兼容旧 config.json
    public List<string> skins { get; set; } = new();
    public List<string> wears { get; set; } = new();
    // 新格式：每款皮肤单独指定可接受磨损
    public List<WishCfg> items { get; set; } = new();

    /// <summary>统一成愿望清单；旧格式自动升级。</summary>
    public List<WishItem> ToWishList()
    {
        var list = new List<WishItem>();
        foreach (var w in items)
        {
            if (string.IsNullOrWhiteSpace(w.name)) continue;
            list.Add(new WishItem
            {
                Name = w.name.Trim(),
                Wears = (w.wears ?? new List<string>()).Where(x => x.Length > 0).Distinct().ToList(),
                Kind = string.IsNullOrWhiteSpace(w.kind) ? WishItem.KindSkin : w.kind,
            });
        }
        if (list.Count == 0 && skins.Count > 0)
        {
            var wearSet = wears.Count > 0 ? wears : new List<string>(Poll.AllWears);
            foreach (var s in skins.Where(s => s.Trim().Length > 0))
                list.Add(new WishItem { Name = s.Trim(), Wears = new List<string>(wearSet) });
        }
        return list;
    }

    public void SetWishList(IEnumerable<WishItem> list)
    {
        items = list.Select(w => new WishCfg { name = w.Name, wears = w.Wears.ToList(), kind = w.Kind }).ToList();
        skins = items.Select(i => i.name).ToList();
        wears = items.SelectMany(i => i.wears).Distinct().ToList();
    }
}

public sealed class PollCfg
{
    public int intervalMs { get; set; } = 5000;
    public int pageSize { get; set; } = 20;
    public int burstIntervalMs { get; set; } = 2000;
}

public sealed class OrderCfg
{
    public int maxTryPerTemplate { get; set; } = 3;
}

public sealed class NotifyCfg
{
    public string barkUrl { get; set; } = "";
    public bool bell { get; set; } = true;
    public bool desktop { get; set; } = true;
}

/// <summary>新建任务时的默认参数（可在设置页改）。</summary>
public sealed class TaskDefaultsCfg
{
    public int intervalMs { get; set; } = 2500;
    public int maxOrders { get; set; } = 1;
    public int maxMinutes { get; set; } = 30;
    public bool dryRun { get; set; } = false;
}

public sealed class AppConfig
{
    public CredentialsCfg credentials { get; set; } = new();
    public ActivityCfg activity { get; set; } = new();
    public MatchCfg match { get; set; } = new();
    public List<string> categoryPriority { get; set; } = new() { "CSGO_Type_Knife", "CSGO_Type_Rifle", "Type_Hands", "CSGO_Type_Pistol", "__OTHER__" };
    public PollCfg poll { get; set; } = new();
    public OrderCfg order { get; set; } = new();
    public TaskDefaultsCfg taskDefaults { get; set; } = new();
    public NotifyCfg notify { get; set; } = new();

    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static AppConfig Load(string root)
    {
        string path = Path.Combine(root, "config.json");
        if (!File.Exists(path)) path = Path.Combine(root, "config.example.json");
        AppConfig? cfg = null;
        if (File.Exists(path))
        {
            try { cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), JsonOpts); }
            catch { }
        }
        cfg ??= new AppConfig();
        cfg.credentials ??= new();
        cfg.activity ??= new();
        cfg.match ??= new();
        cfg.match.items ??= new();
        cfg.match.skins ??= new();
        cfg.match.wears ??= new();
        cfg.poll ??= new();
        cfg.order ??= new();
        cfg.notify ??= new();
        cfg.categoryPriority ??= new List<string> { "CSGO_Type_Knife", "CSGO_Type_Rifle", "Type_Hands", "CSGO_Type_Pistol", "__OTHER__" };
        return cfg;
    }

    public void Save(string root)
    {
        string path = Path.Combine(root, "config.json");
        if (File.Exists(path))
        {
            try { File.Copy(path, path + ".bak", true); } catch { }
        }
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOpts));
    }

    public string TokenPath => Paths.Resolve(credentials.tokenFile);
    public string SidPath => Paths.Resolve(credentials.sidFile);
}
