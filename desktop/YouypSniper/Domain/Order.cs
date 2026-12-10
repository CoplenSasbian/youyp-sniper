using System.Text.Json.Nodes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace YouypSniper.Domain;

/// <summary>SPEC §6：挂单 → 快照 → 下单（信封），含换挂单重试与须知确认。</summary>
public static class Order
{
    public sealed record Listing(long Id);

    public static long NumOf(JsonNode? n, long dflt)
    {
        if (n is null) return dflt;
        if (n is JsonValue v)
        {
            if (v.TryGetValue<long>(out var l)) return l;
            if (v.TryGetValue<double>(out var d)) return (long)d;
            var s = v.ToString();
            if (long.TryParse(s, out var p)) return p;
        }
        return dflt;
    }

    public static string RawText(JsonNode n) =>
        n is JsonValue v && v.TryGetValue<string>(out var s) ? s : n.ToJsonString();

    /// <summary>6.1 拉挂单（免登录、明文）。</summary>
    public static async Task<List<Listing>> LeaseListingsAsync(Api api, long templateId, long uid, string sid,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct = default)
    {
        var body = new
        {
            hasLease = "true",
            haveBuZhangType = 0,
            listSortType = "2",
            listType = 30,
            mergeFlag = 0,
            pageIndex = 1,
            pageSize = 10,
            sortType = "1",
            sortTypeKey = "LEASE_DEFAULT",
            status = "20",
            stickerAbrade = 0,
            stickersIsSort = false,
            templateId = templateId.ToString(),
            ultraLongLeaseMoreZones = 0,
            userId = uid,
            Sessionid = sid,
        };
        var j = await api.SendAsync(Api.ApiBase + "/api/homepage/v3/detail/commodity/list/lease", body, headers, "POST", false, ct);
        var list = new List<Listing>();
        if (j?["Data"]?["CommodityList"] is JsonArray arr)
            foreach (var c in arr)
            {
                var idNode = c?["Id"];
                if (idNode == null) continue;
                list.Add(new Listing((long)idNode));
            }
        return list;
    }

    /// <summary>6.2 服务端快照（信封）。返回 data 与状态码，便于定位失败原因。</summary>
    public static async Task<(JsonNode? Data, int Code, string Raw)> SnapshotAsync(Api api, long commodityId, long uid, string activityCode,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct = default)
    {
        var body = new
        {
            commodityId,
            commodityListType = 0,
            sourceChannel = "app",
            userId = uid.ToString(),
            activityCode = activityCode ?? "",
        };
        var j = await api.SendAsync(Api.ApiBase + "/api/youpin/bff/cashier/lease/v2", body, headers, "POST", true, ct);
        if (j == null) return (null, -1, "null/解密失败");
        int code = Api.CodeOf(j);
        return (code == 0 ? j["data"] : null, code, j.ToJsonString());
    }

    /// <summary>6.3 下单 body（实测出单模板，三条铁律内建：无 commodityList、有 spuId、全用快照值）。</summary>
    public static object BuildOrderBody(JsonNode snap, Listing listing, long templateId, string activityCode)
    {
        var info = snap["commodityInfo"];
        long leaseDays = NumOf(info?["commodityLeaseMinDays"], 8);
        long leaseMaxDays = NumOf(info?["commodityLeaseMaxDays"], 30);
        long unitPrice = NumOf(snap["unitPrice"], 0);
        long depositAmount = NumOf(info?["commodityLeaseDeposit"], 0);
        long depositModel = NumOf(snap["depositModel"], 1);
        long payAmount = NumOf(snap["payLeaseAmount"], NumOf(snap["totalLeaseAmount"], 0));
        return new
        {
            commodityId = listing.Id,
            spuId = templateId.ToString(),
            commodityListType = 0,
            leaseDays,
            leaseMaxDays,
            unitPrice,
            depositAmount,
            depositModel,
            subsidyUnitPrice = "",
            compensationAmount = "",
            couponNoV2 = "",
            couponDiscountAmountV2 = 0,
            creditPowersCouponNo = "",
            creditPowersCouponDiscountAmount = 0,
            creditPowersDiscountPrice = 0,
            creditPowersDiscountStatus = 0,
            creditPowersUseFlag = 0,
            creditPowersPrice = 0,
            easyLeaseCouponNo = "",
            easyLeaseCouponDiscountAmount = 0,
            easyLeaseServiceCharge = 0,
            chooseEconomicalTask = false,
            econMemberPopupCheck = false,
            incrementServiceEnableFlag = 0,
            incrementServiceVersion = 0,
            useIncrementServiceFlag = 0,
            cashBackAmount = "",
            easyAdText = "",
            economicalTaskConfig = "",
            payList = new object[] { new { amount = payAmount, channelId = "", payChannel = 1, payType = 1 } },
            sourceChannel = "app",
            pageCode = "commodityDetail",
            requestVersion = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            activityCode = activityCode ?? "",
            activityId = "",
            activityList = Array.Empty<object>(),
            collocationInfo = new { },
            scene = "",
        };
    }

