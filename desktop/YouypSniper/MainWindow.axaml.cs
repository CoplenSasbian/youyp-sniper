using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using YouypSniper.Views;
using YouypSniper.Domain;

namespace YouypSniper;

public sealed class TaskRow : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public TaskRecord Rec { get; private set; }
    public TaskRow(TaskRecord rec) => Rec = rec;

    /// <summary>换上最新记录并通知界面原地刷新（不重建列表项，避免闪烁/滚动条跳回顶部）。</summary>
    public void Update(TaskRecord rec)
    {
        if (ReferenceEquals(Rec, rec)) return;
        Rec = rec;
        var h = PropertyChanged;
        if (h == null) return;
        foreach (var name in new[]
                 {
                     nameof(Title), nameof(State), nameof(StateTip), nameof(Wish), nameof(Meta), nameof(Stats),
                     nameof(StartText), nameof(IsRunning), nameof(HasFail), nameof(FailText), nameof(StateBrush),
                 })
            h(this, new PropertyChangedEventArgs(name));
    }
    public string Title => string.IsNullOrWhiteSpace(Rec.Def.Name) ? Rec.Def.Id : Rec.Def.Name;
    /// <summary>基础状态（不带原因），用于筛选与状态胶囊。</summary>
    public string State => Rec.State;
    /// <summary>状态 + 原因，鼠标悬停时看。</summary>
    public string StateTip => Rec.StateText;
    public string Wish => Rec.WishText;
    public string Meta => Rec.ActivityText + " · " + Rec.CreatedText + " · " + Rec.MetaText;
    public string Stats => Rec.StatsText;
    public string StartText => Rec.IsRunning ? "停止" : "启动";
    public bool IsRunning => Rec.IsRunning;
    public bool HasFail => Rec.FailReason.Length > 0;
    public string FailText => "原因：" + Rec.FailReason;
    public IBrush StateBrush => StateVisuals.BrushOf(Rec.State);
}

public sealed class AccountRow
{
    public Account Acc { get; }
    public AccountRow(Account acc) => Acc = acc;
    public string Name => Acc.DisplayName;
    public string Initial => Name.Length > 0 ? Name[..1].ToUpperInvariant() : "?";
    public string Info => "uid " + Acc.Uid + " · " + Acc.ExpText;
    public bool IsCurrent => AppCtx.Uid == Acc.Uid;
}

public partial class MainWindow : Window
{
    readonly ObservableCollection<TaskRow> _tasks = new();
    readonly ObservableCollection<AccountRow> _accounts = new();
    readonly Dictionary<string, TaskRunner> _runners = new();
    readonly DispatcherTimer _timer;

