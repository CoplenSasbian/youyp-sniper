using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using YouypSniper.Domain;

namespace YouypSniper.Ui;

public sealed class AccountChoice
{
    public AccountChoice(Account rec) => Rec = rec;

    public Account Rec { get; }
    public string Display =>
        (string.IsNullOrWhiteSpace(Rec.Name) ? "uid " + Rec.Uid : Rec.Name)
        + "（" + Rec.Uid + "）"
        + (Rec.IsValid ? "" : " · token 已失效");
}

public sealed class WishRowVm : ObservableObject
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = WishItem.KindSkin;
    public bool IsWeapon => Kind == WishItem.KindWeapon;
    public string KindText => IsWeapon ? "整把武器 · 任意皮肤" : "";
    public System.Windows.Visibility KindVisibility =>
        IsWeapon ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    public List<string> Wears { get; private set; } = new();
    public System.Windows.Media.ImageSource? Icon { get; set; }

    public string WearText => Wears.Count == 0 ? "不限磨损" : string.Join(" / ", Wears);

    public void SetWears(IEnumerable<string> wears)
    {
        Wears = wears.ToList();
        Raise(nameof(WearText));
    }
}

public partial class NewTaskWindow
{
    private readonly Api _api;
    private readonly string _sid;
    private readonly string _defaultActivity;
    private readonly ObservableCollection<WishRowVm> _wish = new();
    private readonly List<AccountChoice> _accounts;
    private bool _ready;
    private int _qualNums = -1;

    private NewTaskWindow(Api api, string sid, string activity, TaskDefaultsCfg? defaults = null)
    {
        InitializeComponent();
        WindowTheme.Apply(this);
        _api = api;
        _sid = sid;
        _defaultActivity = activity;
        WishList.ItemsSource = _wish;
        _accounts = AccountStore.EnsureMigration(AppConfig.Load(Paths.Root).TokenPath)
            .Select(a => new AccountChoice(a)).ToList();
        AccountBox.ItemsSource = _accounts;
        AccountBox.SelectedIndex = _accounts.Count > 0 ? 0 : -1;
        ActBox.SelectedIndex = activity == "AC100005" ? 1 : 0;
        if (defaults != null)
        {
            IntervalBox.Text = defaults.intervalMs.ToString();

            MaxMinBox.Text = defaults.maxMinutes.ToString();
            DrySwitch.IsChecked = defaults.dryRun;
        }
        NameBox.Text = (activity == "AC100005" ? "再领一单" : "免费领一单") + " · " + DateTime.Now.ToString("MMdd HH:mm");
        _ready = true;
        if (Environment.GetCommandLineArgs().Any(a => a == "--nt-demo"))
        {
            var demo = new WishRowVm { Name = "AK-47 | 二西莫夫" };
            demo.SetWears(new[] { "崭新出厂", "略有磨损" });
            _wish.Add(demo);
            var wdemo = new WishRowVm { Name = "刺刀（★）", Kind = WishItem.KindWeapon };
            wdemo.SetWears(new[] { "崭新出厂", "略有磨损" });
            _wish.Add(wdemo);
            UpdateWishCount();
        }
        UpdateHint();
        if (_accounts.Count > 0) _ = QueryQualAsync();
    }

    private AccountChoice? Current => AccountBox.SelectedItem as AccountChoice;
    private string CurrentActivity => ActBox.SelectedIndex == 1 ? "AC100005" : "AC100002";

    private void UpdateHint()
    {
        if (_accounts.Count == 0) { HintText.Text = "还没有账号，请先到「用户」页登录"; return; }
        if (Current is { Rec.IsValid: false }) { HintText.Text = "所选账号 token 已失效"; return; }
        if (_qualNums == -1) { HintText.Text = "资格未查到（可点「查资格」重试，不影响创建）"; return; }
        if (_qualNums == 0) { HintText.Text = "本周资格为 0（周一 0 点发放），仍可创建任务等待"; return; }
        HintText.Text = _wish.Count == 0 ? "至少选择 1 款饰品" : "已就绪 · " + _wish.Count + " 款";
    }

    private static void Log(string msg)
    {
        try { File.AppendAllText(Path.Combine(Paths.Root, "uuyp-crash.log"), "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine); }
        catch { }
    }

    private void OnAccountChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        _qualNums = -1;
        QualText.Text = "";
        UpdateHint();
        _ = QueryQualAsync();
    }

    private void OnActivityChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        _qualNums = -1;
        QualText.Text = "";
        _ = QueryQualAsync();
    }

    private void OnQueryQual(object sender, RoutedEventArgs e) => _ = QueryQualAsync();

