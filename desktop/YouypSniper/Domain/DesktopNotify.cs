using System;
using System.Drawing;
using System.Windows.Forms;

namespace YouypSniper.Domain;

/// <summary>桌面通知：托盘气泡（Win10/11 会渲染成系统通知条），无第三方依赖。</summary>
public static class DesktopNotify
{
    static NotifyIcon? _icon;
    static readonly object Gate = new();
    static Action? _onClick;

    public static bool Enabled { get; set; } = true;

    static void EnsureIcon(Action? onClick = null)
    {
        if (_icon != null) return;
        lock (Gate)
        {
            if (_icon != null) return;
            _onClick = onClick;
            Icon appIcon = SystemIcons.Application;
            try
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe))
                {
                    var ico = Icon.ExtractAssociatedIcon(exe);
                    if (ico != null) appIcon = ico;
                }
            }
            catch { }
            _icon = new NotifyIcon
            {
                Icon = appIcon,
                Visible = true,
                Text = "悠悠有品 · 免费租狙击助手",
            };
            _icon.BalloonTipClicked += (_, _) =>
            {
                try { _onClick?.Invoke(); } catch { }
            };
            _icon.DoubleClick += (_, _) =>
            {
                try { _onClick?.Invoke(); } catch { }
            };
        }
    }

    /// <summary>弹出桌面通知；点击图标或通知可回到主窗口。</summary>
    public static void Show(string title, string message, Action<string>? log = null, Action? onClick = null)
    {
        if (!Enabled) { log?.Invoke("[桌面通知] 已关闭"); return; }
        try
        {
            EnsureIcon(onClick);
            _icon!.BalloonTipTitle = title;
            _icon.BalloonTipText = message;
            _icon.BalloonTipIcon = ToolTipIcon.Info;
            _icon.ShowBalloonTip(10000);
            log?.Invoke("[桌面通知] " + title + " — " + message);
        }
        catch (Exception ex)
        {
            log?.Invoke("[桌面通知] 失败: " + ex.Message);
        }
    }

    /// <summary>程序退出时清理托盘图标，避免残影。</summary>
    public static void Shutdown()
    {
        try
        {
            if (_icon != null)
            {
                _icon.Visible = false;
                _icon.Dispose();
                _icon = null;
            }
        }
        catch { }
    }
}
