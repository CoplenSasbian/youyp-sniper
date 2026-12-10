using System;
using System.Net.Http;
using System.Threading.Tasks;
namespace YouypSniper.Domain;

/// <summary>SPEC §7：本机响铃 + Bark 通知。</summary>
public static class Notify
{
    public static void Beep(int times, Action<string>? log = null)
    {
        _ = Task.Run(() =>
        {
            for (int i = 0; i < times; i++)
            {
                try { Console.Beep(1000, 200); }
                catch (Exception ex) { log?.Invoke("[响铃] " + ex.Message); break; }
            }
        });
    }

    public static async Task BarkAsync(string barkUrl, string title, string msg, Action<string>? log = null)
    {
        if (string.IsNullOrWhiteSpace(barkUrl)) return;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            string url = barkUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(title) + "/" + Uri.EscapeDataString(msg)
                + "?sound=bell&critical=1";
            using var resp = await http.GetAsync(url);
            log?.Invoke("[Bark] " + (int)resp.StatusCode + " " + url);
        }
        catch (Exception ex) { log?.Invoke("[Bark] 失败: " + ex.Message); }
    }
}
