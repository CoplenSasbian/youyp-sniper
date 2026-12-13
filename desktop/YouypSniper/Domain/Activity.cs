using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace YouypSniper.Domain;

/// <summary>SPEC §4：活动列表与资格。</summary>
public static class Activity
{
    public sealed record ActInfo(string Code, string Name);

    /// <summary>免费租准备：只读专区渠道（sourceChannel 决定免租），绝不消耗免单资格去兑换券。</summary>
    public static async Task<(bool Ok, string Channel)> PrepareFreeRentAsync(Api api, string activityCode,
        IReadOnlyDictionary<string, string> headers, Action<string>? trace = null, CancellationToken ct = default)
    {
        var page = await PageAsync(api, headers, ct);
        string channel = FindChannel(page, activityCode);
        var (amount, hasCoupon, nums, received) = FindCouponInfo(page, activityCode);
        trace?.Invoke("[调试] 专区渠道 sourceChannel=" + (channel.Length > 0 ? channel : "未取到")
            + " 资格=" + (received ? "已领取" : "未领取") + " 券金额=" + amount + " 已有券=" + hasCoupon);
        if (channel.Length == 0)
        {
            trace?.Invoke("  未取到渠道标识，无法免租");
            return (false, "");
        }
        if (!received)
            trace?.Invoke("  提示：该活动资格未领取，免租单可能被拒（无0元租资格）");
        return (true, channel);
    }

    /// <summary>从活动页取该活动的渠道标识（免租金必需：sourceChannel 必须传它）。</summary>
    public static string FindChannel(JsonNode? page, string activityCode)
    {
        if (page?["data"]?["weekFreeRentActivityDetailList"] is not JsonArray arr) return "";
        foreach (var n in arr)
            if ((string?)n?["activityCode"] == activityCode)
                return (string?)n?["channel"] ?? "";
        return "";
    }

    /// <summary>从活动页取券金额/是否已有券/资格数/是否已领取。</summary>
    public static (string Amount, bool HasCoupon, long Nums, bool Received) FindCouponInfo(JsonNode? page, string activityCode)
    {
        if (page?["data"]?["weekFreeRentActivityDetailList"] is not JsonArray arr) return ("", false, 0, false);
        foreach (var n in arr)
        {
            if ((string?)n?["activityCode"] != activityCode) continue;
            var info = n?["receiveCouponInfo"];
            return ((string?)info?["couponAmount"] ?? "",
                    (bool?)info?["hasCoupon"] ?? false,
                    (long?)info?["qualificationNums"] ?? 0,
                    (bool?)n?["received"] ?? false);
        }
        return ("", false, 0, false);
    }

    public sealed record QualResult(bool Ok, int Code, int Nums, string Amount, bool Received, string Endpoint, string Raw);

    public static async Task<List<ActInfo>> ListActivitiesAsync(Api api, IReadOnlyDictionary<string, string> headers, CancellationToken ct = default)
    {
        var j = await api.SendAsync(Api.ApiBase + "/api/youpin/service-activity/activity/certification/freeWeeklyRentActivityList",
            new { }, headers, "POST", false, ct);
        var list = new List<ActInfo>();
        if (j?["data"] is JsonArray arr)
            foreach (var a in arr)
            {
                string? code = (string?)a?["activityCode"];
                if (code == null) continue;
                list.Add(new ActInfo(code, (string?)a?["activityName"] ?? ""));
            }
        return list;
    }

    public static Task<JsonNode?> DetailAsync(Api api, string activityCode, IReadOnlyDictionary<string, string> headers, CancellationToken ct = default) =>
        api.SendAsync(Api.ApiBase + "/api/youpin/service-activity/activity/certification/weekFreeRentActivityDetail",
            new { activityCode }, headers, "POST", false, ct);

    /// <summary>页面态：携带 token，activityCertificationInfo.number 才是本周资格数（AC100002/AC100005 都可见）。</summary>
    public static Task<JsonNode?> PageAsync(Api api, IReadOnlyDictionary<string, string> headers, CancellationToken ct = default) =>
        api.SendAsync(Api.ApiBase + "/api/youpin/service-activity/activity/certification/weekFreeRentActivityPage",
            new { }, headers, "POST", false, ct);

    /// <summary>从 activityPage 响应里取某活动的资格数。</summary>
    public static (bool Found, int Nums, string Amount, bool Received) ParsePage(JsonNode? page, string activityCode)
    {
        JsonArray? list = page?["data"]?["weekFreeRentActivityDetailList"] as JsonArray
                          ?? page?["data"] as JsonArray;
        if (list == null) return (false, 0, "", false);
        foreach (var node in list)
        {
            if ((string?)node?["activityCode"] != activityCode) continue;
            var info = node?["activityCertificationInfo"];
            int nums = (int?)info?["number"] ?? 0;
            string amount = (string?)info?["couponAmount"] ?? (string?)node?["couponAmount"] ?? "";
            bool received = (bool?)info?["received"] ?? (bool?)node?["received"] ?? false;
            return (true, nums, amount, received);
        }
        return (false, 0, "", false);
    }

