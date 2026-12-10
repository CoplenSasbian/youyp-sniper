using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YouypSniper.Domain;

/// <summary>图片加载：直连优先 → 系统代理兜底 → 磁盘缓存；失败保留占位图且不反复重试。</summary>
public static class ImageStore
{
    static readonly HttpClient Direct = NewClient(useProxy: false);
    static readonly HttpClient Proxied = NewClient(useProxy: true);
    static readonly HashSet<string> Failed = new(StringComparer.Ordinal);
    static readonly HashSet<string> Fetching = new(StringComparer.Ordinal);
    static readonly object Gate = new();

    public static string CacheDir { get; } = Path.Combine(Paths.Root, "cache", "icons");
    public static int CacheHits, NetLoads, NetFails;

    static HttpClient NewClient(bool useProxy) => new(new HttpClientHandler
    {
        UseProxy = useProxy,
        CheckCertificateRevocationList = false,
        AllowAutoRedirect = true,
    })
    { Timeout = TimeSpan.FromSeconds(12) };

    static int _purged;

    /// <summary>早期缩略图是 JPEG（透明底变黑），启动时清掉缓存里的非 PNG 条目。</summary>
    static void PurgeNonPng()
    {
        if (Interlocked.Exchange(ref _purged, 1) == 1) return;
        try
        {
            if (!Directory.Exists(CacheDir)) return;
            foreach (var f in Directory.GetFiles(CacheDir, "*.img"))
            {
                try
                {
                    byte[] sig = new byte[4];
                    int n;
                    using (var fs = File.OpenRead(f)) n = fs.Read(sig, 0, 4);
                    bool isPng = n == 4 && sig[0] == 0x89 && sig[1] == 0x50 && sig[2] == 0x4E && sig[3] == 0x47;
                    if (!isPng) File.Delete(f);
                }
                catch { }
            }
        }
        catch { }
    }

    static string KeyOf(string url)
    {
        byte[] h = SHA1.HashData(Encoding.UTF8.GetBytes(url));
        return Convert.ToHexString(h)[..20].ToLowerInvariant();
    }

    /// <summary>取图：命中缓存直接返回；否则直连 → 代理 → 失败占位。</summary>
    public static async Task<ImageSource?> GetAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        PurgeNonPng();
        string file = Path.Combine(CacheDir, KeyOf(url) + ".img");
        if (File.Exists(file))
        {
            var cached = Decode(await File.ReadAllBytesAsync(file));
            if (cached != null) { Interlocked.Increment(ref CacheHits); return cached; }
        }

        lock (Gate)
        {
            if (Failed.Contains(url)) return null;
            if (Fetching.Contains(url)) return null;   // 已有同图在拉，避免重复
            Fetching.Add(url);
        }
        try
        {
            // 顺序：缩略图中转（小、快、国内常可达）→ 直连 → 系统代理 → 原图中转
            byte[]? bytes = await TryFetchAsync(Direct, Thumb(url))
                             ?? await TryFetchAsync(Proxied, Thumb(url))
                             ?? await TryFetchAsync(Direct, url)
                             ?? await TryFetchAsync(Proxied, url);
            if (bytes == null)
            {
                lock (Gate) Failed.Add(url);
                Interlocked.Increment(ref NetFails);
                return null;
            }
            Interlocked.Increment(ref NetLoads);
            try
            {
                Directory.CreateDirectory(CacheDir);
                await File.WriteAllBytesAsync(file, bytes);
            }
            catch { }
            return Decode(bytes);
        }
        finally
        {
            lock (Gate) Fetching.Remove(url);
        }
    }

    /// <summary>缩略图中转：140px **PNG**（必须保留 alpha，JPEG 会把透明底填成黑色）。</summary>
    static string Thumb(string url)
    {
        string bare = url.Replace("https://", "").Replace("http://", "");
        return "https://images.weserv.nl/?url=" + Uri.EscapeDataString(bare) + "&w=140&output=png";
    }

    static async Task<byte[]?> TryFetchAsync(HttpClient client, string url)
    {
        try
        {
            using var resp = await client.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsByteArrayAsync();
        }
        catch { return null; }
    }

    static ImageSource? Decode(byte[] bytes)
    {
        try
        {
            var img = new BitmapImage();
            using (var ms = new MemoryStream(bytes))
            {
                img.BeginInit();
                img.StreamSource = ms;
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.DecodePixelWidth = 128;
                img.EndInit();
            }
            img.Freeze();
            return img;
        }
        catch { return null; }
    }

    /// <summary>自检：抓几张目录图并报告耗时/结果（--imgtest）。</summary>
    public static async Task<int> SelfTestAsync(Action<string> log, string? explicitUrl = null)
    {
        if (!SkinCatalog.EnsureLoaded(Paths.Root)) { log("目录未加载: " + SkinCatalog.Error); return 1; }
        var samples = explicitUrl != null && explicitUrl.Length > 0
            ? new List<CatalogItem> { new("(自定义URL)", "", "", "", explicitUrl) }
            : SkinCatalog.Items.Where(i => i.ImageUrl.Length > 0).Take(3).ToList();
        log("缓存目录: " + CacheDir + "（可写=" + DirWritable() + "）");
        int ok = 0;
        foreach (var s in samples)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var img = await GetAsync(s.ImageUrl);
            log((img != null ? "[OK] " : "[FAIL] ") + s.Name + "  " + sw.ElapsedMilliseconds + "ms");
            if (img != null) ok++;
        }
        log("统计: 缓存命中=" + CacheHits + " 网络=" + NetLoads + " 失败=" + NetFails);
        return ok > 0 ? 0 : 1;
    }

    static bool DirWritable()
    {
        try
        {
            Directory.CreateDirectory(CacheDir);
            string probe = Path.Combine(CacheDir, ".w");
            File.WriteAllText(probe, "1");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }
}
