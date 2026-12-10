using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YouypSniper.Ui;

public static class QrImage
{
    public static ImageSource ToImage(bool[,] m, int scale = 8, int quiet = 4)
    {
        int size = m.GetLength(0);
        int px = (size + 2 * quiet) * scale;
        var wb = new WriteableBitmap(px, px, 96, 96, PixelFormats.Pbgra32, null);
        byte[] buf = new byte[px * px * 4];
        for (int i = 0; i < buf.Length; i += 4) { buf[i] = 255; buf[i + 1] = 255; buf[i + 2] = 255; buf[i + 3] = 255; }
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                if (!m[y, x]) continue;
                int x0 = (x + quiet) * scale, y0 = (y + quiet) * scale;
                for (int dy = 0; dy < scale; dy++)
                {
                    int row = (y0 + dy) * px;
                    for (int dx = 0; dx < scale; dx++)
                    {
                        int o = (row + x0 + dx) * 4;
                        buf[o] = 0; buf[o + 1] = 0; buf[o + 2] = 0; buf[o + 3] = 255;
                    }
                }
            }
        wb.WritePixels(new System.Windows.Int32Rect(0, 0, px, px), buf, px * 4, 0);
        wb.Freeze();
        return wb;
    }

    public static void SavePng(bool[,] m, string path, int scale = 8, int quiet = 4)
    {
        var img = (WriteableBitmap)ToImage(m, scale, quiet);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(img));
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
