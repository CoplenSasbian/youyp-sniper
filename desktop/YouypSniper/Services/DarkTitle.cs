using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace YouypSniper;

/// <summary>把窗口的原生标题栏染成深色（Windows 10 1809+ / 11）。</summary>
public static class DarkTitle
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void Apply(Window w)
    {
        w.Opened += (_, __) =>
        {
            try
            {
                var h = w.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (h == IntPtr.Zero) return;
                int on = 1;
                DwmSetWindowAttribute(h, 20, ref on, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
                int caption = 0x001E1E1E;                          // BGR
                DwmSetWindowAttribute(h, 35, ref caption, sizeof(int)); // DWMWA_CAPTION_COLOR
                int text = 0x00E8E8E8;
                DwmSetWindowAttribute(h, 36, ref text, sizeof(int));    // DWMWA_TEXT_COLOR
            }
            catch { }
        };
    }
}
