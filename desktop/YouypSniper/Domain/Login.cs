using System.Text.Json.Nodes;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace YouypSniper.Domain;

/// <summary>SPEC §3：扫码登录（推荐，10 天）与手机短信上行（42 天）。</summary>
public static class Login
{
    public static Dictionary<string, string> PcHeaders(string deviceId) => new()
    {
        ["deviceId"] = deviceId,
        ["platform"] = "pc",
        ["appType"] = "1",
        ["AppVersion"] = "5.26.0",
    };

    public sealed record QrInfo(string QrCodeId, string Content);

    public static async Task<QrInfo?> GetQrCodeAsync(Api api, string deviceId, CancellationToken ct = default)
    {
        var j = await api.SendAsync(Api.PcBase + "/api/youpin/userAuth/scanCodeLogin/getQRCode?scene=1",
            null, PcHeaders(deviceId), "GET", false, ct);
        if (Api.CodeOf(j) != 0)
        {
            api.Log?.Invoke("[登录] getQRCode 失败: " + Api.MsgOf(j));
            return null;
        }
        string? id = (string?)j?["data"]?["qrCodeId"];
        string? content = (string?)j?["data"]?["content"];
        if (id == null || content == null) return null;
        return new QrInfo(id, content);
    }

    public sealed record ScanStatus(int Code, int Status, string? LoginToken);

    public static async Task<ScanStatus> GetScanStatusAsync(Api api, string deviceId, string qrCodeId, CancellationToken ct = default)
    {
        var j = await api.SendAsync(Api.PcBase + "/api/youpin/userAuth/scanCodeLogin/getScanStatus?scene=1&qrCodeId=" + qrCodeId,
            null, PcHeaders(deviceId), "GET", false, ct);
        int status = 0;
        var sNode = j?["data"]?["status"];
        if (sNode is JsonValue sv && sv.TryGetValue<int>(out var st)) status = st;
        string? token = (string?)j?["data"]?["loginToken"];
        return new ScanStatus(Api.CodeOf(j), status, token);
    }

    public sealed record SmsConfig(string Number, string Content);

    public static async Task<SmsConfig?> GetSmsConfigAsync(Api api, CancellationToken ct = default)
    {
        var j = await api.SendAsync(Api.ApiBase + "/api/user/Auth/GetSmsUpSignInConfig",
            null, new Dictionary<string, string> { ["Content-Type"] = "application/json" }, "GET", false, ct);
        string? n = (string?)j?["Data"]?["SmsUpNumber"];
        string? c = (string?)j?["Data"]?["SmsUpContent"];
        if (n == null || c == null) { api.Log?.Invoke("[登录] GetSmsUpSignInConfig: " + Api.MsgOf(j)); return null; }
        return new SmsConfig(n, c);
    }

    public sealed record SendCodeResult(bool Ok, int Code, int Secs, string ImgVerifyUrl, string Msg, string Raw)
    {
        /// <summary>服务端返回的会话标识（可选）。</summary>
        public string SessionId { get; init; } = "";
        /// <summary>发码返回的 loginReqTicket，登录时带上。</summary>
        public string LoginReqTicket { get; init; } = "";
    }

    /// <summary>PC 网关发验证码（前端 bundle 实测形状）：{sessionId, area, mobile}，sessionId 就是 deviceId。</summary>
    public static async Task<SendCodeResult> SendPcSmsCodeAsync(Api api, string mobile, string sessionId,
        string deviceId, Action<string>? trace = null, CancellationToken ct = default)
    {
        try
        {
            var body = new { sessionId, area = "86", mobile };
            var j = await api.SendAsync(Api.PcBase + "/api/youpin/userAuth/smsLogin/sendSmsCode",
                body, PcHeaders(deviceId), "POST", false, ct);
            int code = Api.CodeOf(j);
            string raw = j?.ToJsonString() ?? "";
            string msg = Api.MsgOf(j);
            trace?.Invoke("{\"step\":\"pcSendCode\",\"code\":" + code + ",\"msg\":\"" + (msg ?? "").Replace("\"", "'")
                          + "\",\"raw\":" + System.Text.Json.JsonSerializer.Serialize(raw) + "}");
            int secs = (int?)j?["data"]?["secs"] ?? 0;
            string ticket = (string?)j?["data"]?["loginReqTicket"] ?? "";
            return new SendCodeResult(code == 0, code, secs, "", msg, raw) { SessionId = PickSession(j), LoginReqTicket = ticket };
        }
        catch (Exception ex)
        {
            trace?.Invoke("{\"step\":\"pcSendCode\",\"error\":\"" + ex.Message.Replace("\"", "'") + "\"}");
            return new SendCodeResult(false, -1, 0, "", ex.Message, "");
        }
    }

