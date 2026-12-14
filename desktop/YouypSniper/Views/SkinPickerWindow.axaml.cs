using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Markup.Xaml;
using YouypSniper.Domain;

namespace YouypSniper.Views;

public sealed class FacetChip : INotifyPropertyChanged
{
    bool _on;
    public string Name { get; }
    public FacetChip(string name) => Name = name;
    public bool IsChecked
    {
        get => _on;
        set { _on = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class WearChip : INotifyPropertyChanged
{
    bool _on;
    public string Name { get; }
    public WearChip(string name) => Name = name;
    public bool IsChecked
    {
        get => _on;
        set { _on = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class PickCard : INotifyPropertyChanged
{
    public CatalogItem Item { get; }
    public string Name => Item.Name;
    public string Category => Item.Category;
    public string Weapon => Item.Weapon;
    public string Rarity => Item.Rarity;

    Bitmap? _image;
    bool _selected;
    public Bitmap? Image
    {
        get => _image;
        set { _image = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image))); }
    }
    public bool IsSelected
    {
        get => _selected;
        set { _selected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); }
    }
    public string Badge => "";
    public string PriceText => Item.Rarity;
    public string SubText => Item.Weapon;

    public PickCard(CatalogItem item) => Item = item;
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class PickedItem : INotifyPropertyChanged
{
    public string Name { get; }
    public ObservableCollection<WearChip> Wears { get; } = new();
    public string WearText => CheckedWears.Count == 0 ? "不限磨损" : string.Join(" / ", CheckedWears);
    public List<string> CheckedWears => Wears.Where(w => w.IsChecked).Select(w => w.Name).ToList();

    public PickedItem(string name, IEnumerable<string>? preselected = null)
    {
        Name = name;
        foreach (var w in AllWears)
        {
            var chip = new WearChip(w) { IsChecked = preselected != null && preselected.Contains(w) };
            chip.PropertyChanged += (_, __) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WearText)));
            Wears.Add(chip);
        }
    }

    public static readonly string[] AllWears = { "崭新出厂", "略有磨损", "久经沙场", "破损不堪", "战痕累累" };
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class SkinPickerWindow : Window
{
    readonly ObservableCollection<PickCard> _all = new();
    readonly ObservableCollection<PickCard> _view = new();
    readonly ObservableCollection<PickedItem> _picked = new();
    readonly List<FacetChip> _catChips = new(), _weaponChips = new(), _rarityChips = new();

    List<PickCard> _matched = new();
    int _shown;
    const int PageSize = 120;
    bool _ready;
    string _keyword = "";

    public List<WishItem> Result { get; } = new();

    public SkinPickerWindow()
    {
        InitializeComponent();
        WindowFit.Attach(this);
        Cards.ItemsSource = _view;
        PickedList.ItemsSource = _picked;
        BuildChips();
        LoadCatalog();
        SearchBox.TextChanged += (_, __) => { _keyword = SearchBox.Text?.Trim() ?? ""; Refilter(); };
        SourceBox.SelectionChanged += (_, __) => { };
        _view.CollectionChanged += (_, __) => { };
        _ready = true;
        Refilter();
    }

    void BuildChips()
    {
        foreach (var c in SkinCatalog.Categories) AddChip(CatChips, _catChips, c, afterToggle: RebuildWeaponChips);
        foreach (var r in new[] { "消费级", "工业级", "军规级", "受限", "保密", "隐秘", "违禁", "非凡" })
            AddChip(RarityChips, _rarityChips, r);
        RebuildWeaponChips();
    }

    /// <summary>武器列表跟着已选分类走：选了步枪就只列步枪，选了匕首就只列匕首；没选分类才显示全部。</summary>
    void RebuildWeaponChips()
    {
        var cats = _catChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();
        var kept = _weaponChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();

        IEnumerable<CatalogItem> scope = cats.Count == 0
            ? SkinCatalog.Items
            : SkinCatalog.Items.Where(i => cats.Contains(i.Category));
        var weapons = SkinCatalog.WeaponsOf(scope);

        _weaponChips.Clear();
        WeaponChips.Children.Clear();
        foreach (var w in weapons) AddChip(WeaponChips, _weaponChips, w, initiallyChecked: kept.Contains(w));
    }

    void AddChip(WrapPanel host, List<FacetChip> store, string name,
        bool initiallyChecked = false, Action? afterToggle = null)
    {
        var chip = new FacetChip(name) { IsChecked = initiallyChecked };
        var btn = new Button { Content = name };
        btn.Classes.Add("chip");
        if (initiallyChecked) btn.Classes.Add("on");
        btn.Click += (_, __) =>
        {
            chip.IsChecked = !chip.IsChecked;
            btn.Classes.Set("on", chip.IsChecked);
            afterToggle?.Invoke();
            Refilter();
        };
        store.Add(chip);
        host.Children.Add(btn);
    }

    void LoadCatalog()
    {
        _all.Clear();
        // 目录里同一个名字可能有多条（多普勒/伽玛多普勒各相位共用同一个名字，只是图不同）。
        // 愿望清单和命中判定都按名字来，所以界面每个名字只留一张卡，
        // 否则会出现两张一模一样的卡，点一张另一张也跟着选中。
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var it in SkinCatalog.Items)
        {
            if (!seen.Add(it.Name)) continue;
            _all.Add(new PickCard(it));
        }
    }