    public MainWindow()
    {
        InitializeComponent();
        TaskList.ItemsSource = _tasks;
        AccountList.ItemsSource = _accounts;
        Nav.SelectionChanged += OnNavChanged;
        FilterAct.SelectionChanged += (_, __) => Refresh();
        FilterState.SelectionChanged += (_, __) => Refresh();
        Refresh();
        RefreshAccounts();
        LoadSettings();

        // 后台运行器会持续写盘，这里每秒把最新状态贴回列表（运行中的任务状态/统计不再等手动刷新）
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, __) => LiveTick();
        _timer.Start();
        Closed += (_, __) => _timer.Stop();
    }

    // ---------- 导航 ----------
    void OnNavChanged(object? sender, SelectionChangedEventArgs e)
    {
        int i = Nav.SelectedIndex;
        PageTasks.IsVisible = i == 0;
        PageAccounts.IsVisible = i == 1;
        PageSettings.IsVisible = i == 2;
        if (i == 0) Refresh();
        if (i == 1) RefreshAccounts();
        if (i == 2) LoadSettings();
    }

    // ---------- 任务 ----------
    public void Refresh() => RefreshLive(true);

    /// <summary>每秒一次轻量同步：有任务在跑才读盘，原地更新行，不重建列表。</summary>
    void LiveTick()
    {
        if (!PageTasks.IsVisible) return;
        if (!_tasks.Any(r => r.Rec.IsRunning) && !_runners.Values.Any(r => r.IsRunning)) return;
        RefreshLive(false);
    }

    void RefreshLive(bool force)
    {
        var act = (FilterAct.SelectedItem as ComboBoxItem)?.Content as string ?? "全部活动";
        var state = (FilterState.SelectedItem as ComboBoxItem)?.Content as string ?? "全部状态";

        var all = TaskStore.LoadAll().OrderByDescending(r => r.Def.CreatedAt).ToList();
        var shown = all.Where(r =>
            (act == "全部活动" || (act.EndsWith("AC100002") && r.Def.Activity == "AC100002") || (act.EndsWith("AC100005") && r.Def.Activity == "AC100005")) &&
            (state == "全部状态" || r.State == state)).ToList();

        bool sameShape = !force && shown.Count == _tasks.Count
            && shown.Select((r, i) => r.Def.Id == _tasks[i].Rec.Def.Id).All(x => x);
        if (sameShape)
        {
            for (int i = 0; i < shown.Count; i++) _tasks[i].Update(shown[i]);
        }
        else
        {
            _tasks.Clear();
            foreach (var r in shown) _tasks.Add(new TaskRow(r));
        }
        EmptyHint.IsVisible = shown.Count == 0;
        int running = all.Count(r => r.IsRunning);
        Summary.Text = "运行 " + running + " · 显示 " + shown.Count + " / 共 " + all.Count + " 个任务";
    }

    void OnRefresh(object? sender, RoutedEventArgs e) => Refresh();

    async void OnNewTask(object? sender, RoutedEventArgs e)
    {
        var w = new NewTaskWindow();
        var def = await w.ShowDialog<TaskDef?>(this);
        if (def == null) return;
        def.Id = DateTime.Now.ToString("MMddHHmmss") + "-" + Random.Shared.Next(100, 999);
        def.CreatedAt = DateTime.Now;
        if (def.UserUid == 0) def.UserUid = AppCtx.Uid;
        TaskStore.Save(new TaskRecord { Def = def });
        Refresh();
    }

    void OnStopAll(object? sender, RoutedEventArgs e)
    {
        foreach (var r in _runners.Values) r.Stop();
        foreach (var row in _tasks.Where(r => r.Rec.IsRunning))
        {
            row.Rec.State = TaskStates.Stopped;
            row.Rec.FailReason = "用户取消";
            TaskStore.Save(row.Rec);
        }
        Refresh();
    }

    async void OnStartStop(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not TaskRow row) return;
        if (row.Rec.IsRunning)
        {
            StopTask(row.Rec);
            return;
        }
        var err = StartTask(row.Rec);
        if (err != null) await MessageBox("无法启动", err);
        Refresh();
    }

    /// <summary>停止任务（任务详情页也走这里，保证只有一个运行器）。</summary>
    public bool StopTask(TaskRecord rec)
    {
        if (_runners.TryGetValue(rec.Def.Id, out var runner)) { runner.Stop(); return true; }
        return false;
    }

    /// <summary>启动任务；返回 null 表示已启动，否则是给用户看的提示。</summary>
    public string? StartTask(TaskRecord rec)
    {
        if (_runners.TryGetValue(rec.Def.Id, out var running) && running.IsRunning)
            return "这个任务已经在运行了。";
        if (!AppCtx.Logged) return "还没有登录账号：请到「账号」页扫码或短信登录。";
        if (rec.Def.UserUid != 0 && rec.Def.UserUid != AppCtx.Uid)
            return "账号不匹配：该任务属于 uid " + rec.Def.UserUid + "，当前 uid " + AppCtx.Uid;

        // 先在 UI 线程把“运行中”记下来并落盘：列表/详情立刻看到运行中，不用等后台线程调度
        rec.State = TaskStates.Running;
        rec.StartedAt = DateTime.Now;
        rec.EndedAt = null;
        rec.LastError = "";
        rec.FailReason = "";
        TaskStore.Save(rec);

        var run = new TaskRunner(AppCtx.Api, rec);
        _runners[rec.Def.Id] = run;
        Refresh();

        _ = Task.Run(async () =>
        {
            try
            {
                await run.RunAsync(AppCtx.Token, AppCtx.Sid, AppCtx.Uid, AppCtx.Cfg.categoryPriority,
                    line => TaskStore.Log(rec.Def.Id, line),
                    () => TaskStore.Save(rec));
            }
            catch (Exception ex)
            {
                TaskStore.Log(rec.Def.Id, "[异常] " + ex.Message);
                rec.State = TaskStates.Failed;
                rec.FailReason = "异常";
            }
            finally
            {
                TaskStore.Save(rec);
                Dispatcher.UIThread.Post(Refresh);
            }
        });
        return null;
    }

    async void OnDetail(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not TaskRow row) return;
        var w = new TaskDetailWindow(row.Rec);
        await w.ShowDialog(this);
        Refresh();
    }

    async void OnDelete(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not TaskRow row) return;
        if (!await Confirm("删除任务", "确定删除「" + row.Title + "」？日志会一并删除。")) return;
        if (_runners.TryGetValue(row.Rec.Def.Id, out var r)) r.Stop();
        TaskStore.Delete(row.Rec.Def.Id);
        Refresh();
    }

    // ---------- 账号 ----------
    public void RefreshAccounts()
    {
        _accounts.Clear();
        foreach (var a in AccountStore.LoadAll()) _accounts.Add(new AccountRow(a));
        AccSummary.Text = _accounts.Count + " 个账号" + (AppCtx.Logged ? " · 当前 uid " + AppCtx.Uid : " · 未登录");
    }

    void OnRefreshAccounts(object? sender, RoutedEventArgs e) => RefreshAccounts();

    async void OnQrLogin(object? sender, RoutedEventArgs e)
    {
        var w = new QrWindow();
        await w.ShowDialog(this);
        AppCtx.ReloadAccount();
        RefreshAccounts();
    }

    async void OnSmsLogin(object? sender, RoutedEventArgs e)
    {
        var w = new SmsLoginWindow();
        await w.ShowDialog(this);
        AppCtx.ReloadAccount();
        RefreshAccounts();
    }

    async void OnDeleteAccount(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is not AccountRow row) return;
        if (!await Confirm("删除账号", "确定删除「" + row.Name + "」的登录态？")) return;
        AccountStore.Delete(row.Acc.Uid);
        AppCtx.ReloadAccount();
        RefreshAccounts();
    }

    // ---------- 设置 ----------
    void LoadSettings()
    {
        var d = AppCtx.Cfg.taskDefaults;
        IntervalBox.Text = d.intervalMs.ToString();
        MinutesBox.Text = d.maxMinutes.ToString();
        DryToggle.IsChecked = d.dryRun;
        UpdateDataText();
    }

    void UpdateDataText()
    {
        int icons = 0;
        try { if (System.IO.Directory.Exists(ImageStore.CacheDir)) icons = System.IO.Directory.GetFiles(ImageStore.CacheDir, "*.img").Length; } catch { }
        int skins = SkinCatalog.Items.Select(i => i.Name).Distinct().Count();
        DataText.Text = "饰品目录 " + skins + " 款 · 任务 " + TaskStore.LoadAll().Count
            + " 个 · 图片缓存 " + icons + " 张";
    }

    void OnSaveDefaults(object? sender, RoutedEventArgs e)
    {
        if (int.TryParse(IntervalBox.Text?.Trim(), out int interval) && interval >= 800) AppCtx.Cfg.taskDefaults.intervalMs = interval;
        if (int.TryParse(MinutesBox.Text?.Trim(), out int minutes) && minutes >= 1) AppCtx.Cfg.taskDefaults.maxMinutes = minutes;
        AppCtx.Cfg.taskDefaults.dryRun = DryToggle.IsChecked == true;
        AppCtx.Cfg.Save(Paths.Root);
        DataText.Text += " · 已保存";
    }

    void OnTestNotify(object? sender, RoutedEventArgs e)
    {
        DesktopNotify.Show("测试通知",
            "悠悠有品免费租狙击助手 · 通知正常，锁单成功时会这样提醒你",
            line => NotifyHint.Text = line,
            () => Activate());
        if (string.IsNullOrEmpty(NotifyHint.Text)) NotifyHint.Text = "已发送，看看右下角";
    }

    void OnOpenDir(object? sender, RoutedEventArgs e)
    {
        if (!ShellOpen.OpenFolder(Paths.Root))
            _ = MessageBox("无法打开目录", "路径：\n" + Paths.Root);
    }

    void OnClearCache(object? sender, RoutedEventArgs e)
    {
        int n = 0;
        try
        {
            if (System.IO.Directory.Exists(ImageStore.CacheDir))
                foreach (var f in System.IO.Directory.GetFiles(ImageStore.CacheDir, "*.img"))
                    try { System.IO.File.Delete(f); n++; } catch { }
        }
        catch { }
        UpdateDataText();
        DataText.Text += " · 已清理 " + n + " 张";
    }

    // ---------- 对话框 ----------
    async Task MessageBox(string title, string text)
    {
        var w = new Window
        {
            Title = title, Width = 420, SizeToContent = SizeToContent.Height,
            Background = Brush.Parse("#171A20"), WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var ok = new Button { Content = "知道了", HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        ok.Click += (_, __) => w.Close();
        w.Content = new StackPanel
        {
            Margin = new Thickness(20), Spacing = 8,
            Children =
            {
                new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 15 },
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 },
                ok,
            },
        };
        await w.ShowDialog(this);
    }

    async Task<bool> Confirm(string title, string text)
    {
        bool result = false;
        var w = new Window
        {
            Title = title, Width = 420, SizeToContent = SizeToContent.Height,
            Background = Brush.Parse("#171A20"), WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var yes = new Button { Content = "删除", Width = 90 };
        var no = new Button { Content = "取消", Width = 90, Margin = new Thickness(8, 0, 0, 0) };
        yes.Click += (_, __) => { result = true; w.Close(); };
        no.Click += (_, __) => w.Close();
        w.Content = new StackPanel
        {
            Margin = new Thickness(20), Spacing = 10,
            Children =
            {
                new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 15 },
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 },
                new StackPanel
                {
                    Orientation = global::Avalonia.Layout.Orientation.Horizontal,
                    HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right,
                    Children = { yes, no },
                },
            },
        };
        await w.ShowDialog(this);
        return result;
    }
}