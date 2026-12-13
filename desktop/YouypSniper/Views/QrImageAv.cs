using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace YouypSniper.Views;

public static class QrImageAv
{
    /// <summary>把 QR 点阵渲染成 Avalonia 位图（白底黑块，带静区）。</summary>
    public static WriteableBitmap ToBitmap(bool[,] m, int scale = 8, int quiet = 4)
    {
        int h = m.GetLength(0), w = m.GetLength(1);
        int W = (w + quiet * 2) * scale, H = (h + quiet * 2) * scale;
        var wb = new WriteableBitmap(new PixelSize(W, H), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var fb = wb.Lock();
        var row = new byte[W * 4];
        for (int y = 0; y < H; y++)
        {
            int my = y / scale - quiet;
            for (int x = 0; x < W; x++)
            {
                int mx = x / scale - quiet;
                bool black = my >= 0 && mx >= 0 && my < h && mx < w && m[my, mx];
                byte v = black ? (byte)0 : (byte)255;
                int o = x * 4;
                row[o] = v; row[o + 1] = v; row[o + 2] = v; row[o + 3] = 255;
            }
            IntPtr target = fb.Address + y * fb.RowBytes;
            Marshal.Copy(row, 0, target, row.Length);
        }
        return wb;
    }
}
