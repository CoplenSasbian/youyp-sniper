using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;

namespace YouypSniper;

/// <summary>高 DPI 小屏适配：窗口尺寸按 DIP、位置按物理像素，居中到工作区。</summary>
public static class WindowFit
{
    /// <summary>设了就用固定位置（像素），便于小屏/高 DPI 场景稳定落点。</summary>
    public static PixelPoint? FixedPosition { get; set; }

    public static void Attach(Window w, int margin = 20)
    {
        DarkTitle.Apply(w);
        w.Opened += (_, __) => Clamp(w, margin);
    }

    public static void Clamp(Window w, int margin = 20)
    {
        try
        {
            var screen = w.Screens.Primary ?? w.Screens.All.FirstOrDefault();
            if (screen == null) return;
            var wa = screen.WorkingArea;                 // 物理像素
            double scale = screen.Scaling <= 0 ? 1 : screen.Scaling;

            double maxW = wa.Width / scale - margin * 2;  // DIP
            double maxH = wa.Height / scale - margin * 2;
            if (w.Width > maxW) w.Width = Math.Max(560, maxW);
            if (w.Height > maxH) w.Height = Math.Max(400, maxH);

            int pw = (int)Math.Round(w.Width * scale);
            int ph = (int)Math.Round(w.Height * scale);
            if (FixedPosition is { } fp)
            {
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Position = fp;
            }
            else
            {
                w.Position = new PixelPoint(
                    wa.X + Math.Max(0, (wa.Width - pw) / 2),
                    wa.Y + Math.Max(0, (wa.Height - ph) / 2));
            }
        }
        catch { }
    }
}
