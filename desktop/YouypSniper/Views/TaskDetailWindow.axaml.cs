using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using YouypSniper.Domain;

namespace YouypSniper.Views;

/// <summary>详情页的饰品卡：图片异步补上，先显示武器名占位。</summary>
public sealed class ItemCardVm : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; init; } = "";
    public string WearText { get; init; } = "";
    public string KindText { get; init; } = "";
    public string Placeholder { get; init; } = "";
    public bool ShowKind => KindText.Length > 0;

    Bitmap? _icon;
    public Bitmap? Icon => _icon;
    public bool HasIcon => _icon != null;
    public bool NoIcon => _icon == null;

    void SetIcon(Bitmap bmp)
    {
        void Apply()
        {
            _icon = bmp;
            var h = PropertyChanged;
            if (h == null) return;
            h(this, new PropertyChangedEventArgs(nameof(Icon)));
            h(this, new PropertyChangedEventArgs(nameof(HasIcon)));
            h(this, new PropertyChangedEventArgs(nameof(NoIcon)));
        }
        if (Dispatcher.UIThread.CheckAccess()) Apply();
        else Dispatcher.UIThread.Post(Apply);
    }

    /// <summary>目录里查图（传了 url 就用 url），失败保持占位。</summary>
    public async Task LoadIconAsync(string? url)
    {
        try
        {
            string link = url ?? "";
            if (link.Length == 0)
            {
                SkinCatalog.EnsureLoaded(Paths.Root);
                var cat = SkinCatalog.Find(Name);
                if (cat != null) link = cat.ImageUrl;
            }
            if (link.Length == 0) return;
            var bmp = await ImageStore.GetAsync(link);
            if (bmp != null) SetIcon(bmp);
        }
        catch { }
    }
}

public partial class TaskDetailWindow : Window
{
    TaskRecord _rec;
    readonly ObservableCollection<ItemCardVm> _wishCards = new();
    readonly DispatcherTimer _timer;
    string _logShown = "";
    string _orderShown = "\u0000";

    public TaskDetailWindow() : this(new TaskRecord()) { }

