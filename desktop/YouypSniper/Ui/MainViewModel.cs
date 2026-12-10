using System.Collections.ObjectModel;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YouypSniper.Domain;
using System;
using System.IO;
using System.Linq;

namespace YouypSniper.Ui;

public sealed class ActLabel
{
    public string Code { get; }
    public string Label { get; }
    public ActLabel(string code, string label) { Code = code; Label = label; }
}

public sealed class WearFlag : ObservableObject
{
    public string Name { get; }
    private bool _checked;
    public bool IsChecked { get => _checked; set => Set(ref _checked, value); }
    public WearFlag(string name, bool isChecked) { Name = name; _checked = isChecked; }
}

public sealed class ZoneItemVm : ObservableObject
{
    public long TemplateId { get; init; }
    public string Name { get; init; } = "";
    public string Wear { get; init; } = "";
    public string BaseName { get; init; } = "";
    public string PriceText { get; init; } = "";
    public string SubText { get; init; } = "";
    public Brush WearBrush { get; init; } = Brushes.Gray;
    public Visibility StarVisibility { get; init; } = Visibility.Collapsed;
    private ImageSource? _icon;
    public ImageSource? Icon { get => _icon; set => Set(ref _icon, value); }
}

public sealed class WishItemVm : ObservableObject
{
    public WishItemVm(WishItem w)
    {
        Name = w.Name;
        Wears = w.Wears.ToList();
    }

    public string Name { get; }
    public List<string> Wears { get; private set; }
    public string Display => Wears.Count == 0 ? Name : Name + " · " + string.Join("/", Wears);

    public void UpdateWears(List<string> wears)
    {
        Wears = wears.Where(x => x.Length > 0).Distinct().ToList();
        Raise(nameof(Display));
    }

    public override string ToString() => Display;
}

public sealed class AccountVm : ObservableObject
{
    public AccountVm(Account rec) => Rec = rec;

    public Account Rec { get; }
    public string DisplayName => Rec.DisplayName;
    public string UidText => "uid " + Rec.Uid;
    public string ExpText => Rec.ExpText;
    public string ValidText => Rec.IsValid ? "有效" : (Rec.IsExpired ? "已过期" : "无效");

    public System.Windows.Media.Brush StateBrush
    {
        get
        {
            var c = Rec.IsValid ? System.Windows.Media.Color.FromRgb(0x2E, 0x9E, 0x52)
                                : System.Windows.Media.Color.FromRgb(0xC0, 0x3A, 0x3A);
            var b = new System.Windows.Media.SolidColorBrush(c);
            b.Freeze();
            return b;
        }
    }
}

public sealed class TaskVm : ObservableObject
{
    private readonly MainViewModel _owner;

    public TaskVm(TaskRecord rec, MainViewModel owner)
    {
        Rec = rec;
        _owner = owner;
    }

    public TaskRecord Rec { get; }
    public TaskRunner? Runner { get; set; }

    public string Name => string.IsNullOrWhiteSpace(Rec.Def.Name)
        ? Rec.ActivityText.Split(' ')[0] + " · " + Rec.Def.CreatedAt.ToString("MMdd HH:mm")
        : Rec.Def.Name;
    public string StateText => Rec.State;
    public string ActivityText => Rec.ActivityText;
    public string MetaText => Rec.MetaText;
    public string StatsText => Rec.StatsText;
    public string TimeText => Rec.TimeText;

    /// <summary>只有未在跑的（待运行/已停止/已失败）才允许启动。</summary>
    public bool CanStart => !Rec.IsRunning && Rec.State != TaskStates.Done;
    public bool CanStop => Rec.IsRunning;
    public bool CanDelete => !Rec.IsRunning;
    public System.Windows.Visibility StartVisibility => CanStart ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    public System.Windows.Visibility StopVisibility => CanStop ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public System.Windows.Media.Brush StateBrush => Rec.State switch
    {
        TaskStates.Running => Brush("#2E9E52"),
        TaskStates.Done => Brush("#3B7DD8"),
        TaskStates.Failed => Brush("#C03A3A"),
        TaskStates.Stopped => Brush("#6B6B6B"),
        _ => Brush("#B8860B"),
    };

    static System.Windows.Media.Brush Brush(string hex)
    {
        var b = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)
            System.Windows.Media.ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public void Refresh()
    {
        Raise(nameof(Name));
        Raise(nameof(StateText));
        Raise(nameof(StateBrush));
        Raise(nameof(ActivityText));
        Raise(nameof(MetaText));
        Raise(nameof(StatsText));
        Raise(nameof(TimeText));
        Raise(nameof(CanStart));
        Raise(nameof(CanStop));
        Raise(nameof(CanDelete));
        Raise(nameof(StartVisibility));
        Raise(nameof(StopVisibility));
    }
}

