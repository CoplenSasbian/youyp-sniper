using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace YouypSniper.Ui;

/// <summary>让原生标题栏跟随深色主题（Win10 1809+ 用 20，旧版用 19）。</summary>
public static class WindowTheme
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void Apply(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            try
            {
                IntPtr h = new WindowInteropHelper(window).Handle;
                int on = 1;
                if (DwmSetWindowAttribute(h, 20, ref on, sizeof(int)) != 0)
                    DwmSetWindowAttribute(h, 19, ref on, sizeof(int));
            }
            catch { }
        };
    }
}