    public TaskDetailWindow(TaskRecord rec)
    {
        InitializeComponent();
        WindowFit.Attach(this);
        // 打开时先读盘，拿到最新状态（列表传进来的可能还是上一秒的旧对象）
        _rec = TaskStore.Load(rec.Def.Id) ?? rec;
        WishList.ItemsSource = _wishCards;
        BuildWishCards();
        Paint();
        // 后台运行器会持续写盘，这里每秒读回最新一份
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, __) => ReloadLive();
        _timer.Start();
        Closed += (_, __) => _timer.Stop();
    }

    MainWindow? Main => Owner as MainWindow;

    void ReloadLive()
    {
        var fresh = TaskStore.Load(_rec.Def.Id);
        if (fresh == null) { Paint(); return; }
        bool wasRunning = _rec.IsRunning;
        _rec = fresh;
        if (fresh.IsRunning && !wasRunning) BuildWishCards();
        Paint();
    }

    void BuildWishCards()
    {
        _wishCards.Clear();
        SkinCatalog.EnsureLoaded(Paths.Root);
        foreach (var w in _rec.Def.Wish)
        {
            var vm = new ItemCardVm
            {
                Name = w.Name,
                WearText = w.Wears.Count == 0 ? "不限磨损" : string.Join(" / ", w.Wears),
                KindText = w.IsWeapon ? "整把 · 任意皮肤" : "",
                Placeholder = ShortOf(w.Name),
            };
            _wishCards.Add(vm);
            _ = vm.LoadIconAsync(null);
        }
    }

    static string ShortOf(string name)
    {
        string s = Poll.WeaponOf(name ?? "");
        if (s.Length == 0) s = "饰品";
        return s.Length > 12 ? s[..12] : s;
    }

    void Paint()
    {
        TitleText.Text = string.IsNullOrWhiteSpace(_rec.Def.Name) ? _rec.Def.Id : _rec.Def.Name;
        StatePill.Background = StateVisuals.BrushOf(_rec.State);
        StateLabel.Text = _rec.State;
        MetaText.Text = "活动 " + _rec.ActivityText + " · 归属 " + _rec.UserText + " · 创建 " + _rec.CreatedText;
        TimeText.Text = _rec.TimeText + " · " + _rec.MetaText
            + (_rec.LastHit.Length > 0 ? "\n最近命中 " + _rec.LastHit : "")
            + (_rec.LastError.Length > 0 ? " · 错误 " + _rec.LastError : "");
        StatsText.Text = _rec.StatsText;
        StartBtn.Content = _rec.IsRunning ? "停止" : "启动";
        StartBtn.IsVisible = _rec.State != TaskStates.Done;
        PaintOrder();
        string log = TaskStore.TailLog(_rec.Def.Id, 300);
        if (log != _logShown)
        {
            _logShown = log;
            LogText.Text = log;
            LogScroll.ScrollToEnd();
        }
    }

    void PaintOrder()
    {
        var o = _rec.Order;
        if (o == null)
        {
            OrderCard.IsVisible = false;
            NoOrderText.IsVisible = true;
            NoOrderText.Text = _rec.Orders > 0
                ? "本任务锁过 1 单，但这条记录是旧版本存下的，没有订单号。新版本锁单会把订单号、商品图和价格一起存下来。"
                : "还没有锁单：抢到并成功锁单后，这里会显示订单号、商品图和价格。";
            return;
        }

        OrderCard.IsVisible = true;
        NoOrderText.IsVisible = false;
        // 专区返回的商品名本身常带磨损后缀，别重复显示
        bool nameHasWear = o.Wear.Length > 0 && o.Name.Contains(o.Wear);
        OrderTitle.Text = o.Wear.Length == 0 || nameHasWear ? o.Name : o.Name + " · " + o.Wear;
        OrderPayText.Text = o.PayText;
        OrderSubText.Text = o.OrderId.Length > 0 ? "订单号 " + o.OrderId : "订单号缺失";
        OrderMeta.Text = "锁单时间 " + o.OrderedAt.ToString("yyyy-MM-dd HH:mm:ss")
            + " · 模板 " + o.TemplateId
            + (o.Rarity.Length > 0 ? " · " + o.Rarity : "")
            + " · 活动 " + (o.Activity == "AC100005" ? "再领一单" : "免费领一单");
        OrderHint.Text = "30 分钟内到悠悠有品完成支付，超时会释放订单";
        CopyOrderBtn.IsVisible = o.OrderId.Length > 0;

        if (_orderShown == o.OrderId) return;
        _orderShown = o.OrderId;
        OrderImage.Source = null;
        OrderImage.IsVisible = false;
        OrderImageHint.Text = ShortOf(o.Name);
        OrderImageHint.IsVisible = true;
        _ = LoadOrderImageAsync(o);
    }

    async Task LoadOrderImageAsync(OrderInfo o)
    {
        try
        {
            string url = o.IconUrl;
            if (url.Length == 0)
            {
                SkinCatalog.EnsureLoaded(Paths.Root);
                // 订单名带磨损后缀（"AWP | 印花集 (略有磨损)"），目录里是没有后缀的
                var cat = SkinCatalog.Find(o.Name) ?? SkinCatalog.Find(Poll.BaseOfName(o.Name));
                if (cat != null) url = cat.ImageUrl;
            }
            if (url.Length == 0) return;
            var bmp = await ImageStore.GetAsync(url);
            if (bmp == null) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (_rec.Order?.OrderId != o.OrderId) return;   // 期间又换了一单
                OrderImage.Source = bmp;
                OrderImage.IsVisible = true;
                OrderImageHint.IsVisible = false;
            });
        }
        catch { }
    }

    void ShowHint(string text)
    {
        HintText.Text = text;
        HintText.IsVisible = text.Length > 0;
    }

    void OnReload(object? sender, RoutedEventArgs e) => ReloadLive();

    void OnStartStop(object? sender, RoutedEventArgs e)
    {
        ReloadLive();
        var main = Main;
        if (main == null) { ShowHint("请从主窗口打开任务详情再启动"); return; }

        if (_rec.IsRunning)
        {
            main.StopTask(_rec);
            ShowHint("已请求停止，等当前这一轮轮询结束");
            ReloadLive();
            return;
        }
        var err = main.StartTask(_rec);
        ShowHint(err ?? "已启动，日志和状态会实时刷新");
        ReloadLive();
    }

    void OnOpenLog(object? sender, RoutedEventArgs e)
    {
        string p = Path.Combine(TaskStore.Dir, _rec.Def.Id + ".log");
        if (!File.Exists(p)) { ShowHint("这个任务还没有日志文件：" + p); return; }
        if (!ShellOpen.OpenFile(p)) ShowHint("系统不允许打开记事本，日志路径：" + p);
        else ShowHint("");
    }

    async void OnCopyOrder(object? sender, RoutedEventArgs e)
    {
        var o = _rec.Order;
        if (o == null || o.OrderId.Length == 0) return;
        var clip = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clip == null) { ShowHint("拿不到剪贴板"); return; }
        try
        {
            await clip.SetTextAsync(o.OrderId);
            ShowHint("订单号已复制：" + o.OrderId);
        }
        catch (Exception ex) { ShowHint("复制失败：" + ex.Message); }
    }
}