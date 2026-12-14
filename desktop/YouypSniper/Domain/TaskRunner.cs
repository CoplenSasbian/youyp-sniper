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
    private volatile bool _active = true;
    private volatile bool _stopRequested;

    public TaskRunner(Api api, TaskRecord rec)
    {
        _api = api;
        _rec = rec;
    }

    /// <summary>从交给 StartTask 起就算在跑，直到 RunAsync 结束（避免刚点启动那一瞬间又被判断成“没在跑”）。</summary>
    public bool IsRunning => _active;

    public void Stop()
    {
        _stopRequested = true;
        try { _cts?.Cancel(); } catch { }
    }

    /// <summary>运行至停止/达成目标/超时/异常；返回结束状态。</summary>
    public async Task<string> RunAsync(string token, string sid, long uid,
        IReadOnlyList<string> categories, Action<string> log, Action progress)
    {
        _cts = new CancellationTokenSource();
        // 线程还没调度到就已经点了“停止”：立刻取消，别让任务白跑
        if (_stopRequested) _cts.Cancel();
        var ct = _cts.Token;
        var def = _rec.Def;
        _rec.State = TaskStates.Running;
        _rec.StartedAt = DateTime.Now;
        _rec.EndedAt = null;
        _rec.LastError = "";
        _rec.FailReason = "";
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

        long activityId = 0;
        string freeChannel = "app";
        if (!def.DryRun)
        {
            try
            {
                log("免费租准备：读取专区渠道…");
                var (ok, channel) = await Activity.PrepareFreeRentAsync(_api, def.Activity, headers, log, ct);
                freeChannel = channel;
                log(ok ? "免费租准备完成：本条路径按专区渠道免租" : "免费租准备未成功：本单可能按原价");
            }
            catch (Exception ex) { log("  免费租准备失败：" + ex.Message); }
        }

        var queries = Poll.BuildQueries(def.Wish);
        if (queries.Count == 0) queries.Add(new Poll.FeedQuery("", null, "全部"));
        log("轮询分组 " + queries.Count + " 组：" + string.Join("、", queries.Select(q => q.Label)));

        try
        {
            while (!ct.IsCancellationRequested && DateTime.Now < deadline && _rec.Orders < 1)
            {
                foreach (var q in queries)
                {
                    if (ct.IsCancellationRequested) break;
                    List<Poll.ZoneItem> items;
                    try
                    {
                        var feed = await Poll.FreeRentFeedAsync(_api, def.Activity, activityId, 20, headers, q.Category, q.Keyword, log, ct);
                        items = feed.Items;
                        if (feed.ActivityId > 0 && feed.ActivityId != activityId)
                        {
                            activityId = feed.ActivityId;
                            log("  从列表取得 activityId=" + activityId);
                        }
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
                    log("[命中] " + hit.Name + " | " + hit.Wear + " | tpl=" + hit.TemplateId + " | 查询=" + q.Label);
                    progress();

                    if (def.DryRun)
                    {
                        log("  （干跑，不下单）");
                        continue;
                    }

                    log("[调试] 命中模板 0元租=" + hit.ZeroRent + " 原文=" + Api.Trunc(
                        System.Text.Json.JsonSerializer.Serialize(new { hit.TemplateId, hit.Name, hit.Wear, hit.LeaseUnitPrice, hit.Rarity, hit.ZeroRent }), 400));
                    var res = await Order.TryOrderTemplateAsync(_api, 3, hit, uid, sid, def.Activity, headers, trace: log, activityId: activityId, sourceChannel: freeChannel, ct: ct);
                    if (res.Kind == "check-failed")
                    {
                        log("  " + res.Detail + " → 跳过，继续轮询");
                        continue;
                    }
                    if (res.Kind == "not-free")
                    {
                        log("  " + res.Detail + " → 跳过，继续轮询");
                        continue;
                    }
                    if (res.Kind == "no-qualification")
                    {
                        log("没有免单资格，任务终止：" + res.Detail);
                        _rec.FailReason = "没有资格";
                        _rec.State = TaskStates.Failed;
                        Notify.Beep(6, log);
                        DesktopNotify.Show("任务终止", def.Name + "\n没有免租资格（本周可能已用完）", log);
                        return TaskStates.Failed;
                    }
                    if (res.Kind == "ok" && res.Ok != null)
                    {
                        _rec.Orders++;
                        // 订单快照随任务存盘，任务详情要显示订单号/商品图/价格
                        _rec.Order = new OrderInfo
                        {
                            OrderId = res.Ok.OrderId,
                            Name = hit.Name,
                            Wear = hit.Wear,
                            Rarity = hit.Rarity,
                            IconUrl = hit.Icon ?? "",
                            TemplateId = hit.TemplateId,
                            PayAmount = 0,
                            Activity = def.Activity,
                            OrderedAt = DateTime.Now,
                        };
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
            if (_rec.Orders > 0) _rec.FailReason = "";
            else if (ct.IsCancellationRequested) { state = TaskStates.Stopped; _rec.FailReason = "用户取消"; }
            else if (DateTime.Now >= deadline) { state = TaskStates.Stopped; _rec.FailReason = "超时"; }
            _rec.State = state;
            log("任务结束：" + state);
            if (state != TaskStates.Done && !def.DryRun)
                DesktopNotify.Show("任务结束", def.Name + "\n未抢到，已按上限停止（" + state + "）", log);
            return state;
        }
        catch (OperationCanceledException)
        {
            _rec.State = TaskStates.Stopped;
            _rec.FailReason = "用户取消";
            log("任务已停止（用户取消）");
            return TaskStates.Stopped;
        }
        catch (Exception ex)
        {
            _rec.State = TaskStates.Failed;
            _rec.FailReason = "异常";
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
            _stopRequested = false;
            _active = false;
            progress();
        }
    }
}