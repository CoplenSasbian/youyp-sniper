using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using YouypSniper.Domain;
using ZoneItem = YouypSniper.Domain.Poll.ZoneItem;

namespace YouypSniper.Ui;

public sealed class FacetChip : ObservableObject
{
    public string Name { get; init; } = "";
    private bool _isChecked = true;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }
}

public sealed class WearPick : ObservableObject
{
    public string Name { get; init; } = "";
    private bool _isChecked = true;
    public bool IsChecked { get => _isChecked; set => Set(ref _isChecked, value); }
}

public sealed class PickedRowVm : ObservableObject
{
    public PickedRowVm(string name, PickCard? card, bool isWeapon, System.Windows.Media.ImageSource? icon = null)
    {
        Name = name;
        Card = card;
        IsWeapon = isWeapon;
        _icon = icon;
        foreach (var w in Poll.AllWears) Wears.Add(new WearPick { Name = w });
    }

    public PickCard? Card { get; }
    public string Name { get; }
    public bool IsWeapon { get; }
    public string KindText => IsWeapon ? "整把武器 · 任意皮肤" : "";
    public System.Windows.Visibility KindVisibility =>
        IsWeapon ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    public System.Windows.Media.Brush KindStrip =>
        IsWeapon ? AccentStrip() : System.Windows.Media.Brushes.Transparent;

    static System.Windows.Media.Brush AccentStrip()
    {
        try { return (System.Windows.Media.Brush)Application.Current.FindResource("AccentFillColorDefaultBrush"); }
        catch { return System.Windows.Media.Brushes.CornflowerBlue; }
    }
    public System.Collections.ObjectModel.ObservableCollection<WearPick> Wears { get; } = new();

    private System.Windows.Media.ImageSource? _icon;
    public System.Windows.Media.ImageSource? Icon
    {
        get => _icon;
        set => Set(ref _icon, value);
    }

    public List<string> CheckedWears => Wears.Where(w => w.IsChecked).Select(w => w.Name).ToList();
}

public sealed class PickCard : ObservableObject
{
    public string Name { get; init; } = "";
    public string BaseName { get; init; } = "";
    public string Category { get; init; } = "";
    public string Weapon { get; init; } = "";
    public string Rarity { get; init; } = "";
    public string Wear { get; init; } = "";
    public string PriceText { get; init; } = "";
    public string SubText { get; init; } = "";
    public string? IconUrl { get; init; }
    public Brush PriceBrush { get; init; } = Brushes.Gray;
    public Brush WearBrush { get; init; } = Brushes.Gray;
    public Visibility WearVisibility { get; init; } = Visibility.Collapsed;
    public Visibility StarVisibility { get; init; } = Visibility.Collapsed;

    private ImageSource? _icon;
    public ImageSource? Icon { get => _icon; set => Set(ref _icon, value); }

    private bool _selected;
    public bool IsAnySkin { get; init; }
    public string ImageBadgeText { get; init; } = "";
    public System.Windows.Visibility ImageBadgeVisibility =>
        ImageBadgeText.Length > 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    public bool IconLoaded { get; set; }
    public bool IsSelected { get => _selected; set => Set(ref _selected, value); }
}

public partial class SkinPickerWindow
{
    private readonly Api _api;
    private readonly IReadOnlyDictionary<string, string> _headers;
    private readonly string _activity;
    private readonly HashSet<string> _existing;
    private readonly List<PickCard> _all = new();
    private List<PickCard> _view = new();
    private ObservableCollection<PickCard> _bound = new();
    private readonly System.Windows.Threading.DispatcherTimer _searchTimer;
    private int _iconGen;
    private readonly ObservableCollection<FacetChip> _catChips = new();
    private readonly ObservableCollection<FacetChip> _weaponChips = new();
    private readonly ObservableCollection<FacetChip> _rarityChips = new();
    private readonly ObservableCollection<FacetChip> _wearChips = new();
    private readonly List<ZoneItem>? _preset;
    private readonly System.Collections.ObjectModel.ObservableCollection<PickedRowVm> _picked = new();
    private readonly Dictionary<PickCard, PickedRowVm> _rowOf = new();
    private PickCard? _anyCard;
    private string? _anyCardWeapon;
    private string _keyword = "";
    private bool _loading;
    private bool _ready;

