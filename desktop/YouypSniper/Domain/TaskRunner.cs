using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace YouypSniper.Domain;

/// <summary>单任务执行器：按分类轮询专区 → 命中愿望清单 → （非干跑时）逐挂单锁单。</summary>
public sealed class TaskRunner
{
    private readonly Api _api;
    private readonly TaskRecord _rec;
    private CancellationTokenSource? _cts;

    public TaskRunner(Api api, TaskRecord rec)
    {
        _api = api;
        _rec = rec;
    }

    public bool IsRunning => _cts != null;

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
    }

    /// <summary>运行至停止/达成目标/超时/异常；返回结束状态。</summary>
    public async Task<string> RunAsync(string token, string sid, long uid,
        IReadOnlyList<string> categories, Action<string> log, Action progress)
    {
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var def = _rec.Def;
        _rec.State = TaskStates.Running;
        _rec.StartedAt = DateTime.Now;
        _rec.EndedAt = null;
        _rec.LastError = "";
        progress();

        if (def.UserUid != 0 && def.UserUid != uid)
        {
            _rec.State = TaskStates.Failed;
            _rec.LastError = "当前登录用户 uid=" + uid + " 与任务创建者 uid=" + def.UserUid + " 不一致";
            log("[用户不一致] " + _rec.LastError);
            progress();
            return TaskStates.Failed;
        }
        var headers = Api.AppHeaders(token, sid);
        var deadline = DateTime.Now.AddMinutes(Math.Max(1, def.MaxMinutes));
        log("任务启动：活动=" + def.Activity + " 目标=" + def.Wish.Count + " 款"
            + (def.DryRun ? "（干跑，不下单）" : "") + " 锁 1 单即止 / " + def.MaxMinutes + " 分钟上限");

        if (!def.DryRun)
        {
            log("免费租准备：查询券专区并兑换资格…");
            bool ok = await Activity.PrepareFreeRentAsync(_api, def.Activity, headers, log, ct);
            log(ok ? "免费租准备完成：券已兑换，算价应显示 0 元" : "免费租准备未成功：本次下单可能仍按原价（详见上方日志）");
        }

        try
        {
            while (!ct.IsCancellationRequested && DateTime.Now < deadline && _rec.Orders < 1)
            {
                foreach (var cat in categories)
                {
                    if (ct.IsCancellationRequested) break;
                    List<Poll.ZoneItem> items;
                    try
                    {
                        items = await Poll.ZoneListAsync(_api, def.Activity, cat, 20, headers, ct);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex)
                    {
                        _rec.LastError = ex.Message;
                        log("[轮询异常] " + ex.Message);
                        continue;
                    }
                    _rec.Polls++;
                    progress();

                    var hit = items.FirstOrDefault(i => Poll.MatchWish(i, def.Wish));
                    if (hit == null) continue;

                    _rec.Hits++;
                    _rec.LastHit = hit.Name + " | " + hit.Wear;
                    log("[命中 " + cat + "] " + hit.Name + " | " + hit.Wear + " | tpl=" + hit.TemplateId);
                    progress();

                    if (def.DryRun)
                    {
                        log("  （干跑，不下单）");
                        continue;
                    }

                    var res = await Order.TryOrderTemplateAsync(_api, 3, hit, uid, sid, def.Activity, headers, trace: log, ct: ct);
                    if (res.Kind == "ok" && res.Ok != null)
                    {
                        _rec.Orders++;
                        log("========== 锁单成功：订单 " + res.Ok.OrderId + "，30 分钟内支付 ==========");
                        progress();
                        Notify.Beep(6, log);
                        DesktopNotify.Show("锁单成功", hit.Name + "｜" + hit.Wear + "\n订单 " + res.Ok.OrderId + "，30 分钟内支付", log);
                        _ = Notify.BarkAsync(def.BarkUrl, "悠悠有品锁单成功", hit.Name + "｜" + hit.Wear + "｜订单 " + res.Ok.OrderId, log);
                        log("已锁单成功，本任务结束（一个资格一单）");
                        break;
                    }
                    else
                    {
                        log("  未锁成(" + res.Kind + ") " + res.Detail + " → 回轮询");
                    }
                }

                if (ct.IsCancellationRequested) break;
                if (DateTime.Now >= deadline)
                {
                    log("已达最长运行时长 " + def.MaxMinutes + " 分钟，任务结束");
                    break;
                }
                int iv = Math.Max(2000, def.IntervalMs);
                int wait = iv + Random.Shared.Next(0, Math.Max(1, iv / 2));
                log("本轮结束，" + (wait / 1000.0).ToString("0.0") + "s 后继续");
                await Task.Delay(wait, ct);
            }

            string state = _rec.Orders > 0 ? TaskStates.Done : TaskStates.Stopped;
            if (ct.IsCancellationRequested) state = TaskStates.Stopped;
            else if (DateTime.Now >= deadline && _rec.Orders == 0) state = TaskStates.Stopped;
            _rec.State = state;
            log("任务结束：" + state);
            if (state != TaskStates.Done && !def.DryRun)
                DesktopNotify.Show("任务结束", def.Name + "\n未抢到，已按上限停止（" + state + "）", log);
            return state;
        }
        catch (OperationCanceledException)
        {
            _rec.State = TaskStates.Stopped;
            log("任务已停止");
            return TaskStates.Stopped;
        }
        catch (Exception ex)
        {
            _rec.State = TaskStates.Failed;
            _rec.LastError = ex.Message;
            log("[任务异常] " + ex.Message);
            DesktopNotify.Show("任务失败", def.Name + "\n" + ex.Message, log);
            return TaskStates.Failed;
        }
        finally
        {
            _rec.EndedAt = DateTime.Now;
            _cts?.Dispose();
            _cts = null;
            progress();
        }
    }
}
