using System;
using System.IO;

namespace YouypSniper.Domain;

/// <summary>Avalonia 版通知：先写日志，托盘/气泡后续接。</summary>
public static class DesktopNotify
{
    public static bool Enabled { get; set; } = true;

    public static void Show(string title, string message, Action<string>? log = null, Action? onClick = null)
    {
        log?.Invoke("[通知] " + title + " — " + message.Replace("\n", " "));
        try
        {
            File.AppendAllText(Path.Combine(Paths.Root, "notify.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + title + " | " + message + Environment.NewLine);
        }
        catch { }
    }

    public static void Shutdown() { }
}
