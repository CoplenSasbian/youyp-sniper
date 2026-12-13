using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using YouypSniper.Domain;

namespace YouypSniper.Views;

public sealed class WishRow : INotifyPropertyChanged
{
    public string Name { get; }
    public List<string> Wears { get; private set; } = new();
    public string WearText => Wears.Count == 0 ? "不限磨损" : string.Join(" / ", Wears);

    public WishRow(string name, IEnumerable<string>? wears = null)
    {
        Name = name;
        Wears = wears?.ToList() ?? new List<string>();
    }

    public void SetWears(IEnumerable<string> wears)
    {
        Wears = wears.ToList();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WearText)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class NewTaskWindow : Window
{
    readonly ObservableCollection<WishRow> _wish = new();
    List<Account> _accounts = new();

    public NewTaskWindow()
    {
        InitializeComponent();
        WindowFit.Attach(this);
        WishList.ItemsSource = _wish;
        _wish.CollectionChanged += (_, __) => WishCount.Text = "已选 " + _wish.Count + " 款";
        WishCount.Text = "已选 0 款（至少选 1 款）";

        var d = AppCtx.Cfg.taskDefaults;
        IntervalBox.Text = d.intervalMs.ToString();
        MinutesBox.Text = d.maxMinutes.ToString();
        DryToggle.IsChecked = d.dryRun;

        ActBox.SelectionChanged += (_, __) => _ = QueryQualAsync();
        AccountBox.SelectionChanged += (_, __) => _ = QueryQualAsync();

        _ = LoadAccountsAsync();
    }

    async Task LoadAccountsAsync()
    {
        _accounts = AccountStore.LoadAll();
        AccountBox.ItemsSource = _accounts;
        if (_accounts.Count > 0)
        {
            int idx = _accounts.FindIndex(a => a.Uid == AppCtx.Uid);
            AccountBox.SelectedIndex = idx >= 0 ? idx : 0;
        }
        else QualText.Text = "无账号";
        HintText.Text = _accounts.Count == 0 ? "还没有账号，请先到账号页登录" : "";
        await QueryQualAsync();
    }

    Account? Current => AccountBox.SelectedItem as Account;

    void OnQueryQual(object? sender, RoutedEventArgs e) => _ = QueryQualAsync();

    async Task QueryQualAsync()
    {
        var acc = Current;
        if (acc == null) { QualText.Text = "无账号"; return; }
        if (!acc.IsValid) { QualText.Text = "token 已过期，请重新登录该账号"; return; }
        QualText.Text = "查询中…";
        try
        {
            string code = ActBox.SelectedIndex == 1 ? "AC100005" : "AC100002";
            var headers = Api.AppHeaders(acc.Token, AppCtx.Sid);
            var q = await Activity.QualificationAsync(AppCtx.Api, code, headers);
            if (q.Ok)
            {
                QualText.Text = q.Nums > 0
                    ? "✔ 本周资格 " + q.Nums + " 次"
                      + (string.IsNullOrEmpty(q.Amount) ? "" : " · 券额 " + q.Amount)
                      + (q.Received ? " · 券已兑换" : "")
                    : "✖ 本周资格 0 · 周一 0 点发放";
            }
            else if (q.Code == 84101) QualText.Text = "✖ token 已失效，请到「账号」页重新登录";
            else if (q.Code == 84000) QualText.Text = "✖ 该账号无此活动权益";
            else QualText.Text = "查询失败 code=" + q.Code;
        }
        catch (Exception ex)
        {
            QualText.Text = "查询失败（网络不通）";
        }
    }

    async void OnPickSkins(object? sender, RoutedEventArgs e)
    {
        var picker = new SkinPickerWindow();
        var ok = await picker.ShowDialog<bool>(this);
        if (!ok) return;
        foreach (var item in picker.Result)
        {
            var exist = _wish.FirstOrDefault(w => w.Name == item.Name);
            if (exist != null) { exist.SetWears(item.Wears); continue; }
            _wish.Add(new WishRow(item.Name, item.Wears));
        }
    }

    void OnClearSkins(object? sender, RoutedEventArgs e) => _wish.Clear();

    void OnRemoveWish(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is WishRow row) _wish.Remove(row);
    }

    async void OnEditWears(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not WishRow row) return;
        var wears = await WearDialog.Show(this, row.Name, row.Wears);
        if (wears != null) row.SetWears(wears);
    }

    void OnCreate(object? sender, RoutedEventArgs e)
    {
        if (_wish.Count == 0) { HintText.Text = "至少添加一款目标饰品"; return; }
        if (!int.TryParse(IntervalBox.Text?.Trim(), out int interval) || interval < 800)
        {
            HintText.Text = "轮询间隔需不小于 800 毫秒";
            return;
        }
        if (!int.TryParse(MinutesBox.Text?.Trim(), out int minutes) || minutes < 1)
        {
            HintText.Text = "时限需不小于 1 分钟";
            return;
        }

        var def = new TaskDef
        {
            Name = NameBox.Text?.Trim() ?? "",
            Activity = ActBox.SelectedIndex == 1 ? "AC100005" : "AC100002",
            IntervalMs = interval,
            MaxMinutes = minutes,
            DryRun = DryToggle.IsChecked == true,
            UserUid = Current?.Uid ?? AppCtx.Uid,
            UserName = Current?.DisplayName ?? "",
            Wish = _wish.Select(w => new WishItem { Name = w.Name, Wears = w.Wears.ToList() }).ToList(),
        };
        Close(def);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}