    public List<WishItem> Picked { get; } = new();

    private static readonly HttpClient IconHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
    const int PageSize = 40;
    const int MaxCards = 240;
    private int _shown = PageSize;
    private List<PickCard> _matched = new();

    private bool IsLive => SourceBox != null && SourceBox.SelectedIndex == 1;

    public SkinPickerWindow(Api api, IReadOnlyDictionary<string, string> headers, string activity,
        HashSet<string> existing, List<ZoneItem>? preset = null, string? initialKeyword = null)
    {
        InitializeComponent();
        WindowTheme.Apply(this);
        _api = api;
        _headers = headers;
        _activity = activity;
        _existing = existing;
        _preset = preset;
        Cards.ItemsSource = _view;
        PickedList.ItemsSource = _picked;
        _searchTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
        _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); Refilter(); };
        CatChips.ItemsSource = _catChips;
        WeaponChips.ItemsSource = _weaponChips;
        RarityChips.ItemsSource = _rarityChips;

        foreach (var w in Poll.AllWears) _wearChips.Add(new FacetChip { Name = w });
        _ready = true;
        if (!string.IsNullOrWhiteSpace(initialKeyword))
        {
            SearchBox.Text = initialKeyword;
            _keyword = initialKeyword.Trim();
        }
        Loaded += async (_, _) =>
        {
            await LoadAsync();
            var typeArg = Environment.GetCommandLineArgs()
                .SkipWhile(a => a != "--picker-type").Skip(1).FirstOrDefault();
            if (!string.IsNullOrEmpty(typeArg)) _ = SimulateTypingAsync(typeArg);
            if (Environment.GetCommandLineArgs().Contains("--picker-scroll")) _ = SimulateScrollAsync();
        };
    }

    private async Task SimulateTypingAsync(string text)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await Dispatcher.InvokeAsync(() => SearchBox.Text = "");
        foreach (var ch in text)
        {
            await Dispatcher.InvokeAsync(() => SearchBox.Text += ch);
            await Task.Delay(45);
        }
        await Task.Delay(700);
        MeLog("type-sim '" + text + "' total=" + sw.ElapsedMilliseconds + "ms");
    }

    private async Task SimulateScrollAsync()
    {
        for (int i = 0; i < 4; i++)
        {
            await Task.Delay(500);
            await Dispatcher.InvokeAsync(() => CardsScroll.ScrollToEnd());
        }
        await Task.Delay(400);
        MeLog("scroll-sim shown=" + _shown + "/" + _matched.Count);
    }

    private async Task LoadAsync()
    {
        if (_loading) return;
        _loading = true;
        _all.Clear();
        _view.Clear();
        _catChips.Clear();
        _weaponChips.Clear();
        _rarityChips.Clear();

        if (IsLive) await LoadLiveAsync();
        else LoadCatalog();

        BuildChips();
        Refilter();
        _loading = false;
        if (Environment.GetCommandLineArgs().Contains("--picker-sel"))
            foreach (var c in _view.Take(2)) ToggleCard(c);
    }

    // ---------- 全量目录（与是否在租无关） ----------
    private void LoadCatalog()
    {
        if (!SkinCatalog.EnsureLoaded(Paths.Root))
        {
            LoadStatus.Text = "目录加载失败: " + SkinCatalog.Error;
            return;
        }
        foreach (var it in SkinCatalog.Items)
        {
            _all.Add(new PickCard
            {
                Name = it.Name,
                BaseName = it.Name,
                Category = it.Category,
                Weapon = it.Weapon,
                Rarity = it.Rarity,
                PriceText = it.Rarity,
                SubText = it.Weapon,
                PriceBrush = RarityBrush(it.Rarity),
                IconUrl = it.ImageUrl.Length > 0 ? it.ImageUrl : null,
                StarVisibility = it.Name.Contains('★') ? Visibility.Visible : Visibility.Collapsed,
                Icon = CardVisuals.Placeholder(it.Name),
            });
        }
        LoadStatus.Text = "目录 " + _all.Count + " 款（CS2 全量皮肤，与是否在租无关）";
    }

    // ---------- 现在可租（实时快照） ----------
    private async Task LoadLiveAsync()
    {
        CatBox.Visibility = Visibility.Visible;
        if (_preset != null)
        {
            foreach (var it in _preset) AddLiveCard(it, placeholder: true);
            LoadStatus.Text = "演示数据 " + _preset.Count + " 条（离线）";
            return;
        }
        var label = (CatBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "全部";
        string[] cats = label switch
        {
            "匕首" => new[] { "CSGO_Type_Knife" },
            "步枪" => new[] { "CSGO_Type_Rifle" },
            "手套" => new[] { "Type_Hands" },
            "手枪" => new[] { "CSGO_Type_Pistol" },
            "其他" => new[] { "__OTHER__" },
            _ => new[] { "CSGO_Type_Knife", "CSGO_Type_Rifle", "Type_Hands", "CSGO_Type_Pistol", "__OTHER__" },
        };
        string? err = null;
        foreach (var cat in cats)
        {
            try
            {
                var items = await Poll.ZoneListAsync(_api, _activity, cat, 30, _headers);
                foreach (var it in items) AddLiveCard(it, placeholder: false);
            }
            catch (Exception ex) { err = ex.Message; }
        }
        LoadStatus.Text = err ?? ("现在可租 " + _all.Count + " 条（专区实时快照）");
    }

    private void AddLiveCard(ZoneItem it, bool placeholder)
    {
        string price = string.IsNullOrEmpty(it.LeaseUnitPrice) || it.LeaseUnitPrice == "0"
            ? "免费租" : "¥" + it.LeaseUnitPrice + "/天起";
        var card = new PickCard
        {
            Name = it.Name,
            BaseName = Poll.BaseOfName(it.Name),
            Category = "",
            Weapon = SkinFilter.WeaponOf(it.Name),
            Rarity = it.Rarity,
            Wear = it.Wear,
            WearVisibility = it.Wear.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
            WearBrush = CardVisuals.WearBrush(it.Wear),
            PriceText = price,
            PriceBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x5B)),
            SubText = it.Rarity,
            IconUrl = it.Icon,
            StarVisibility = CardVisuals.IsStar(it.Name) ? Visibility.Visible : Visibility.Collapsed,
        };
        if (placeholder) card.Icon = CardVisuals.Placeholder(it.Name);
        if (_existing.Contains(card.BaseName)) card.IsSelected = true;
        _all.Add(card);
    }

    private static Brush RarityBrush(string rarity)
    {
        Color c = rarity switch
        {
            "违禁" => Color.FromRgb(0xD3, 0x2F, 0x2F),
            "隐秘" => Color.FromRgb(0xD3, 0x2F, 0x2F),
            "保密" => Color.FromRgb(0xC4, 0x54, 0xA8),
            "受限" => Color.FromRgb(0x8B, 0x5C, 0xD6),
            "军规" => Color.FromRgb(0x4A, 0x69, 0xC8),
            "工业" => Color.FromRgb(0x5B, 0x9B, 0xD5),
            "消费" => Color.FromRgb(0x9E, 0x9E, 0x9E),
            _ => Color.FromRgb(0x9E, 0x9E, 0x9E),
        };
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    // ---------- 筛选 ----------
    private void BuildChips()
    {
        var prevCat = _catChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();
        var prevWeapon = _weaponChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();
        var prevRarity = _rarityChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();

        if (!IsLive)
        {
            var catOrder = new List<string>(SkinCatalog.Categories);
            var cats = _all.Select(c => c.Category).Where(s => s.Length > 0).Distinct()
                .OrderBy(s => catOrder.IndexOf(s) is var i && i >= 0 ? i : 99).ToList();
            _catChips.Clear();
            foreach (var c in cats) _catChips.Add(new FacetChip { Name = c, IsChecked = prevCat.Contains(c) });
            CatRow.Visibility = Visibility.Visible;
        }
        else
        {
            _catChips.Clear();
            CatRow.Visibility = Visibility.Collapsed;
        }

        var selectedCats = _catChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();
        var pool = _all.Where(c => selectedCats.Count == 0 || selectedCats.Contains(c.Category)).ToList();
        var weapons = pool.Select(c => c.Weapon).Where(w => w.Length > 0)
            .GroupBy(w => w).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCulture)
            .Select(g => g.Key).Take(20).ToList();
        _weaponChips.Clear();
        foreach (var w in weapons) _weaponChips.Add(new FacetChip { Name = w, IsChecked = prevWeapon.Contains(w) });

        var rarities = _all.Select(c => c.Rarity).Where(s => s.Length > 0).Distinct()
            .OrderBy(s => Array.IndexOf(SkinFilter.AllRarities, s) is var k && k >= 0 ? k : 99).ToList();
        _rarityChips.Clear();
        foreach (var r in rarities) _rarityChips.Add(new FacetChip { Name = r, IsChecked = prevRarity.Contains(r) });
    }

    static readonly bool PerfLog = Environment.GetCommandLineArgs().Contains("--perf");

    static void MeLog(string msg)
    {
        try
        {
            File.AppendAllText(Path.Combine(Paths.Root, "uuyp-crash.log"),
                "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + msg + Environment.NewLine);
        }
        catch { }
    }

    private void Refilter()
    {
        if (!_ready) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        long tFilter = 0, tSwap = 0;
        var cats = _catChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();
        var weapons = _weaponChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();
        var rarities = _rarityChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();

        var rows = _all.Where(c =>
            (_keyword.Length == 0 || c.Name.IndexOf(_keyword, StringComparison.OrdinalIgnoreCase) >= 0) &&
            (cats.Count == 0 || cats.Contains(c.Category)) &&
            (weapons.Count == 0 || weapons.Contains(c.Weapon)) &&
            (rarities.Count == 0 || rarities.Contains(c.Rarity))).ToList();

        if (!IsLive)
        {
            var catOrder = new List<string>(SkinCatalog.Categories);
            rows = rows.OrderBy(c => catOrder.IndexOf(c.Category) is var i && i >= 0 ? i : 99)
                       .ThenBy(c => c.Name, StringComparer.CurrentCulture).ToList();
        }

        tFilter = sw.ElapsedMilliseconds;
        _matched = rows;
        _shown = PageSize;
        var view = new List<PickCard>(Math.Min(rows.Count + 1, _shown + 1));
        foreach (var r in rows.Take(_shown)) view.Add(r);

        // 选中某把武器时，列表首位插入"任意皮肤"选项
        string? cand = WeaponCandidate();
        if (cand != null)
        {
            if (_anyCard == null || _anyCardWeapon != cand)
            {
                _anyCard = new PickCard
                {
                    Name = cand + "（★）",
                    BaseName = cand,
                    IsAnySkin = true,
                    ImageBadgeText = "任意皮肤 · 不看款式",
                    PriceText = "任意皮肤",
                    SubText = "整把武器",
                    PriceBrush = AccentBrush(),
                    WearVisibility = Visibility.Collapsed,
                    Icon = CardVisuals.Placeholder(cand),
                };
                _anyCardWeapon = cand;
                _ = LoadAnySkinIconAsync(_anyCard, cand);
            }
            _anyCard.IsSelected = _picked.Any(r => r.IsWeapon && Poll.WeaponOf(r.Name) == cand);
            view.Insert(0, _anyCard);
            rows.Insert(0, _anyCard);
        }
        tSwap = sw.ElapsedMilliseconds;
        _view = view;
        _bound = new ObservableCollection<PickCard>(view);
        Cards.ItemsSource = _bound;   // 一次性替换，避免逐条 CollectionChanged
        UpdateCount(rows.Count);
        int hidden = _picked.Count(r => r.Card != null && !_view.Contains(r.Card));
        StatusHint.Text = hidden > 0 ? "有 " + hidden + " 款已选不在当前筛选结果里，仍在下方清单" : "";
        sw.Stop();
        if (PerfLog && sw.ElapsedMilliseconds >= 12)
            MeLog("refilter total=" + sw.ElapsedMilliseconds + "ms filter=" + tFilter + "ms swap=" + (tSwap - tFilter)
                  + "ms post=" + (sw.ElapsedMilliseconds - tSwap) + "ms rows=" + rows.Count + " shown=" + view.Count);
        CardsScroll.ScrollToTop();   // 换条件后回到顶部，避免半行错位
        _ = LoadIconsAsync(view.Take(_shown), ++_iconGen);
    }

    private void CardsScroll_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeight <= 0 || e.ViewportHeight <= 0) return;
        // 距离底部 240px 内就续载下一页
        if (CardsScroll.VerticalOffset + CardsScroll.ViewportHeight >= CardsScroll.ExtentHeight - 240)
            LoadMore();
    }

    private void LoadMore()
    {
        if (_shown >= _matched.Count) return;
        int from = _shown;
        _shown = Math.Min(_shown + PageSize, _matched.Count);
        var added = new List<PickCard>(PageSize);
        for (int i = from; i < _shown && i < _matched.Count; i++)
        {
            var card = _matched[i];
            if (_bound.Contains(card)) continue;
            _bound.Add(card);          // 追加：只测量新增卡片
            _view.Add(card);
            added.Add(card);
        }
        UpdateCount(_matched.Count);
        if (added.Count > 0) _ = LoadIconsAsync(added, ++_iconGen);
        if (PerfLog) MeLog("loadmore shown=" + _shown + "/" + _matched.Count + " added=" + added.Count);
    }

    private void UpdateCount(int matched)
    {
        if (!_ready || CountText == null) return;
        CountText.Text = "命中 " + matched + " 款" + (matched > _shown ? "（显示 " + _shown + "）" : "")
            + " · 已选 " + _picked.Count + " 款";
    }

    private async Task LoadIconsAsync(IEnumerable<PickCard> items, int gen)
    {
        using var gate = new SemaphoreSlim(12);
        var tasks = items.Where(p => p.IconUrl != null && !p.IconLoaded).Select(async p =>
        {
            await gate.WaitAsync();
            try
            {
                if (gen != _iconGen) return;
                var img = await ImageStore.GetAsync(p.IconUrl!);
                if (img != null)
                {
                    p.IconLoaded = true;
                    await Dispatcher.InvokeAsync(() =>
                    {
                        p.Icon = img;
                        if (_rowOf.TryGetValue(p, out var row)) row.Icon = img;
                    });
                }
            }
            catch { }
            finally { gate.Release(); }
        }).ToList();
        try { await Task.WhenAll(tasks); } catch { }
        await Dispatcher.InvokeAsync(() =>
        {
            if (ImageStore.NetFails > 0 && LoadStatus != null)
                LoadStatus.Text = LoadStatus.Text + " · 图片失败 " + ImageStore.NetFails + " 张（网络/代理受限，可点重新加载）";
        });
    }

    // ---------- 事件 ----------
    private async void OnSourceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        CatBox.Visibility = IsLive ? Visibility.Visible : Visibility.Collapsed;
        await LoadAsync();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _keyword = SearchBox.Text.Trim();
        _searchTimer.Stop();
        _searchTimer.Start();   // 停手 260ms 后再筛，避免逐键重排
    }

    private void OnLiveCatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || !IsLive) return;
        _ = LoadAsync();
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        BuildChips();
        Refilter();
    }

    private void OnReload(object sender, RoutedEventArgs e) => _ = LoadAsync();

    private void OnResetFilter(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = "";
        _keyword = "";
        BuildChips();
        foreach (var c in _catChips) c.IsChecked = false;
        foreach (var c in _weaponChips) c.IsChecked = false;
        foreach (var c in _rarityChips) c.IsChecked = false;
        Refilter();
    }

    private void CardToggled(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is PickCard p) ToggleCard(p);
    }

    /// <summary>多选：点一下加入已选清单，再点一下移出。</summary>
    private void ToggleCard(PickCard card)
    {
        if (card.IsAnySkin) { ToggleWeaponEntry(Poll.WeaponOf(card.Name)); return; }
        if (_rowOf.TryGetValue(card, out var row))
        {
            card.IsSelected = false;
            _rowOf.Remove(card);
            _picked.Remove(row);
        }
        else
        {
            card.IsSelected = true;
            var vm = new PickedRowVm(card.BaseName.Length > 0 ? card.Name : card.Name, card, false, card.Icon);
            _rowOf[card] = vm;
            _picked.Add(vm);
            if (card.Icon == null && card.IconUrl != null) _ = LoadRowIconAsync(vm);
        }
        RefreshSelection();
    }

    private async Task LoadRowIconAsync(PickedRowVm row)
    {
        try
        {
            var img = await ImageStore.GetAsync(row.Card!.IconUrl!);
            if (img != null) await Dispatcher.InvokeAsync(() => row.Icon = img);
        }
        catch { }
    }

    private void OnRemoveRow(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not PickedRowVm row) return;
        if (row.Card != null)
        {
            row.Card.IsSelected = false;
            _rowOf.Remove(row.Card);
        }
        _picked.Remove(row);
        RefreshSelection();
    }

    /// <summary>当前可用于"整把武器"的候选：只勾了一个武器 chip，或关键词正好是武器名。</summary>
    private string? WeaponCandidate()
    {
        var chosen = _weaponChips.Where(c => c.IsChecked).Select(c => c.Name).ToList();
        if (chosen.Count == 1) return chosen[0];
        if (_keyword.Length > 0 && SkinCatalog.AllWeapons.Contains(_keyword, StringComparer.OrdinalIgnoreCase))
            return SkinCatalog.AllWeapons.First(w => string.Equals(w, _keyword, StringComparison.OrdinalIgnoreCase));
        return null;
    }


    /// <summary>切换"整把武器 · 任意皮肤"条目。</summary>
    private void ToggleWeaponEntry(string weapon)
    {
        var existing = _picked.FirstOrDefault(r => r.IsWeapon && Poll.WeaponOf(r.Name) == weapon);
        if (existing != null)
        {
            _picked.Remove(existing);
        }
        else
        {
            var row = new PickedRowVm(weapon + "（★）", null, true);
            _picked.Add(row);
            _ = LoadWeaponIconAsync(row, weapon);
        }
        RefreshSelection();
    }

    static System.Windows.Media.Brush AccentBrush()
    {
        try
        {
            var b = (System.Windows.Media.Brush)Application.Current.FindResource("AccentFillColorDefaultBrush");
            return b;
        }
        catch { return System.Windows.Media.Brushes.CornflowerBlue; }
    }

    private async Task LoadAnySkinIconAsync(PickCard card, string weapon)
    {
        try
        {
            var any = SkinCatalog.Items.FirstOrDefault(i => i.Weapon == weapon && i.ImageUrl.Length > 0);
            if (any == null) return;
            var img = await ImageStore.GetAsync(any.ImageUrl);
            if (img != null) await Dispatcher.InvokeAsync(() => card.Icon = img);
        }
        catch { }
    }

    private async Task LoadWeaponIconAsync(PickedRowVm row, string weapon)
    {
        try
        {
            var any = SkinCatalog.Items.FirstOrDefault(i => i.Weapon == weapon && i.ImageUrl.Length > 0);
            if (any == null) return;
            var img = await ImageStore.GetAsync(any.ImageUrl);
            if (img != null) await Dispatcher.InvokeAsync(() => row.Icon = img);
        }
        catch { }
    }

    private void OnClearSelection(object sender, RoutedEventArgs e)
    {
        foreach (var row in _picked.ToList()) if (row.Card != null) row.Card.IsSelected = false;
        _rowOf.Clear();
        _picked.Clear();
        RefreshSelection();
    }

    private void OnWearChanged(object sender, RoutedEventArgs e) => RefreshSelection();

    private void RefreshSelection()
    {
        if (!_ready) return;
        SelTitle.Text = _picked.Count == 0 ? "已选 0 款（点卡片加入）" : "已选 " + _picked.Count + " 款";
        ConfirmBtn.IsEnabled = _picked.Count > 0;
        UpdateCount(_view.Count);
    }

    private static T? FindAncestor<T>(DependencyObject o) where T : DependencyObject
    {
        for (var cur = o; cur != null; cur = System.Windows.Media.VisualTreeHelper.GetParent(cur))
            if (cur is T t) return t;
        return null;
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (_picked.Count == 0) { MessageBox.Show("请至少选中一款饰品（点卡片即可）", "提示"); return; }
        Picked.Clear();
        foreach (var row in _picked)
        {
            var wears = row.CheckedWears;
            if (wears.Count == 0) wears = Poll.AllWears.ToList();
            string name = row.IsWeapon
                ? Poll.WeaponOf(row.Name)
                : (row.Card!.BaseName.Length > 0 ? row.Card.BaseName : row.Card.Name);
            Picked.Add(new WishItem
            {
                Name = name,
                Wears = wears,
                Kind = row.IsWeapon ? WishItem.KindWeapon : WishItem.KindSkin,
            });
        }
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnCloseChrome(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnKeyDownDialog(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) { DialogResult = false; e.Handled = true; }
    }
}