public sealed class MainViewModel : ObservableObject
{
    private readonly Dispatcher _disp;
    private readonly AppConfig _cfg;
    private readonly Api _api = new();
    private readonly string _root;

    private string _token = "", _sid = "";
    private long? _uid;

    public ObservableCollection<ActLabel> Activities { get; } = new();
    public ObservableCollection<WearFlag> Wears { get; } = new();
    public ObservableCollection<ZoneItemVm> BrowseItems { get; } = new();
    public ObservableCollection<TaskVm> Tasks { get; } = new();
    public ObservableCollection<AccountVm> Accounts { get; } = new();

    private ActLabel? _selectedActivity;
    private string _qualText = "未查询";
    private string _tokenText = "未登录";
    private readonly ObservableCollection<WishItemVm> _selectedSkins = new();
    private bool _dry = true;
    private string _intervalText = "5000";
    private string _barkText = "";
    private string _statusText = "就绪";
    private string _logText = "";
    private ZoneItemVm? _selectedBrowse;
    private CancellationTokenSource? _cts;

    public RelayCommand CmdRefreshQual { get; }
    public RelayCommand CmdBrowse { get; }
    public RelayCommand CmdQrLogin { get; }
    public RelayCommand CmdSmsLogin { get; }
    public RelayCommand CmdSaveCfg { get; }
    public RelayCommand CmdStart { get; }
    public RelayCommand CmdStop { get; }
    public RelayCommand CmdAddWatch { get; }
    public RelayCommand CmdOpenPicker { get; }
    public RelayCommand<WishItemVm> CmdRemoveSkin { get; }
    public RelayCommand<WishItemVm> CmdEditWears { get; }
    public RelayCommand CmdNewTask { get; }
    public RelayCommand CmdRefreshTasks { get; }
    public RelayCommand CmdStopAll { get; }
    public RelayCommand<TaskVm> CmdOpenTask { get; }
    public RelayCommand<TaskVm> CmdStartTask { get; }
    public RelayCommand<TaskVm> CmdStopTask { get; }
    public RelayCommand<TaskVm> CmdDeleteTask { get; }
    public RelayCommand CmdAddAccountQr { get; }
    public RelayCommand CmdAddAccountSms { get; }
    public RelayCommand<AccountVm> CmdDeleteAccount { get; }
    public RelayCommand CmdRefreshAccounts { get; }
    public RelayCommand CmdSaveDefaults { get; }
    public RelayCommand CmdOpenDataDir { get; }
    public RelayCommand CmdClearIconCache { get; }
    public RelayCommand<ZoneItemVm> CmdAddItem { get; }
    public bool DemoPicker { get; set; }

    static readonly HttpClient IconHttp = new() { Timeout = TimeSpan.FromSeconds(10) };

