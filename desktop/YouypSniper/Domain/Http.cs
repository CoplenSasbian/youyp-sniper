using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace YouypSniper.Domain;

/// <summary>通用请求（SPEC §2.1 请求头 + 退避 + 信封收发）。</summary>
public sealed class Api
{
    public const string ApiBase = "https://api.youpin898.com";
    public const string PcBase = "https://pc-api.youpin898.com";

    private static readonly System.Net.CookieContainer CookieJar = new();

    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
        UseProxy = false,
        CheckCertificateRevocationList = false,
        SslProtocols = System.Security.Authentication.SslProtocols.Tls12,
        CookieContainer = CookieJar,
        UseCookies = true,
    })
    { Timeout = TimeSpan.FromSeconds(25) };

    public Action<string>? Log { get; set; }

    /// <summary>客户端版本号；部分接口按版本放行，可在运行期调整。</summary>
    public static string AppVersion { get; set; } = "5.52.2";

    public static Dictionary<string, string> AppHeaders(string token, string sid)
    {
        string deviceInfo = System.Text.Json.JsonSerializer.Serialize(new
        {
            deviceId = sid,
            deviceType = "1",
            hasSteamApp = 1,
            requestTag = Crypto.RandStr(12),
            systemName = "Android",
            systemVersion = "12",
        });
        var d = new Dictionary<string, string>
        {
            ["Content-Type"] = "application/json; charset=utf-8",
            ["User-Agent"] = "okhttp/4.9.3",
            ["AppType"] = "4",
            ["App-Version"] = AppVersion,
            ["package-type"] = "uuyp",
            ["platform"] = "android",
            ["Gameid"] = "730",
            ["deviceType"] = "1",
            ["deviceChannel"] = "official",
            ["deviceBrand"] = "OPPO",
            ["currentTheme"] = "Dark",
            ["DeviceToken"] = sid,
            ["DeviceId"] = sid,
            ["deviceId"] = sid,
            ["uk"] = DeviceUk.Uk,
            ["deviceUk"] = DeviceUk.Device,
            ["Device-Info"] = deviceInfo,
        };
        if (token.Length > 0) d["authorization"] = token;
        return d;
    }

    /// <summary>设备指纹：必须在多次请求间保持一致，否则服务端无法维持会话（会报"请建立当前会话"）。</summary>
    static class DeviceUk
    {
        static readonly Lazy<(string Uk, string Device)> Lazy = new(Load);

        public static string Uk => Lazy.Value.Uk;
        public static string Device => Lazy.Value.Device;

        static (string, string) Load()
        {
            try
            {
                string dir = Path.Combine(Paths.Root, "device");
                string file = Path.Combine(dir, "uk.txt");
                if (File.Exists(file))
                {
                    var lines = File.ReadAllLines(file);
                    if (lines.Length >= 2 && lines[0].Length > 10 && lines[1].Length > 10)
                        return (lines[0].Trim(), lines[1].Trim());
                }
                var fresh = (Crypto.RandStr(65), Crypto.RandStr(65));
                Directory.CreateDirectory(dir);
                File.WriteAllLines(file, new[] { fresh.Item1, fresh.Item2 });
                return fresh;
            }
            catch
            {
                return (Crypto.RandStr(65), Crypto.RandStr(65));
            }
        }
    }

    /// <summary>POST/PUT：envelope=true 时走 §2.2 信封（body 为 hex，响应按 sk 头解密）。</summary>
    public async Task<JsonNode?> SendAsync(string url, object? body, IReadOnlyDictionary<string, string> headers,
        string method = "POST", bool envelope = false, CancellationToken ct = default)
    {
        for (int attempt = 0; ; attempt++)
        {
            string payload = System.Text.Json.JsonSerializer.Serialize(body ?? new { });
            string sk = "";
            if (envelope)
            {
                var env = Crypto.MakeEnvelope(payload);
                sk = env.Sk;
                payload = env.BodyHex;
            }
            try
            {
                using var req = new HttpRequestMessage(new HttpMethod(method), url);
                foreach (var kv in headers)
                    if (!string.Equals(kv.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                        req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
                if (sk.Length > 0) req.Headers.TryAddWithoutValidation("sk", sk);
                req.Content = new StringContent(payload, Encoding.UTF8);
                req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json")
                { CharSet = "utf-8" };

                using var resp = await Http.SendAsync(req, ct);
                string text = await resp.Content.ReadAsStringAsync(ct);
                if ((int)resp.StatusCode == 429 && attempt < 2)
                {
                    Log?.Invoke("[429] " + url + " → 退避 15s");
                    await Task.Delay(15000, ct);
                    continue;
                }
                if (envelope)
                {
                    string? skResp = resp.Headers.TryGetValues("sk", out var vs) ? vs.FirstOrDefault() : null;
                    if (string.IsNullOrEmpty(skResp))
                        return Synth(-2, "无响应sk头（网关拒绝）: " + Trunc(text, 200));
                    try { return JsonNode.Parse(Crypto.DecryptResponse(skResp, text)); }
                    catch (Exception ex) { return Synth(-3, "响应解密失败: " + ex.Message); }
                }
                try { return text.Length == 0 ? Synth(-4, "空响应") : JsonNode.Parse(text); }
                catch { return Synth(-5, "非JSON: " + Trunc(text, 200)); }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                string inner = ex.InnerException != null ? " | " + ex.InnerException.Message : "";
                if (ex.InnerException?.InnerException != null) inner += " | " + ex.InnerException.InnerException.Message;
                string both = ex.Message + inner;
                string hint = both.Contains("安全包中没有可用的凭证") || both.Contains("credentials are available")
                    ? "（低权限/沙箱环境无法使用 Windows TLS；请正常双击运行本程序）"
                    : "";
                return Synth(-1, "网络错误: " + ex.Message + inner + hint);
            }
        }
    }

    static JsonNode Synth(int code, string msg)
    {
        var o = new JsonObject();
        o["code"] = code;
        o["msg"] = msg;
        return o;
    }

    public static string Trunc(string s, int n) => s.Length <= n ? s : s[..n] + "…";

    public static int CodeOf(JsonNode? j)
    {
        foreach (var key in new[] { "code", "Code" })
        {
            var c = j?[key];
            if (c is not System.Text.Json.Nodes.JsonValue v) continue;
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<long>(out var l)) return unchecked((int)l);
            if (v.TryGetValue<double>(out var d)) return (int)d;
            if (v.TryGetValue<string>(out var s) && int.TryParse(s, out var p)) return p;
        }
        return -1;
    }

    public static string MsgOf(JsonNode? j)
    {
        try { return (string?)j?["msg"] ?? (string?)j?["Msg"] ?? ""; }
        catch { return ""; }
    }

    public sealed record JwtInfo(long? Id, long? Exp, string Name);

    /// <summary>JWT 解码：Id/exp/Name。Id 实测是字符串，兼容数字/字符串。</summary>
    public static JwtInfo? DecodeJwt(string token)
    {
        try
        {
            var parts = token.Split('.');
            if (parts.Length < 2) return null;
            string b = parts[1].Replace('-', '+').Replace('_', '/');
            b += new string('=', (4 - b.Length % 4) % 4);
            var node = JsonNode.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b)));
            return new JwtInfo(NumOf(node?["Id"]) ?? NumOf(node?["id"]), NumOf(node?["exp"]), (string?)node?["Name"] ?? "");
        }
        catch { return null; }
    }

    static long? NumOf(JsonNode? n)
    {
        if (n is JsonValue v)
        {
            if (v.TryGetValue<long>(out var l)) return l;
            if (v.TryGetValue<double>(out var d)) return (long)d;
            if (v.TryGetValue<string>(out var s) && long.TryParse(s, out var p)) return p;
        }
        return null;
    }

    public static long? DecodeUid(string token) => DecodeJwt(token)?.Id;
}
