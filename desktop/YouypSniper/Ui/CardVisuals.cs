using System.Windows;
using System.Windows.Media;

namespace YouypSniper.Ui;

/// <summary>商品卡片视觉：耐久角标配色与 ★ 标记（对齐网页版商品卡样式）。</summary>
public static class CardVisuals
{
    public static Brush WearBrush(string wear) => wear switch
    {
        "崭新出厂" => B(0x4C, 0xAF, 0x50),
        "略有磨损" => B(0x5F, 0xB3, 0x5F),
        "久经沙场" => B(0xD3, 0x9A, 0x2E),
        "破损不堪" => B(0xD8, 0x6B, 0x2A),
        "战痕累累" => B(0xC0, 0x39, 0x2B),
        _ => B(0x7A, 0x7A, 0x7A),
    };

    static Brush B(byte r, byte g, byte b)
    {
        var s = new SolidColorBrush(Color.FromRgb(r, g, b));
        s.Freeze();
        return s;
    }

    public static bool IsStar(string name) => name.Contains('★');

    /// <summary>短标签：取名称里的武器部分（"AK-47 | 红线 (久经沙场)" → "AK-47"）。</summary>
    public static string ShortLabel(string name)
    {
        string s = name ?? "";
        int bar = s.IndexOf('|');
        if (bar > 0) s = s[..bar];
        s = s.Replace("（★）", "").Replace("(★)", "").Replace("★", "").Trim();
        return s.Length > 12 ? s[..12] : s;
    }

    /// <summary>离线占位图：无图时显示武器名，避免纯白块。</summary>
    public static System.Windows.Media.ImageSource Placeholder(string text)
    {
        var dv = new System.Windows.Media.DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var plate = new LinearGradientBrush(Color.FromRgb(0xE3, 0xE3, 0xE3), Color.FromRgb(0xCD, 0xCD, 0xCD), 90);
            dc.DrawRectangle(plate, null, new Rect(0, 0, 240, 150));
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(0xBD, 0xBD, 0xBD)), 4);
            dc.DrawRoundedRectangle(null, pen, new Rect(14, 14, 212, 122), 6, 6);
            string label = ShortLabel(text);
            if (label.Length == 0) label = "饰品";
            var tf = new System.Windows.Media.FormattedText(label, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 22,
                new SolidColorBrush(Color.FromRgb(0x7D, 0x7D, 0x7D)),
                System.Windows.Media.VisualTreeHelper.GetDpi(new System.Windows.Controls.Border()).PixelsPerDip);
            dc.DrawText(tf, new Point((240 - tf.Width) / 2, (150 - tf.Height) / 2));
        }
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(240, 150, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }
}
