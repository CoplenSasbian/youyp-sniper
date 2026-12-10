using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using YouypSniper.Domain;

namespace YouypSniper.Ui;

public sealed class WishCardVm
{
    public string Name { get; init; } = "";
    public string WearText { get; init; } = "";
    public string KindText { get; init; } = "";
    public System.Windows.Visibility KindVisibility { get; init; } = System.Windows.Visibility.Collapsed;
    public System.Windows.Media.ImageSource? Icon { get; init; }
}

public partial class TaskDetailWindow
{
    private readonly TaskVm _task;
    private readonly DispatcherTimer _timer;
    private readonly ObservableCollection<WishCardVm> _cards = new();

    private TaskDetailWindow(TaskVm task)
    {
        InitializeComponent();
        WindowTheme.Apply(this);
        _task = task;
        WishList.ItemsSource = _cards;
        Title = "任务详情 — " + task.Name;
        TitleText.Text = task.Name;
        Refresh();
        _ = LoadWishAsync();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => RefreshLog();
        _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    private void Refresh()
    {
        MetaText.Text = "活动 " + _task.ActivityText + " · 归属 " + _task.Rec.UserText + " · 创建 " + _task.Rec.CreatedText;
        ParamText.Text = "间隔 " + (_task.Rec.Def.IntervalMs / 1000.0).ToString("0.#") + "s"
            + " · 锁 1 单即止 / " + _task.Rec.Def.MaxMinutes + " 分钟上限"
            + (_task.Rec.Def.DryRun ? " · 干跑模式" : " · 实弹下单");
        TimeText.Text = "状态 " + _task.Rec.State + " · " + _task.Rec.TimeText
            + (_task.Rec.LastHit.Length > 0 ? " · 最近命中 " + _task.Rec.LastHit : "")
            + (_task.Rec.LastError.Length > 0 ? " · 错误 " + _task.Rec.LastError : "");
        StatsText.Text = _task.Rec.StatsText;
        bool running = _task.Rec.IsRunning;
        StartBtn.Visibility = running || _task.Rec.State == TaskStates.Done ? Visibility.Collapsed : Visibility.Visible;
        StopBtn.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        StopBtn.Margin = new Thickness(8, 0, 0, 0);
        RefreshLog();
    }

    private void RefreshLog()
    {
        string now = TaskStore.TailLog(_task.Rec.Def.Id, 300);
        if (LogBox.Text == now) return;
        LogBox.Text = now;
        LogBox.ScrollToEnd();
        Refresh();
    }

    private async Task LoadWishAsync()
    {
        _cards.Clear();
        SkinCatalog.EnsureLoaded(Paths.Root);
        foreach (var w in _task.Rec.Def.Wish)
        {
            var cat = SkinCatalog.Find(w.Name);
            System.Windows.Media.ImageSource? img = null;
            if (cat != null && cat.ImageUrl.Length > 0) img = await ImageStore.GetAsync(cat.ImageUrl);
            _cards.Add(new WishCardVm
            {
                Name = w.Name,
                WearText = w.Wears.Count == 0 ? "不限磨损" : string.Join(" / ", w.Wears),
                KindText = w.IsWeapon ? "整把武器 · 任意皮肤" : "",
                KindVisibility = w.IsWeapon ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed,
                Icon = img ?? CardVisuals.Placeholder(w.Name),
            });
        }
    }

    private void OnStart(object sender, RoutedEventArgs e)
    {
        (Application.Current.MainWindow?.DataContext as MainViewModel)?.CmdStartTask.Execute(_task);
        Refresh();
    }

    private void OnStop(object sender, RoutedEventArgs e)
    {
        (Application.Current.MainWindow?.DataContext as MainViewModel)?.CmdStopTask.Execute(_task);
        Refresh();
    }

    private void OnCloseChrome(object sender, RoutedEventArgs e) => Close();

    private void OnKeyDownDialog(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) { Close(); e.Handled = true; }
    }

    private void OnOpenLog(object sender, RoutedEventArgs e)
    {
        try
        {
            string p = Path.Combine(TaskStore.Dir, _task.Rec.Def.Id + ".log");
            if (File.Exists(p)) Process.Start(new ProcessStartInfo("notepad.exe", "\"" + p + "\"") { UseShellExecute = true });
            else MessageBox.Show("暂无日志文件");
        }
        catch (Exception ex) { MessageBox.Show("打开失败: " + ex.Message); }
    }

    public static void Show(TaskVm task) => new TaskDetailWindow(task) { Owner = Application.Current.MainWindow }.Show();
}
