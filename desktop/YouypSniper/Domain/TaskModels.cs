using System;
using System.Collections.Generic;
using System.Linq;

namespace YouypSniper.Domain;

/// <summary>一个狙击任务的配置（可持久化）。</summary>
public sealed class TaskDef
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    /// <summary>创建该任务时的登录用户（token 可能过期/换号，任务仍记住归属）。</summary>
    public long UserUid { get; set; }
    public string UserName { get; set; } = "";
    public string Activity { get; set; } = "AC100002";
    public List<WishItem> Wish { get; set; } = new();
    public int IntervalMs { get; set; } = 5000;
    /// <summary>保留字段（旧 json 兼容）。业务上固定锁 1 单即结束：一个资格只对应一单。</summary>
    public int MaxOrders { get; set; } = 1;
    /// <summary>最长运行时长（分钟）。</summary>
    public int MaxMinutes { get; set; } = 120;
    public bool DryRun { get; set; } = true;
    public string BarkUrl { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>任务运行态与统计（随任务一起存盘）。</summary>
public sealed class TaskRecord
{
    public TaskDef Def { get; set; } = new();

    /// <summary>待运行 / 运行中 / 已停止 / 已完成 / 已失败</summary>
    public string State { get; set; } = "待运行";
    public int Polls { get; set; }
    public int Hits { get; set; }
    public int Orders { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public string LastError { get; set; } = "";
    public string LastHit { get; set; } = "";

    public bool IsRunning => State == "运行中";
    public string ActivityText => Def.Activity == "AC100005" ? "AC100005 再领一单" : "AC100002 免费领一单";
    public string UserText => (Def.UserName.Length > 0 ? Def.UserName : "uid") + " " + Def.UserUid;
    public string CreatedText => Def.CreatedAt.ToString("yyyy-MM-dd HH:mm");
    public string WishText => string.Join("、", Def.Wish.Select(w =>
        (w.IsWeapon ? w.Name + "[整把]" : w.Name) + "(" + string.Join("/", w.Wears) + ")"));
    public string MetaText =>
        Def.Wish.Count + " 款饰品 · 间隔 " + (Def.IntervalMs / 1000.0).ToString("0.#") + "s"
        + " · 锁 1 单即止 / " + Def.MaxMinutes + " 分钟上限"
        + (Def.DryRun ? " · 干跑" : "");
    public string StatsText => "轮询 " + Polls + " · 命中 " + Hits + " · 下单 " + Orders;
    public string TimeText =>
        (StartedAt?.ToString("MM-dd HH:mm") ?? Def.CreatedAt.ToString("MM-dd HH:mm"))
        + " → " + (EndedAt?.ToString("HH:mm") ?? (IsRunning ? "进行中" : "-"));
}

public static class TaskStates
{
    public const string Pending = "待运行";
    public const string Running = "运行中";
    public const string Stopped = "已停止";
    public const string Done = "已完成";
    public const string Failed = "已失败";
}