    /// <summary>PC 网关验证码登录：按前端 bundle 的形状（area/type/tenDayFreeSignIn），code 与 ticket 一并带上做多形状试探。</summary>
    public static async Task<(string? Token, int Code, string Msg)> PcSmsLoginAsync(Api api, string mobile,
        string codeNumber, string sessionId, string loginReqTicket, string deviceId,
        Action<string>? trace = null, CancellationToken ct = default)
    {
        // 实测结论：loginReqTicket 缺失 → 84104「参数错误」；带上后 → 进入验证码校验。
        // tenDayFreeSignIn 必须是整数（布尔会触发 -4「Required request body is missing」）。
        var bodies = new object[]
        {
            new { sessionId, area = "86", mobile, code = codeNumber, loginReqTicket, type = 1, tenDayFreeSignIn = 0 },
            new { sessionId, area = "86", mobile, code = codeNumber, loginReqTicket, type = 1, tenDayFreeSignIn = 0, logoffRestoreReqTicket = "" },
            new { sessionId, area = "86", mobile, code = codeNumber, loginReqTicket },
        };
        int lastCode = -1;
        string lastMsg = "";
        foreach (var body in bodies)
        {
            try
            {
                var j = await api.SendAsync(Api.PcBase + "/api/youpin/userAuth/smsLogin/doLogin",
                    body, PcHeaders(deviceId), "POST", false, ct);
                int code = Api.CodeOf(j);
                string raw = j?.ToJsonString() ?? "";
                string msg = Api.MsgOf(j) ?? "";
                lastCode = code;
                lastMsg = msg;
                trace?.Invoke("{\"step\":\"pcDoLogin\",\"body\":\"" + body + "\",\"code\":" + code
                              + ",\"msg\":\"" + msg.Replace("\"", "'") + "\",\"raw\":" + System.Text.Json.JsonSerializer.Serialize(raw) + "}");
                if (code != 0)
                {
                    // 明确是验证码层错误就停，别换形状撞风控
                    if (msg.Contains("验证码") || msg.Contains("失效") || msg.Contains("过期")) break;
                    continue;
                }
                var token = (string?)j?["data"]?["token"] ?? (string?)j?["Data"]?["Token"] ?? (string?)j?["data"]?["loginToken"];
                if (!string.IsNullOrEmpty(token)) return (token, 0, "OK");
            }
            catch (Exception ex)
            {
                trace?.Invoke("{\"step\":\"pcDoLogin\",\"body\":\"" + body + "\",\"error\":\"" + ex.Message.Replace("\"", "'") + "\"}");
                lastMsg = ex.Message;
            }
        }
        return (null, lastCode, lastMsg);
    }
    static string PickSession(JsonNode? j)
    {
        var d = j?["data"] ?? j?["Data"];
        foreach (var key in new[] { "sessionId", "SessionId", "sessionKey", "sid", "token", "accessToken" })
        {
            string? v = (string?)d?[key];
            if (!string.IsNullOrEmpty(v)) return v;
        }
        return "";
    }

    /// <summary>App 通道发验证码（POST user/Auth/SendSignInSmsCode，body Mobile/Area/Code）。实测无有效设备会话时返回 1001。</summary>
    public static async Task<SendCodeResult> SendSignInSmsCodeAsync(Api api, string mobile, string sid,
        string imgCode = "", CancellationToken ct = default)
    {
        try
        {
            var j = await api.SendAsync(Api.ApiBase + "/api/user/Auth/SendSignInSmsCode",
                new { Mobile = mobile, Area = "86", Code = imgCode }, Api.AppHeaders("", sid), "POST", false, ct);
            int code = Api.CodeOf(j);
            int secs = (int?)j?["Data"]?["Secs"] ?? 0;
            string img = (string?)j?["Data"]?["ImgVerifyUrl"] ?? "";
            return new SendCodeResult(code == 0, code, secs, img, Api.MsgOf(j), j?.ToJsonString() ?? "");
        }
        catch (Exception ex)
        {
            return new SendCodeResult(false, -1, 0, "", ex.Message, "");
        }
    }

    /// <summary>App 通道用验证码登录（POST user/Auth/SmsSignIn，body Mobile/Code/DeviceName/Area）。</summary>
    public static async Task<string?> SmsSignInAsync(Api api, string mobile, string codeNumber, string sid,
        string deviceName = "uuyp-sniper", CancellationToken ct = default)
    {
        try
        {
            var j = await api.SendAsync(Api.ApiBase + "/api/user/Auth/SmsSignIn",
                new { Mobile = mobile, Code = codeNumber, DeviceName = deviceName, Area = "86" },
                Api.AppHeaders("", sid), "POST", false, ct);
            if (Api.CodeOf(j) != 0) return null;
            return (string?)j?["Data"]?["Token"] ?? (string?)j?["data"]?["token"];
        }
        catch { return null; }
    }

    public static async Task<string?> SmsUpSignInAsync(Api api, string mobile, string sid, CancellationToken ct = default)
    {
        var headers = Api.AppHeaders("", sid);
        var body = new { Area = 86, Mobile = mobile, DeviceName = sid, Sessionid = sid };
        var j = await api.SendAsync(Api.ApiBase + "/api/user/Auth/SmsUpSignIn", body, headers, "POST", false, ct);
        if (Api.CodeOf(j) != 0)
        {
            api.Log?.Invoke("[登录] SmsUpSignIn 失败: " + Api.CodeOf(j) + " " + Api.MsgOf(j));
            return null;
        }
        return (string?)j?["data"]?["Token"];
    }
}