    /// <summary>券状态（旧字段，仅作补充显示，不代表资格）。</summary>
    public static (bool Received, int Nums, string Amount) QualificationOf(JsonNode? detail)
    {
        var data = detail?["data"];
        var rc = data?["receiveCouponInfo"];
        bool received = (bool?)data?["received"] ?? false;
        int nums = (int?)rc?["qualificationNums"] ?? 0;
        string amount = (string?)rc?["couponAmount"] ?? "";
        return (received, nums, amount);
    }

    /// <summary>资格查询：以 activityPage 的 activityCertificationInfo.number 为准，失败时退回 detail 接口。</summary>
    public static async Task<QualResult> QualificationAsync(Api api, string activityCode,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct = default)
    {
        var log = new List<string>();
        string raw = "";

        try
        {
            var page = await PageAsync(api, headers, ct);
            raw = page?.ToJsonString() ?? "";
            int code = Api.CodeOf(page);
            log.Add(Rec("/api/youpin/service-activity/activity/certification/weekFreeRentActivityPage", "{}", code, raw));
            if (code == 0)
            {
                var (found, nums, amount, received) = ParsePage(page, activityCode);
                if (found)
                {
                    WriteQualDebug(log);
                    return new QualResult(true, 0, nums, amount, received,
                        "weekFreeRentActivityPage", raw);
                }
                log.Add(Rec("(parse)", activityCode, 0, "活动未出现在 page 列表中，退回 detail"));
            }
        }
        catch (Exception ex)
        {
            log.Add(Rec("weekFreeRentActivityPage", "{}", -1, ex.Message));
        }

        try
        {
            var detail = await DetailAsync(api, activityCode, headers, ct);
            raw = detail?.ToJsonString() ?? "";
            int code = Api.CodeOf(detail);
            log.Add(Rec("weekFreeRentActivityDetail", activityCode, code, raw));
            if (code == 0)
            {
                var (received, nums, amount) = QualificationOf(detail);
                WriteQualDebug(log);
                return new QualResult(true, 0, nums, amount, received, "weekFreeRentActivityDetail", raw);
            }
            WriteQualDebug(log);
            return new QualResult(false, code, 0, "", false, "weekFreeRentActivityDetail", raw);
        }
        catch (Exception ex)
        {
            log.Add(Rec("weekFreeRentActivityDetail", activityCode, -1, ex.Message));
            WriteQualDebug(log);
            return new QualResult(false, -1, 0, "", false, "weekFreeRentActivityDetail", ex.Message);
        }
    }

    static string Rec(string path, string body, int code, string raw) =>
        "{\"path\":\"" + path + "\",\"body\":\"" + body.Replace("\"", "'") + "\",\"code\":" + code
        + ",\"raw\":" + System.Text.Json.JsonSerializer.Serialize(raw ?? "") + "}";

    static void WriteQualDebug(List<string> lines)
    {
        try
        {
            File.WriteAllText(Path.Combine(Paths.Root, "qual_debug.json"),
                "[" + string.Join("," + Environment.NewLine, lines) + "]");
        }
        catch { }
    }

    /// <summary>离线自检：用文档实测样例验证 activityCertificationInfo.number 解析。</summary>
    public static (int Pass, int Fail, List<string> Lines) SelfTest()
    {
        var lines = new List<string>();
        int pass = 0, fail = 0;
        void Check(string name, bool ok, string detail)
        {
            if (ok) { pass++; lines.Add("[PASS] " + name + " " + detail); }
            else { fail++; lines.Add("[FAIL] " + name + " " + detail); }
        }

        string page = """
        {"code":0,"data":{"weekFreeRentActivityDetailList":[
          {"activityCode":"AC100002","activityCertificationInfo":{"number":1,"couponAmount":"4","received":true}},
          {"activityCode":"AC100005","activityCertificationInfo":{"number":1,"couponAmount":"","received":false}}]}}
        """;
        var node = JsonNode.Parse(page);
        var a2 = ParsePage(node, "AC100002");
        var a5 = ParsePage(node, "AC100005");
        var none = ParsePage(node, "AC999999");
        Check("AC100002 资格数", a2.Found && a2.Nums == 1, "found=" + a2.Found + " nums=" + a2.Nums);
        Check("AC100002 券额", a2.Amount == "4", "amount=" + a2.Amount);
        Check("AC100005 资格数", a5.Found && a5.Nums == 1, "found=" + a5.Found + " nums=" + a5.Nums);
        Check("未知活动", !none.Found, "found=" + none.Found);

        string zero = """{"code":0,"data":{"weekFreeRentActivityDetailList":[{"activityCode":"AC100002","activityCertificationInfo":{"number":0}}]}}""";
        var z = ParsePage(JsonNode.Parse(zero), "AC100002");
        Check("资格为 0", z.Found && z.Nums == 0, "nums=" + z.Nums);

        // 旧字段不应被当成资格：detail 的 qualificationNums 只用于券状态
        string detail = """{"code":0,"data":{"received":false,"receiveCouponInfo":{"qualificationNums":0,"couponAmount":"4"}}}""";
        var (rcv, qn, amt) = QualificationOf(JsonNode.Parse(detail));
        Check("detail 券状态", !rcv && qn == 0 && amt == "4", "received=" + rcv + " qn=" + qn + " amount=" + amt);

        return (pass, fail, lines);
    }
}