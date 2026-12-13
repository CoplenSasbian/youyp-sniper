using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using YouypSniper.Domain;

namespace YouypSniper.Domain;

/// <summary>Avalonia 版图片缓存：落盘 + Bitmap 解码，带内存缓存。</summary>
public static class ImageStore
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    static readonly Dictionary<string, Bitmap> Mem = new();

    public static string CacheDir { get; } = Path.Combine(Paths.Root, "cache", "icons");
    public static int CacheHits, NetLoads, NetFails;

    public static async Task<Bitmap?> GetAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        lock (Mem) { if (Mem.TryGetValue(url, out var hit)) return hit; }

        Directory.CreateDirectory(CacheDir);
        string name = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(url)))[..16] + ".img";
        string file = Path.Combine(CacheDir, name);

        if (!File.Exists(file))
        {
            try
            {
                var bytes = await Http.GetByteArrayAsync(url);
                await File.WriteAllBytesAsync(file, bytes);
                NetLoads++;
            }
            catch
            {
                NetFails++;
                return null;
            }
        }
        else CacheHits++;

        try
        {
            await using var fs = File.OpenRead(file);
            var bmp = new Bitmap(fs);
            lock (Mem) { Mem[url] = bmp; }
            return bmp;
        }
        catch
        {
            NetFails++;
            return null;
        }
    }

    public static void ClearMemory()
    {
        lock (Mem) { Mem.Clear(); }
    }
}
