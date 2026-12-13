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

    /// <summary>0 元租商品的挂单列表（普通租赁列表拿不到 0 元挂单）。</summary>
    public static async Task<(List<Listing> Items, int Code, string Raw)> ZeroRentListingsAsync(Api api, long templateId, long uid,
        string sid, IReadOnlyDictionary<string, string> headers, CancellationToken ct = default)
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
        var j = await api.SendAsync(Api.ApiBase + "/api/homepage/v2/detail/commodity/list/zero/rent", body, headers, "POST", false, ct);
        int code = Api.CodeOf(j);
        var list = new List<Listing>();
        var arr = j?["Data"]?["CommodityList"] as JsonArray ?? j?["data"]?["commodityList"] as JsonArray;
        if (arr != null)
            foreach (var c in arr)
            {
                var idNode = c?["Id"] ?? c?["id"];
                if (idNode != null) list.Add(new Listing((long)idNode));
            }
        return (list, code, j?.ToJsonString() ?? "");
    }

    /// <summary>6.2 服务端快照（信封）。返回 data 与状态码，便于定位失败原因。</summary>
    public static async Task<(JsonNode? Data, int Code, string Raw)> SnapshotAsync(Api api, long commodityId, long uid, string activityCode,
        IReadOnlyDictionary<string, string> headers, string sourceChannel = "app", CancellationToken ct = default)
    {
        var body = new
        {
            commodityId,
            commodityListType = 0,
            sourceChannel = sourceChannel,
            userId = uid.ToString(),
            activityCode = activityCode ?? "",
        };
        var j = await api.SendAsync(Api.ApiBase + "/api/youpin/bff/cashier/lease/v2", body, headers, "POST", true, ct);
        if (j == null) return (null, -1, "null/解密失败");
        int code = Api.CodeOf(j);
        return (code == 0 ? j["data"] : null, code, j.ToJsonString());
    }

    /// <summary>6.3 下单 body（实测出单模板，三条铁律内建：无 commodityList、有 spuId、全用快照值）。</summary>
    /// <summary>快照顶层字段名，便于确认免费租券/活动字段是否随快照下发。</summary>
    public static string Describe(JsonNode? snap)
    {
        if (snap is not JsonObject o) return "(非对象)";
        var keys = o.Select(kv => kv.Key).ToList();
        var couponish = o.Where(kv => kv.Key.Contains("coupon", StringComparison.OrdinalIgnoreCase)
                                    || kv.Key.Contains("activity", StringComparison.OrdinalIgnoreCase))
                         .Select(kv => kv.Key + "=" + Api.Trunc(kv.Value?.ToJsonString() ?? "null", 80));
        string s = string.Join(",", keys);
        string c = string.Join(" | ", couponish);
        return c.Length > 0 ? s + "  【券/活动】" + c : s;
    }

    /// <summary>从快照里找可用的免费租券与活动标识；找不到返回空串。</summary>
    public static (string CouponNo, long ActivityId, string ActivityList) PickCoupon(JsonNode? snap)
    {
        if (snap is not JsonObject o) return ("", 0, "");
        string coupon = (string?)o["couponNoV2"] ?? (string?)o["couponNo"] ?? "";
        long actId = NumOf(o["activityId"], 0);
        string list = o["activityList"]?.ToJsonString() ?? "";
        if (coupon.Length == 0 && o["couponList"] is JsonArray arr && arr.Count > 0)
        {
            coupon = (string?)arr[0]?["couponNo"] ?? (string?)arr[0]?["couponNoV2"] ?? "";
        }
        return (coupon, actId, list == "[]" ? "" : list);
    }

    /// <summary>下单体：优先用算价结果的券/活动/价格（免费租＝券抵扣后单元价 0）。</summary>
    public static object BuildOrderBody(JsonNode snap, Listing listing, long templateId, string activityCode, JsonNode? price = null, string sourceChannel = "app")
    {
        var (couponNo, activityId, activityListJson) = PickCoupon(snap);
        var (pCoupon, pActId, pUnit, pPay, pDiscount) = PickPrice(price);
        if (price != null)
        {
            if (pCoupon.Length > 0) couponNo = pCoupon;
            if (pActId > 0) activityId = pActId;
        }
        var info = snap["commodityInfo"];
        long leaseDays = NumOf(info?["commodityLeaseMinDays"], 8);
        long leaseMaxDays = NumOf(info?["commodityLeaseMaxDays"], 30);
        long unitPrice = NumOf(snap["unitPrice"], 0);
        long depositAmount = NumOf(info?["commodityLeaseDeposit"], 0);
        long depositModel = NumOf(snap["depositModel"], 1);
        long payAmount = price != null ? pPay : NumOf(snap["payLeaseAmount"], NumOf(snap["totalLeaseAmount"], 0));
        long finalPrice = price != null ? NumOf(price["finalPrice"], -1) : -1;
        if (finalPrice >= 0) payAmount = finalPrice;
        long payUnit = price != null ? pUnit : unitPrice;
        return new
        {
            commodityId = listing.Id,
            spuId = templateId.ToString(),
            commodityListType = 0,
            leaseDays,
            leaseMaxDays,
            unitPrice = payUnit,
            depositAmount,
            depositModel,
            subsidyUnitPrice = "",
            compensationAmount = "",
            couponNoV2 = couponNo,
            couponDiscountAmountV2 = pDiscount,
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
            sourceChannel = sourceChannel,
            pageCode = "commodityDetail",
            requestVersion = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            activityCode = activityCode ?? "",
            activityId = activityId > 0 ? activityId.ToString() : "",
            activityList = activityListJson.Length > 0 ? (object)JsonNode.Parse(activityListJson)! : Array.Empty<object>(),
            collocationInfo = new { },
            scene = "",
        };
    }

    /// <summary>算价（结算台）：useCoupon=true 时返回可用的免费租券与活动价。</summary>
    public static async Task<(JsonNode? Data, int Code, string Raw)> CountPriceAsync(Api api, long commodityId,
        long leaseDays, long uid, string activityCode, IReadOnlyDictionary<string, string> headers,
        Action<string>? trace = null, long activityId = 0, string sourceChannel = "app", CancellationToken ct = default)
    {
        var body = new
        {
            commodityId,
            commodityListType = 0,
            leaseDays,
            sourceChannel = sourceChannel,
            userId = uid.ToString(),
            activityCode = activityCode ?? "",
            activityId = activityId > 0 ? activityId.ToString() : "",
            couponNo = "",
            useCoupon = true,
            collocationInfo = new { },
        };
        trace?.Invoke("[调试] 算价 sourceChannel=" + sourceChannel + " leaseDays=" + leaseDays);
        var j = await api.SendAsync(Api.ApiBase + "/api/youpin/bff/cashier/lease/count/price", body, headers, "POST", true, ct);
        if (j == null) return (null, -1, "null");
        int code = Api.CodeOf(j);
        string raw = j.ToJsonString();
        trace?.Invoke("[调试] 算价 code=" + code + " unitPrice=" + NumOf(j["data"]?["unitPrice"], -1) + " finalPrice=" + NumOf(j["data"]?["finalPrice"], -1) + " subType=" + ((string?)j["data"]?["couponOrderSubType"] ?? "-"));
        return (code == 0 ? j["data"] : null, code, raw);
    }

    /// <summary>免费租下单前校验：pass=false 时服务端不允许下单。</summary>
    public static async Task<(bool Pass, int Code, string Raw)> CheckOrderAsync(Api api, string activityCode, long activityId,
        IReadOnlyDictionary<string, string> headers, Action<string>? trace = null, CancellationToken ct = default)
    {
        var j = await api.SendAsync(Api.ApiBase + "/api/youpin/serviceActivity/weekFreeRent/checkOrder",
            new { activityCode, activityId, sourceChannel = "app" }, headers, "POST", false, ct);
        int code = Api.CodeOf(j);
        string raw = j?.ToJsonString() ?? "";
        trace?.Invoke("[调试] checkOrder code=" + code + " 响应=" + Api.Trunc(raw, 1200));
        bool pass = (bool?)(j?["data"]?["pass"] ?? j?["Data"]?["pass"]) ?? false;
        return (pass, code, raw);
    }

    /// <summary>从算价结果取券号/活动 ID/价格，供下单体使用。</summary>
    public static (string CouponNo, long ActivityId, long UnitPrice, long PayAmount, long CouponDiscount) PickPrice(JsonNode? price)
    {
        if (price is not JsonObject o) return ("", 0, 0, 0, 0);
        string coupon = (string?)o["couponInfo"]?["couponNo"] ?? "";
        long actId = NumOf(o["activityId"], 0);
        long unit = NumOf(o["unitPrice"], 0);
        long pay = NumOf(o["payLeaseAmount"], NumOf(o["totalLeaseAmount"], 0));
        long disc = NumOf(o["couponDiscountAmount"], 0);
        return (coupon, actId, unit, pay, disc);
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
        string activityCode, IReadOnlyDictionary<string, string> headers, Action<string>? trace = null, long activityId = 0,
        string sourceChannel = "app", bool requireZero = true, CancellationToken ct = default)
    {
        void T(string s) { trace?.Invoke(s); api.Log?.Invoke(s); }

        var listings = await LeaseListingsAsync(api, item.TemplateId, uid, sid, headers, ct);
        T("  租赁挂单 " + listings.Count + " 条");
        if (listings.Count == 0 && item.ZeroRent)
        {
            var (z, zc, zraw) = await ZeroRentListingsAsync(api, item.TemplateId, uid, sid, headers, ct);
            T("  0元租挂单 code=" + zc + " " + z.Count + " 条 " + Api.Trunc(zraw, 400));
            listings = z;
        }
        T("  挂单列表 " + listings.Count + " 条（最多试 " + Math.Max(1, maxTry) + " 条）");
        if (listings.Count == 0) return new TryResult("no-listing", null, 0, "无挂单");
        int tried = 0;
        string lastFail = "";
        foreach (var l in listings.Take(Math.Max(1, maxTry)))
        {
            ct.ThrowIfCancellationRequested();
            tried++;
            var (snapData, snapCode, snapRaw) = await SnapshotAsync(api, l.Id, uid, activityCode, headers, sourceChannel, ct);
            if (snapData == null)
            {
                T("  快照失败 code=" + snapCode + " " + Api.Trunc(snapRaw, 180) + " → 换下一条");
                lastFail = "快照 code=" + snapCode;
                continue;
            }
            T("[调试] 快照 unitPrice=" + NumOf(snapData?["unitPrice"], -1) + " payLeaseAmount=" + NumOf(snapData?["payLeaseAmount"], -1) + " leaseDays=" + NumOf(snapData?["leaseDays"], -1));
            T("  快照字段: " + Describe(snapData));
            long leaseDaysForPrice = NumOf(snapData["commodityInfo"]?["commodityLeaseMinDays"], 8);
            var (priceData, priceCode, _) = await CountPriceAsync(api, l.Id, leaseDaysForPrice, uid, activityCode, headers, trace, activityId, sourceChannel, ct);
            T(priceData != null
                ? "  算价结果: 券=" + ((string?)priceData["couponInfo"]?["couponNo"] ?? "无")
                  + " 活动=" + ((string?)priceData["activityId"]?.ToString() ?? "无")
                  + " 单元价=" + NumOf(priceData["unitPrice"], -1)
                   + " 应付=" + NumOf(priceData["finalPrice"], -1)
                  + " 应付租金=" + NumOf(priceData["payLeaseAmount"], -1)
                : "  算价失败 code=" + priceCode);
            long finalPrice = priceData != null ? NumOf(priceData["finalPrice"], -1) : -1;
            long payAmt = priceData != null ? NumOf(priceData["payLeaseAmount"], -1) : -1;
            bool free = finalPrice == 0 || (finalPrice < 0 && payAmt == 0);
            if (!free)
            {
                T("  非免租（finalPrice=" + finalPrice + " 应付租金=" + payAmt + "），跳过");
                return new TryResult("not-free", null, tried, "非免租 应付=" + payAmt);
            }
            if (activityId > 0)
            {
                var (pass, cc, _) = await CheckOrderAsync(api, activityCode, activityId, headers, T, ct);
                if (!pass)
                {
                    T("  checkOrder 未通过 code=" + cc + "，跳过");
                    return new TryResult("check-failed", null, tried, "checkOrder 未通过");
                }
            }
            var body = BuildOrderBody(snapData, l, item.TemplateId, activityCode, priceData, sourceChannel);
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
            string tip = res.Tip ?? "";
            if (tip.Contains("无0元租资格") || tip.Contains("无资格") || tip.Contains("暂无可用资格"))
            {
                T("  没有免单资格：" + tip);
                return new TryResult("no-qualification", null, tried, tip);
            }
            if (tip.Contains("已被人下单") || tip.Contains("已被下单"))
            {
                T("  商品已被抢（" + tip + "），换下一件");
                lastFail = tip;
                await Task.Delay(200, ct);
                continue;
            }
            T("  下单异常(" + res.Kind + "): " + Api.Trunc(res.Raw?.ToJsonString() ?? "", 220));
            lastFail = res.Kind + " " + res.Tip;
        }
        return new TryResult("exhausted", null, tried, "挂单穷尽(" + tried + ")" + (lastFail.Length > 0 ? " 最后: " + lastFail : ""));
    }
}