    void Refilter()
    {
        var cats = _catChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();
        var weapons = _weaponChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();
        var rarities = _rarityChips.Where(c => c.IsChecked).Select(c => c.Name).ToHashSet();

        var rows = _all.Where(c =>
            (_keyword.Length == 0 || c.Name.Contains(_keyword, StringComparison.OrdinalIgnoreCase)) &&
            (cats.Count == 0 || cats.Contains(c.Category)) &&
            (weapons.Count == 0 || weapons.Contains(c.Weapon)) &&
            (rarities.Count == 0 || rarities.Contains(c.Rarity)))
            .ToList();

        var order = new List<string>(SkinCatalog.Categories);
        rows = rows.OrderBy(c => order.IndexOf(c.Category) is var i && i >= 0 ? i : 99)
                   .ThenBy(c => c.Name, StringComparer.CurrentCulture).ToList();

        _matched = rows;
        _shown = PageSize;
        _view.Clear();
        foreach (var r in rows.Take(_shown)) _view.Add(r);
        LoadStatus.Text = "匹配 " + rows.Count + " 款 · 已显示 " + _view.Count + " 款";
        _ = LoadImagesAsync(_view.ToList());
    }

    async Task LoadImagesAsync(List<PickCard> cards)
    {
        foreach (var c in cards)
        {
            if (c.Image != null) continue;
            try
            {
                var img = await ImageStore.GetAsync(c.Item.ImageUrl);
                if (img != null) c.Image = img;
            }
            catch { }
        }
    }

    void OnReload(object? sender, RoutedEventArgs e) { LoadCatalog(); Refilter(); }

    void OnResetFilter(object? sender, RoutedEventArgs e)
    {
        foreach (var c in _catChips.Concat(_weaponChips).Concat(_rarityChips)) c.IsChecked = false;
        // 同步按钮外观
        foreach (var host in new[] { CatChips, WeaponChips, RarityChips })
            foreach (var child in host.Children)
                if (child is Button b) b.Classes.Set("on", false);
        SearchBox.Text = "";
        _keyword = "";
        RebuildWeaponChips();   // 分类全取消后，武器列表恢复为全部武器
        Refilter();
    }

    void OnRemoveRow(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is PickedItem p) _picked.Remove(p);
        SyncCardSelection();
    }

    void OnWearToggle(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not WearChip w) return;
        w.IsChecked = !w.IsChecked;
        if (sender is Button b) b.Classes.Set("on", w.IsChecked);
    }

    void SyncCardSelection()
    {
        var names = _picked.Select(p => p.Name).ToHashSet();
        foreach (var c in _view) c.IsSelected = names.Contains(c.Name);
        ConfirmBtn.IsEnabled = _picked.Count > 0;
        CountText.Text = "已选 " + _picked.Count + " 款";
    }

    void OnCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not PickCard card) return;
        var exist = _picked.FirstOrDefault(p => p.Name == card.Name);
        if (exist != null) _picked.Remove(exist);
        else _picked.Add(new PickedItem(card.Name));
        SyncCardSelection();
    }

    void OnConfirm(object? sender, RoutedEventArgs e)
    {
        foreach (var p in _picked)
            Result.Add(new WishItem { Name = p.Name, Wears = p.CheckedWears });
        Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

    void Close(bool ok) => Close(ok ? true : (bool?)false);
}