    private async Task QueryQualAsync()
    {
        var acc = Current;
        if (acc == null) { QualText.Text = "无账号"; return; }
        if (!acc.Rec.IsValid) { QualText.Text = "token 已过期，请重新登录该账号"; _qualNums = 0; UpdateHint(); return; }
        QualText.Text = "查询中…";
        try
        {
            var headers = Api.AppHeaders(acc.Rec.Token, _sid);
            var q = await Activity.QualificationAsync(_api, CurrentActivity, headers);
            int code = q.Ok ? 0 : q.Code;
            if (q.Ok)
            {
                _qualNums = q.Nums;
                QualText.Text = _qualNums > 0
                    ? "✔ 本周资格 " + q.Nums + " 次"
                      + (string.IsNullOrEmpty(q.Amount) ? "" : " · 券额 " + q.Amount)
                      + (q.Received ? " · 券已兑换" : "")
                    : "✖ 本周资格 0 · 周一 0 点发放";
            }
            else if (code == 84101)
            {
                _qualNums = 0;
                QualText.Text = "✖ token 已失效，请到「用户」页重新登录";
            }
            else if (code == 84000)
            {
                _qualNums = 0;
                QualText.Text = "✖ 该账号无此活动权益";
            }
            else
            {
                _qualNums = -1;
                QualText.Text = "查询失败 code=" + code + "（原始返回见 qual_debug.json）";
            }
        }
        catch (Exception ex)
        {
            _qualNums = -1;
            QualText.Text = "查询失败（网络不通）";
            Log("查资格异常: " + ex.Message);
        }
        UpdateHint();
    }

    private void UpdateWishCount()
    {
        WishCount.Text = "已选 " + _wish.Count + " 款" + (_wish.Count == 0 ? "（至少选 1 款）" : "");
        UpdateHint();
    }

    private async void OnPickSkins(object sender, RoutedEventArgs e)
    {
        var acc = Current;
        if (acc == null) { MessageBox.Show("请先选择用户", "提示"); return; }
        var headers = Api.AppHeaders(acc.Rec.Token, _sid);
        var existing = _wish.Select(w => w.Name).ToHashSet();
        var dlg = new SkinPickerWindow(_api, headers, CurrentActivity, existing) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        foreach (var w in dlg.Picked)
        {
            string name = w.IsWeapon ? Poll.WeaponOf(w.Name) : w.Name;
            var cur = _wish.FirstOrDefault(x => x.Name == name && x.Kind == w.Kind);
            if (cur != null) { cur.SetWears(w.Wears); continue; }
            var row = new WishRowVm { Name = name, Kind = w.Kind };
            row.SetWears(w.Wears);
            var cat = w.IsWeapon
                ? SkinCatalog.Items.FirstOrDefault(i => i.Weapon == name && i.ImageUrl.Length > 0)
                : SkinCatalog.Find(name);
            if (cat != null && cat.ImageUrl.Length > 0) row.Icon = await ImageStore.GetAsync(cat.ImageUrl);
            _wish.Add(row);
        }
        UpdateWishCount();
    }

    private void OnEditWearsClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is WishRowVm row) EditWears(row);
        e.Handled = true;
    }

    private void OnEditWears(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var src = e.OriginalSource as DependencyObject;
        for (var cur = src; cur != null; cur = System.Windows.Media.VisualTreeHelper.GetParent(cur))
            if (cur is System.Windows.Controls.Button) return;   // 点在按钮上，不重复处理
        if ((sender as FrameworkElement)?.DataContext is WishRowVm row) EditWears(row);
    }

    private void EditWears(WishRowVm row)
    {
        var wears = WearDialog.Show(this, row.Name, row.Wears);
        if (wears == null) return;
        row.SetWears(wears);
        Log("设置磨损: " + row.Name + " → " + row.WearText);
        UpdateHint();
    }

    private void OnRemoveWish(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is WishRowVm row)
        {
            _wish.Remove(row);
            UpdateWishCount();
        }
    }

    private void OnClearSkins(object sender, RoutedEventArgs e)
    {
        _wish.Clear();
        UpdateWishCount();
    }

    private void OnCreate(object sender, RoutedEventArgs e)
    {
        var acc = Current;
        if (acc == null) { MessageBox.Show("请选择用户", "提示"); return; }
        if (!acc.Rec.IsValid && MessageBox.Show("该账号 token 已失效，任务启动时会失败。仍要创建吗？", "提示",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        if (_wish.Count == 0) { MessageBox.Show("请至少选择一款目标饰品", "提示"); return; }

        var def = new TaskDef
        {
            Name = NameBox.Text.Trim(),
            Activity = CurrentActivity,
            UserUid = acc.Rec.Uid,
            UserName = acc.Rec.Name,
            Wish = _wish.Select(w => new WishItem { Name = w.Name, Wears = w.Wears.ToList(), Kind = w.Kind }).ToList(),
            IntervalMs = int.TryParse(IntervalBox.Text.Trim(), out var iv) ? Math.Max(2000, iv) : 5000,
            MaxOrders = 1,
            MaxMinutes = int.TryParse(MaxMinBox.Text.Trim(), out var mm) ? Math.Max(1, mm) : 120,
            DryRun = DrySwitch.IsChecked == true,
            BarkUrl = BarkBox.Text.Trim(),
        };
        if (def.Name.Length == 0) def.Name = CurrentActivity + " · " + DateTime.Now.ToString("MMdd HH:mm");
        Result = def;
        DialogResult = true;
    }

    public TaskDef? Result { get; private set; }

    private void OnCloseChrome(object sender, RoutedEventArgs e) => DialogResult = false;

    private void OnKeyDownDialog(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) { DialogResult = false; e.Handled = true; }
    }

    public static TaskDef? Show(Window owner, Api api, string sid, string activity, TaskDefaultsCfg? defaults = null)
    {
        var dlg = new NewTaskWindow(api, sid, activity, defaults) { Owner = owner };
        return dlg.ShowDialog() == true ? dlg.Result : null;
    }
}