    public MainViewModel()
    {
        _disp = Application.Current.Dispatcher;
        _root = Paths.Root;
        _cfg = AppConfig.Load(_root);
        _api.Log = Log;

        Activities.Add(new ActLabel("AC100002", "AC100002 免费领一单"));
        Activities.Add(new ActLabel("AC100005", "AC100005 再领一单"));
        Activities.Add(new ActLabel("newUser", "newUser 新用户专区"));
        _selectedActivity = Activities.FirstOrDefault(a => a.Code == _cfg.activity.@default) ?? Activities[0];

        foreach (var w in _cfg.match.ToWishList()) _selectedSkins.Add(new WishItemVm(w));
        RaiseWatching();
        foreach (var w in new[] { "崭新出厂", "略有磨损", "久经沙场", "破损不堪", "战痕累累" })
            Wears.Add(new WearFlag(w, _cfg.match.wears.Contains(w)));
        _intervalText = _cfg.poll.intervalMs.ToString();
        _barkText = _cfg.notify.barkUrl ?? "";

        CmdRefreshQual = new RelayCommand(RefreshQualAsync);
        CmdBrowse = new RelayCommand(BrowseAsync);
        CmdQrLogin = new RelayCommand(QrLoginAsync);
        CmdSmsLogin = new RelayCommand(SmsLoginAsync);
        CmdSaveCfg = new RelayCommand(SaveCfgAsync);
        CmdStart = new RelayCommand(StartAsync);
        CmdStop = new RelayCommand(StopAsync);
        CmdAddWatch = new RelayCommand(AddSelectedToWatch);
        CmdOpenPicker = new RelayCommand(OpenPickerAsync);
        CmdNewTask = new RelayCommand(NewTaskAsync);
        CmdRefreshTasks = new RelayCommand(() => { LoadTasks(); return Task.CompletedTask; });
        CmdStopAll = new RelayCommand(() =>
        {
            foreach (var t in Tasks) t.Runner?.Stop();
            return Task.CompletedTask;
        });
        CmdOpenTask = new RelayCommand<TaskVm>(t => { if (t != null) TaskDetailWindow.Show(t); });
        CmdStartTask = new RelayCommand<TaskVm>(t => { if (t != null) _ = StartTaskAsync(t); });
        CmdStopTask = new RelayCommand<TaskVm>(t => t?.Runner?.Stop());
        CmdAddAccountQr = new RelayCommand(QrLoginAsync);
        CmdAddAccountSms = new RelayCommand(SmsLoginAsync);
        CmdDeleteAccount = new RelayCommand<AccountVm>(a =>
        {
            if (a == null) return;
            if (MessageBox.Show("删除账号「" + a.DisplayName + "」？", "确认",
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            AccountStore.Delete(a.Rec.Uid);
            LoadAccounts();
            LoadToken();
            Log("已删除账号: " + a.DisplayName);
        });
        CmdRefreshAccounts = new RelayCommand(() => { LoadAccounts(); return Task.CompletedTask; });
        CmdSaveDefaults = new RelayCommand(() =>
        {
            try
            {
                _cfg.taskDefaults.intervalMs = int.TryParse(DefaultIntervalText, out var iv) ? Math.Max(2000, iv) : 2500;
                _cfg.taskDefaults.maxOrders = 1;
                _cfg.taskDefaults.maxMinutes = int.TryParse(DefaultMaxMinutesText, out var mm) ? Math.Max(1, mm) : 30;
                _cfg.taskDefaults.dryRun = DefaultDryRun;
                _cfg.Save(Paths.Root);
                Log("已保存默认任务参数：" + _cfg.taskDefaults.intervalMs + "ms / 上限 " + _cfg.taskDefaults.maxOrders
                    + " 单 / " + _cfg.taskDefaults.maxMinutes + " 分钟 / " + (_cfg.taskDefaults.dryRun ? "干跑" : "实弹"));
            }
            catch (Exception ex) { Log("保存失败: " + ex.Message); }
            return Task.CompletedTask;
        });
        CmdOpenDataDir = new RelayCommand(() =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Paths.Root) { UseShellExecute = true }); }
            catch (Exception ex) { Log("打开目录失败: " + ex.Message); }
            return Task.CompletedTask;
        });
        CmdClearIconCache = new RelayCommand(() =>
        {
            int removed = 0;
            try
            {
                if (Directory.Exists(ImageStore.CacheDir))
                    foreach (var f in Directory.GetFiles(ImageStore.CacheDir, "*.img"))
                    {
                        try { File.Delete(f); removed++; } catch { }
                    }
            }
            catch { }
            Log("已清理图片缓存 " + removed + " 张（下次打开会重新加载）");
            RaiseDataStats();
            return Task.CompletedTask;
        });
        CmdDeleteTask = new RelayCommand<TaskVm>(t =>
        {
            if (t == null) return;
            if (t.Rec.IsRunning) { Log("任务运行中，先停止再删除"); return; }
            if (MessageBox.Show("删除任务「" + t.Name + "」？日志也会一并删除。", "确认",
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            TaskStore.Delete(t.Rec.Def.Id);
            Tasks.Remove(t);
            RaiseTaskSummary();
            Log("已删除任务: " + t.Name);
        });
        CmdEditWears = new RelayCommand<WishItemVm>(item =>
        {
            if (item == null) return;
            var owner = Application.Current.MainWindow;
            var wears = WearDialog.Show(owner, item.Name, item.Wears);
            if (wears == null) return;
            item.UpdateWears(wears);
            Log("已设置磨损: " + item.Display);
        });
        CmdRemoveSkin = new RelayCommand<WishItemVm>(item =>
        {
            if (item != null && _selectedSkins.Remove(item)) { Log("已移除监控: " + item.Name); RaiseWatching(); }
        });
        CmdAddItem = new RelayCommand<ZoneItemVm>(vm =>
        {
            if (vm == null) return;
            string baseName = vm.BaseName.Length > 0 ? vm.BaseName : Poll.BaseOfName(vm.Name);
            if (_selectedSkins.Any(x => x.Name == baseName)) { Log("已在监控中: " + baseName); return; }
            _selectedSkins.Add(new WishItemVm(new WishItem { Name = baseName, Wears = new List<string>(Poll.AllWears) }));
            RaiseWatching();
            Log("已加入监控: " + baseName + "（默认接受全部磨损，可在选择窗调整）");
        });

        LoadToken();
        _ = RefreshQualAsync();
    }

    public ActLabel? SelectedActivity { get => _selectedActivity; set => Set(ref _selectedActivity, value); }
    public string QualText { get => _qualText; set => Set(ref _qualText, value); }
    public string TokenText { get => _tokenText; set => Set(ref _tokenText, value); }
    public ObservableCollection<WishItemVm> SelectedSkins => _selectedSkins;
    public bool DryRun { get => _dry; set => Set(ref _dry, value); }
    public string IntervalText { get => _intervalText; set => Set(ref _intervalText, value); }
    public string BarkText { get => _barkText; set => Set(ref _barkText, value); }
    public string StatusText { get => _statusText; set => Set(ref _statusText, value); }
    public string LogText { get => _logText; private set => Set(ref _logText, value); }
    public ZoneItemVm? SelectedBrowse { get => _selectedBrowse; set => Set(ref _selectedBrowse, value); }
    private string _taskSummary = "0", _taskSummarySub = "";

    public string DefaultIntervalText
    {
        get => _cfg.taskDefaults.intervalMs.ToString();
        set { if (int.TryParse(value, out var v)) _cfg.taskDefaults.intervalMs = v; Raise(); }
    }
    public string DefaultMaxOrdersText
    {
        get => _cfg.taskDefaults.maxOrders.ToString();
        set { if (int.TryParse(value, out var v)) _cfg.taskDefaults.maxOrders = v; Raise(); }
    }
    public string DefaultMaxMinutesText
    {
        get => _cfg.taskDefaults.maxMinutes.ToString();
        set { if (int.TryParse(value, out var v)) _cfg.taskDefaults.maxMinutes = v; Raise(); }
    }
    public bool DesktopNotifyEnabled
    {
        get => _cfg.notify.desktop;
        set { _cfg.notify.desktop = value; DesktopNotify.Enabled = value; Raise(); }
    }

    public bool DefaultDryRun
    {
        get => _cfg.taskDefaults.dryRun;
        set { _cfg.taskDefaults.dryRun = value; Raise(); }
    }

    private string _dataStats = "";
    public string DataStats { get => _dataStats; private set => Set(ref _dataStats, value); }

    private void RaiseDataStats()
    {
        int icons = 0;
        try { if (Directory.Exists(ImageStore.CacheDir)) icons = Directory.GetFiles(ImageStore.CacheDir, "*.img").Length; } catch { }
        int catalog = SkinCatalog.EnsureLoaded(Paths.Root) ? SkinCatalog.Items.Count : 0;
        DataStats = "饰品目录 " + catalog + " 款 · 任务 " + Tasks.Count + " 个 · 图片缓存 " + icons + " 张";
    }
    public string TaskSummary { get => _taskSummary; private set => Set(ref _taskSummary, value); }
    public string TaskSummarySub { get => _taskSummarySub; private set => Set(ref _taskSummarySub, value); }
    private string _qualBig = "-", _qualAmount = "", _tokenUid = "-", _tokenExpShort = "";
    public string QualBig { get => _qualBig; set => Set(ref _qualBig, value); }
    public string QualAmount { get => _qualAmount; set => Set(ref _qualAmount, value); }
    public string TokenUid { get => _tokenUid; set => Set(ref _tokenUid, value); }
    public string TokenExpShort { get => _tokenExpShort; set => Set(ref _tokenExpShort, value); }
    public int WatchingCount => _selectedSkins.Count;

    /// <summary>构建时间戳：用来一眼区分新旧二进制（避免跑了旧版还以为是 bug）。</summary>
    public string BuildStamp { get; } =
        "构建 " + File.GetLastWriteTime(typeof(MainViewModel).Assembly.Location).ToString("MMdd HH:mm");
    private void RaiseWatching() => Raise(nameof(WatchingCount));

    private void Log(string s)
    {
        if (!_disp.CheckAccess()) { _disp.InvokeAsync(() => Log(s)); return; }
        _logText = _logText + "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + "\n";
        if (_logText.Length > 100000) _logText = _logText[^60000..];
        Raise(nameof(LogText));
    }

    private void LoadToken()
    {
        try
        {
            var newest = AccountStore.Newest(AccountStore.EnsureMigration(_cfg.TokenPath));
            _token = newest?.Token ?? "";
            _sid = File.Exists(_cfg.SidPath) ? File.ReadAllText(_cfg.SidPath).Trim() : "";
            if (_sid.Length != 32)
            {
                _sid = Crypto.RandHex(32);
                Log("sid 缺失/不合法，已生成新设备号: " + _sid);
            }
            if (_token.Length > 0)
            {
                var jwt = Api.DecodeJwt(_token);
                _uid = jwt?.Id;
                if (_uid != null)
                {
                    var exp = jwt?.Exp;
                    string expText = exp == null ? "未知有效期"
                        : DateTimeOffset.FromUnixTimeSeconds(exp.Value).ToLocalTime().ToString("MM-dd HH:mm") + " 过期";
                    TokenText = "uid=" + _uid + " " + expText;
                    TokenUid = _uid?.ToString() ?? "-";
                    TokenExpShort = expText;
                }
                else TokenText = "token 无法解析（请重新登录）";
            }
            else TokenText = "未登录";
        }
        catch (Exception ex) { TokenText = "读取身份失败: " + ex.Message; }
    }

    private void SaveToken(string token)
    {
        var acc = AccountStore.SaveToken(token);
        if (acc == null) { Log("token 无法解析，未保存（不是有效 JWT）"); return; }
        Log("账号已保存: " + acc.DisplayName + "（" + acc.ExpText + "）");
        LoadToken();
        LoadAccounts();
        _ = RefreshQualAsync();
    }

    public void InitTasks()
    {
        LoadTasks();
        LoadAccounts();
        RaiseDataStats();
    }

    private void LoadTasks()
    {
        Tasks.Clear();
        foreach (var r in TaskStore.LoadAll()) Tasks.Add(new TaskVm(r, this));
        RaiseTaskSummary();
    }

    private void LoadAccounts()
    {
        var list = AccountStore.EnsureMigration(_cfg.TokenPath);
        Accounts.Clear();
        foreach (var a in list) Accounts.Add(new AccountVm(a));
        Raise(nameof(AccountSummary));
        Raise(nameof(AccountSummaryBig));
        Raise(nameof(AccountSummarySub));
    }

    public string AccountSummary => Accounts.Count == 0 ? "未添加账号" : Accounts.Count + " 个账号";

    public bool HasRunning => Tasks.Any(t => t.Rec.IsRunning);
    public System.Windows.Visibility StopAllVisibility => HasRunning ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    public string AccountSummaryBig => Accounts.Count.ToString();
    public string AccountSummarySub => Accounts.Count == 0
        ? "未添加账号"
        : Accounts[0].DisplayName + (Accounts[0].Rec.IsValid ? " · 有效" : " · 已过期");

    private void RaiseTaskSummary()
    {
        int running = Tasks.Count(t => t.Rec.IsRunning);
        int done = Tasks.Count(t => t.Rec.State == TaskStates.Done);
        int failed = Tasks.Count(t => t.Rec.State == TaskStates.Failed);
        TaskSummary = running.ToString();
        TaskSummarySub = "运行 " + running + " · 完成 " + done + " · 失败 " + failed + " · 共 " + Tasks.Count + " 个任务";
        Raise(nameof(HasRunning));
        Raise(nameof(StopAllVisibility));
    }

    private async Task NewTaskAsync()
    {
        var owner = Application.Current.MainWindow;
        var def = NewTaskWindow.Show(owner, _api, _sid, "AC100002", _cfg.taskDefaults);
        if (def == null) return;
        var rec = new TaskRecord { Def = def, State = TaskStates.Pending };
        TaskStore.Save(rec);
        Tasks.Insert(0, new TaskVm(rec, this));
        RaiseTaskSummary();
        Log("已创建任务: " + def.Name + "（" + def.Activity + "，" + def.Wish.Count + " 款）");
        ShowPageRequest?.Invoke(1);
    }

    public Action<int>? ShowPageRequest { get; set; }

    private async Task StartTaskAsync(TaskVm vm)
    {
        if (vm.Rec.IsRunning) { Log("任务已在运行"); return; }
        var acc = AccountStore.LoadAll().FirstOrDefault(a => a.Uid == vm.Rec.Def.UserUid);
        if (acc == null) { Log("任务所属账号不存在，请到「用户」页重新登录"); return; }
        if (!acc.IsValid)
        {
            vm.Rec.State = TaskStates.Failed;
            vm.Rec.LastError = "账号 token 已失效";
            TaskStore.Save(vm.Rec);
            vm.Refresh();
            Log("账号 " + acc.DisplayName + " 的 token 已失效，无法启动任务");
            return;
        }
        var runner = new TaskRunner(_api, vm.Rec);
        vm.Runner = runner;
        vm.Refresh();
        RaiseTaskSummary();
        string token = acc.Token, sid = _sid;
        long uid = acc.Uid;
        await Task.Run(async () =>
        {
            await runner.RunAsync(token, sid, uid, _cfg.categoryPriority,
                line => { TaskStore.Log(vm.Rec.Def.Id, line); Log("[" + vm.Name + "] " + line); },
                () => { TaskStore.Save(vm.Rec); _disp.InvokeAsync(() => { vm.Refresh(); RaiseTaskSummary(); }); });
        });
        TaskStore.Save(vm.Rec);
        vm.Refresh();
        RaiseTaskSummary();
    }

    private async Task RefreshQualAsync()
    {
        if (_token.Length == 0) { Log("未登录，先扫码或短信登录"); return; }
        var headers = Api.AppHeaders(_token, _sid);
        var detail = await Activity.DetailAsync(_api, SelectedActivity?.Code ?? "AC100002", headers);
        int code = Api.CodeOf(detail);
        if (code == 0)
        {
            var q = Activity.QualificationOf(detail);
            QualText = "已领取=" + q.Received + " 剩余资格=" + q.Nums + " 券额=" + q.Amount;
            QualBig = q.Nums.ToString();
            QualAmount = "券额 " + q.Amount + " · 已领 " + q.Received;
            Log("资格: " + QualText);
            if (q.Nums <= 0) Log("  本周资格为 0（周一 0 点发放）；可切 AC100005 试试");
        }
        else
        {
            QualText = "查询失败 code=" + code;
            if (code == 84101)
            {
                Log("token 已失效(84101)，请重新扫码/短信登录");
                TokenText = "token 失效，请重新登录";
            }
            else Log("资格查询失败: " + Api.MsgOf(detail));
        }
    }

    /// <summary>演示用专区条目（覆盖多武器/磨损/品质/★/StatTrak，供筛选验收）。</summary>
    public static List<Poll.ZoneItem> DemoZoneItems()
    {
        var raw = new (string name, string wear, string rarity, string price)[]
        {
            ("AK-47 | 抽象派 1337 (略有磨损)", "略有磨损", "保密", "0"),
            ("AK-47 | 二西莫夫 (久经沙场)", "久经沙场", "保密", "0"),
            ("AK-47 | 红线 (略有磨损)", "略有磨损", "军规级", "0"),
            ("M4A1消音版 | 印花集 (久经沙场)", "久经沙场", "保密", "0"),
            ("M4A4 | 咆哮 (崭新出厂)", "崭新出厂", "违禁", "0"),
            ("熊刀（★） | 森林 DDPAT (略有磨损)", "略有磨损", "隐秘", "0"),
            ("专业手套（★） | 黑皮书 (略有磨损)", "略有磨损", "隐秘", "0"),
            ("StatTrak™ AK-47 | 表面淬火 (崭新出厂)", "崭新出厂", "保密", "0"),
            ("沙漠之鹰 | 印花集 (久经沙场)", "久经沙场", "受限", "0"),
            ("StatTrak™ M4A4 | 咆哮 (略有磨损)", "略有磨损", "违禁", "0"),
            ("AWP | 二西莫夫 (战痕累累)", "战痕累累", "保密", "0"),
            ("格洛克 18 型 | 渐变之色 (破损不堪)", "破损不堪", "受限", "0"),
        };
        var list = new List<Poll.ZoneItem>();
        long id = 90000;
        foreach (var r in raw) list.Add(new Poll.ZoneItem(id++, r.name, r.wear, null, r.price, r.rarity));
        return list;
    }

    /// <summary>演示数据：离线填充浏览卡片，用于布局验收。</summary>
    public void LoadDemoItems()
    {
        BrowseItems.Clear();
        var demo = new (string name, string wear, string price, string rarity)[]
        {
            ("M4A1消音版 | 印花集 (久经沙场)", "久经沙场", "免费租", "保密"),
            ("M4A1消音版 | 北方森林 (战痕累累)", "战痕累累", "免费租", "军规级"),
            ("专业手套（★） | 黑皮书 (略有磨损)", "略有磨损", "免费租", "隐秘"),
            ("熊刀（★） | 森林 DDPAT (略有磨损)", "略有磨损", "免费租", "隐秘"),
            ("驾驶手套（★） | 美洲豹女王 (略有磨损)", "略有磨损", "免费租", "隐秘"),
            ("AK-47 | 抽象派 1337 (略有磨损)", "略有磨损", "免费租", "保密"),
            ("新星 | 松石流彩 (久经沙场)", "久经沙场", "免费租", "受限"),
            ("摩托手套（★） | 嘭！ (久经沙场)", "久经沙场", "免费租", "隐秘"),
        };
        foreach (var d in demo)
        {
            BrowseItems.Add(new ZoneItemVm
            {
                TemplateId = 13000 + BrowseItems.Count,
                Name = d.name,
                Wear = d.wear,
                BaseName = Poll.BaseOfName(d.name),
                PriceText = d.price,
                SubText = d.rarity,
                WearBrush = CardVisuals.WearBrush(d.wear),
                StarVisibility = CardVisuals.IsStar(d.name) ? Visibility.Visible : Visibility.Collapsed,
                Icon = PlaceholderImage(d.name),
            });
        }
        StatusText = "演示数据 " + BrowseItems.Count + " 条（离线布局验收）";
    }

    private static ImageSource PlaceholderImage(string name)
    {
        var dv = new System.Windows.Media.DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var gray = new SolidColorBrush(Color.FromRgb(0xD8, 0xD8, 0xD8));
            dc.DrawRectangle(gray, null, new Rect(0, 0, 240, 150));
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xA0, 0xA0, 0xA0)), 6);
            dc.DrawLine(pen, new Point(50, 120), new Point(190, 40));
            var tf = new FormattedText("DEMO", System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), 22,
                new SolidColorBrush(Color.FromRgb(0x90, 0x90, 0x90)),
                System.Windows.Media.VisualTreeHelper.GetDpi(new System.Windows.Controls.Border()).PixelsPerDip);
            dc.DrawText(tf, new Point(16, 100));
        }
        var rtb = new RenderTargetBitmap(240, 150, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private async Task BrowseAsync()
    {
        BrowseItems.Clear();
        string act = SelectedActivity?.Code ?? "AC100002";
        var headers = Api.AppHeaders(_token, _sid);
        Log("[浏览] " + act + " 各分类前 10 条新货…");
        int total = 0;
        foreach (var cat in _cfg.categoryPriority)
        {
            var items = await Poll.ZoneListAsync(_api, act, cat, 10, headers);
            foreach (var it in items)
            {
                string price = string.IsNullOrEmpty(it.LeaseUnitPrice) || it.LeaseUnitPrice == "0"
                    ? "免费租"
                    : "¥" + it.LeaseUnitPrice + "/天起";
                var vm = new ZoneItemVm
                {
                    TemplateId = it.TemplateId,
                    Name = it.Name,
                    Wear = it.Wear,
                    BaseName = Poll.BaseOfName(it.Name),
                    PriceText = price,
                    SubText = string.IsNullOrEmpty(it.Rarity) ? "" : it.Rarity,
                    WearBrush = CardVisuals.WearBrush(it.Wear),
                    StarVisibility = CardVisuals.IsStar(it.Name) ? Visibility.Visible : Visibility.Collapsed,
                };
                BrowseItems.Add(vm);
                total++;
                if (total <= 20 && it.Icon != null) _ = LoadIconAsync(vm, it.Icon);
            }
        }
        StatusText = "浏览完成：" + total + " 条";
    }

    private async Task LoadIconAsync(ZoneItemVm vm, string url)
    {
        try
        {
            var img = await ImageStore.GetAsync(url);
            if (img == null) return;
            if (_disp.CheckAccess()) vm.Icon = img;
            else _disp.InvokeAsync(() => vm.Icon = img);
        }
        catch { }
    }

    private Task AddSelectedToWatch()
    {
        var sel = SelectedBrowse;
        if (sel == null) { Log("先在浏览列表选中一条"); return Task.CompletedTask; }
        string baseName = Poll.BaseOfName(sel.Name);
        if (!_selectedSkins.Any(x => x.Name == baseName))
        {
            _selectedSkins.Add(new WishItemVm(new WishItem { Name = baseName, Wears = new List<string>(Poll.AllWears) }));
            RaiseWatching();
        }
        Log("已加入监控: " + baseName);
        return Task.CompletedTask;
    }

    public void OpenPickerWith(string? keyword) => _ = OpenPickerAsync(keyword);

    private Task OpenPickerAsync() => OpenPickerAsync(null);

    private async Task OpenPickerAsync(string? keyword)
    {
        var headers = Api.AppHeaders(_token, _sid);
        var preset = DemoPicker ? DemoZoneItems() : null;
        var existing = _selectedSkins.Select(x => x.Name).ToHashSet();
        var win = new SkinPickerWindow(_api, headers, SelectedActivity?.Code ?? "AC100002", existing, preset, keyword)
        {
            Owner = Application.Current.MainWindow,
        };
        if (win.ShowDialog() != true) return;
        int added = 0, updated = 0;
        foreach (var w in win.Picked)
        {
            var cur = _selectedSkins.FirstOrDefault(x => x.Name == w.Name);
            if (cur == null) { _selectedSkins.Add(new WishItemVm(w)); added++; }
            else { cur.UpdateWears(w.Wears); updated++; }
        }
        if (added > 0 || updated > 0) { RaiseWatching(); Log("监控目标：新增 " + added + " 款，" + updated + " 款更新磨损（记得保存配置）"); }
    }

    private async Task QrLoginAsync()
    {
        Log("发起扫码登录…");
        await QrWindow.ShowAsync(_api, SaveToken);
    }

    private Task SmsLoginAsync()
    {
        var owner = Application.Current.MainWindow;
        var win = SmsLoginWindow.Create(_api, _sid);
        if (owner != null) win.Owner = owner;
        if (win.ShowDialog() == true && !string.IsNullOrEmpty(win.Token))
        {
            SaveToken(win.Token!);
            Log("短信登录成功，账号已保存");
        }
        else Log("短信登录取消/未完成");
        return Task.CompletedTask;
    }

    private Task SaveCfgAsync()
    {
        _cfg.activity.@default = SelectedActivity?.Code ?? _cfg.activity.@default;
        _cfg.match.SetWishList(_selectedSkins.Select(v => new WishItem { Name = v.Name, Wears = v.Wears.ToList() }));
        _cfg.match.wears = Wears.Where(w => w.IsChecked).Select(w => w.Name).ToList();
        _cfg.notify.barkUrl = BarkText.Trim();
        _cfg.poll.intervalMs = Math.Max(2000, int.TryParse(IntervalText.Trim(), out var iv) ? iv : 5000);
        try
        {
            _cfg.Save(_root);
            Log("配置已保存 -> " + Path.Combine(_root, "config.json"));
        }
        catch (Exception ex) { Log("配置保存失败: " + ex.Message); }
        return Task.CompletedTask;
    }

    private async Task StartAsync()
    {
        if (_cts != null) return;
        if (_uid == null) { Log("未登录，先扫码或短信登录"); return; }
        _cfg.activity.@default = SelectedActivity?.Code ?? _cfg.activity.@default;
        var wish = _selectedSkins.Select(v => new WishItem { Name = v.Name, Wears = v.Wears.ToList() }).ToList();
        if (wish.Count == 0) { Log("还没配置监控目标（总览/监控页 → 添加饰品）"); return; }

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var headers = Api.AppHeaders(_token, _sid);
        string act = _cfg.activity.@default;
        int pageSize = Math.Max(5, _cfg.poll.pageSize);
        int maxTry = Math.Max(1, _cfg.order.maxTryPerTemplate);
        string bark = BarkText.Trim();
        Log("[狙击] 开始 活动=" + act + " 干跑=" + DryRun + " 目标=" + wish.Count + " 款");
        try
        {
            while (!ct.IsCancellationRequested)
            {
                foreach (var cat in _cfg.categoryPriority)
                {
                    if (ct.IsCancellationRequested) break;
                    var items = await Poll.ZoneListAsync(_api, act, cat, pageSize, headers, ct);
                    var hit = items.FirstOrDefault(i => Poll.MatchWish(i, wish));
                    if (hit == null) continue;
                    Log("[命中 " + cat + "] " + hit.Name + " | " + hit.Wear + " | tpl=" + hit.TemplateId);
                    if (DryRun)
                    {
                        Log("  (干跑模式，不下单)");
                        StatusText = "命中(干跑)：" + hit.Name;
                        continue;
                    }
                    var res = await Order.TryOrderTemplateAsync(_api, maxTry, hit, _uid.Value, _sid, act, headers, trace: Log, ct: ct);
                    if (res.Kind == "ok" && res.Ok != null)
                    {
                        var od = res.Ok;
                        string msg = hit.Name + "（" + hit.Wear + "）订单 " + od.OrderId
                            + "，请在 30 分钟内打开 App 支付押金冻结！";
                        Log("========== 锁单成功 ==========");
                        Log("  " + msg);
                        StatusText = "锁单成功！订单 " + od.OrderId + "，30 分钟内 App 支付";
                        Notify.Beep(10, Log);
                        DesktopNotify.Show("锁单成功", hit.Name + "\n订单 " + od.OrderId + "，30 分钟内支付", Log);
                        _ = Notify.BarkAsync(bark, "悠悠有品锁单成功", msg, Log);
                        MessageBox.Show(msg, "锁单成功", MessageBoxButton.OK, MessageBoxImage.Warning);
                        _cts.Cancel();
                        return;
                    }
                    Log("  本模板未锁成(" + res.Kind + ") " + res.Detail + "，回轮询");
                }
                int iv = _cfg.poll.intervalMs;
                int jitter = iv + Random.Shared.Next(0, Math.Max(1, iv / 2));
                StatusText = "轮询中… 无命中，" + (jitter / 1000.0).ToString("0.0") + "s 后下一轮";
                await Task.Delay(jitter, ct);
            }
        }
        catch (OperationCanceledException) { Log("[狙击] 已停止"); }
        catch (Exception ex) { Log("[狙击] 异常: " + ex.Message); }
        finally
        {
            _cts.Dispose();
            _cts = null;
            StatusText = "已停止";
        }
    }

    private Task StopAsync()
    {
        if (_cts != null)
        {
            Log("[狙击] 停止请求");
            _cts.Cancel();
        }
        return Task.CompletedTask;
    }

    public void Shutdown()
    {
        DesktopNotify.Shutdown();
        ShutdownCore();
    }

    private void ShutdownCore() => _cts?.Cancel();
}