    public sealed record OrderResult(string Kind, JsonNode? Raw, string OrderId, string? PayString, string SceneCode, string Tip);

    public static async Task<OrderResult> CreateOrderAsync(Api api, object body,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct = default)
    {
        var j = await api.SendAsync(Api.ApiBase + "/api/youpin/bff/order/create", body, headers, "PUT", true, ct);
        if (j == null) return new OrderResult("decrypt-fail", null, "", null, "", "");
        int code = Api.CodeOf(j);
        if (code == 0 && j["data"]?["orderId"] != null)
            return new OrderResult("ok", j, RawText(j["data"]!["orderId"]!), (string?)j["data"]?["payString"], "", "");
        if (code == 7000002)
        {
            string scene = (string?)j["errorData"]?["sceneCode"] ?? (string?)j["data"]?["sceneCode"] ?? "";
            return new OrderResult("remind", j, "", null, scene, "");
        }
        if (code == 0 && j["data"]?["commodityResultInfo"] != null)
        {
            var cri = j["data"]!["commodityResultInfo"]!;
            string tip = (string?)cri["tip"] ?? "";
            string msg = "";
            if (cri["commodityResultList"] is JsonArray crl && crl.Count > 0)
                msg = (string?)crl[0]?["resultMsg"] ?? "";
            return new OrderResult("lock-fail", j, "", null, "", msg.Length > 0 ? msg : tip);
        }
        if (code == 88411) return new OrderResult("param-error", j, "", null, "", Api.Trunc(j.ToJsonString(), 300));
        if (code == 12101001) return new OrderResult("gone", j, "", null, "", "");
        return new OrderResult("unknown", j, "", null, "", Api.MsgOf(j));
    }

    /// <summary>SPEC §8：须知一次性确认。</summary>
    public static Task<JsonNode?> ConfirmRemindAsync(Api api, string sceneCode,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct = default) =>
        api.SendAsync(Api.ApiBase + "/api/youpin/safe/user/global/remind/data/push",
            new
            {
                sceneCode,
                content = new object[] { new { oneLevelContent = "租赁成功后，请勿撤回交易", isChecked = true } },
            }, headers, "POST", false, ct);

    public sealed record TryResult(string Kind, OrderResult? Ok, int Tried, string Detail);

    /// <summary>对命中的模板：逐挂单尝试（快照→下单→失败换下一条，穷尽返回 exhausted）。</summary>
    public static async Task<TryResult> TryOrderTemplateAsync(Api api, int maxTry, Poll.ZoneItem item, long uid, string sid,
        string activityCode, IReadOnlyDictionary<string, string> headers, Action<string>? trace = null, CancellationToken ct = default)
    {
        void T(string s) { trace?.Invoke(s); api.Log?.Invoke(s); }

        var listings = await LeaseListingsAsync(api, item.TemplateId, uid, sid, headers, ct);
        T("  挂单列表 " + listings.Count + " 条（最多试 " + Math.Max(1, maxTry) + " 条）");
        if (listings.Count == 0) return new TryResult("no-listing", null, 0, "无挂单");
        int tried = 0;
        string lastFail = "";
        foreach (var l in listings.Take(Math.Max(1, maxTry)))
        {
            ct.ThrowIfCancellationRequested();
            tried++;
            var (snapData, snapCode, snapRaw) = await SnapshotAsync(api, l.Id, uid, activityCode, headers, ct);
            if (snapData == null)
            {
                T("  快照失败 code=" + snapCode + " " + Api.Trunc(snapRaw, 180) + " → 换下一条");
                lastFail = "快照 code=" + snapCode;
                continue;
            }
            var body = BuildOrderBody(snapData, l, item.TemplateId, activityCode);
            var res = await CreateOrderAsync(api, body, headers, ct);
            if (res.Kind == "remind" && res.SceneCode.Length > 0)
            {
                api.Log?.Invoke("  首次下单触发须知，确认后重试…");
                await ConfirmRemindAsync(api, res.SceneCode, headers, ct);
                res = await CreateOrderAsync(api, body, headers, ct);
            }
            if (res.Kind == "ok") return new TryResult("ok", res, tried, "");
            if (res.Kind == "lock-fail" || res.Kind == "gone")
            {
                string raw = Api.Trunc(res.Raw?.ToJsonString() ?? "", 240);
                T("  锁单失败(" + res.Kind + ") code=" + Api.CodeOf(res.Raw) + " tip=" + res.Tip
                  + " 第 " + tried + " 条 → " + raw);
                lastFail = "code=" + Api.CodeOf(res.Raw) + " " + res.Tip;
                await Task.Delay(300, ct);
                continue;
            }
            if (res.Kind == "param-error")
                return new TryResult("param-error", null, tried, "88411: " + res.Tip);
            T("  下单异常(" + res.Kind + "): " + Api.Trunc(res.Raw?.ToJsonString() ?? "", 220));
            lastFail = res.Kind + " " + res.Tip;
        }
        return new TryResult("exhausted", null, tried, "挂单穷尽(" + tried + ")" + (lastFail.Length > 0 ? " 最后: " + lastFail : ""));
    }
}
