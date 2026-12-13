using System;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia.Threading;

namespace YouypSniper.Domain;

/// <summary>
/// 桌面通知：Win32 托盘图标 + 气泡（Win10/11 会渲染成系统通知条），零第三方依赖。
/// 用消息线程上创建的隐藏窗口接收托盘消息，点击图标或气泡可回到主窗口。
/// </summary>
public static class DesktopNotify
{
    public static bool Enabled { get; set; } = true;

    const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    const uint NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_INFO = 0x10, NIF_SHOWTIP = 0x80;
    const uint NIIF_INFO = 0x1;
    const uint NIIF_USER = 0x4;
    const uint NIIF_LARGE_ICON = 0x20;
    const uint WM_APP = 0x8000;
    const uint WM_TRAYICON = WM_APP + 1;
    const int NIN_BALLOONUSERCLICK = 0x0405;
    const int NIN_SELECT = 0x0400;
    const int NIN_KEYSELECT = 0x0401;
    const int WM_LBUTTONUP = 0x0202;
    const int WM_LBUTTONDBLCLK = 0x0203;

    static readonly object Gate = new();
    static IntPtr _hwnd;
    static IntPtr _hicon;
    static IntPtr _hiconLarge;
    static uint _taskbarCreated;
    static bool _added;
    static bool _ready;
    static Thread? _thread;
    static uint _nativeThreadId;
    static Action? _onClick;
    static WndProcDelegate? _wndProc;   // 必须保住引用，否则回调被 GC

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASSEX
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? name);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style,
        int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);

    [DllImport("user32.dll")]
    static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool GetMessage(out MSG msg, IntPtr hWnd, uint min, uint max);

    [DllImport("user32.dll")]
    static extern bool TranslateMessage(ref MSG msg);

    [DllImport("user32.dll")]
    static extern IntPtr DispatchMessage(ref MSG msg);

    [DllImport("user32.dll")]
    static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint RegisterWindowMessage(string name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadIcon(IntPtr inst, IntPtr name);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern uint ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[]? small, uint count);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern bool Shell_NotifyIcon(uint message, ref NOTIFYICONDATAW data);

    static string Trim(string s, int max) =>
        string.IsNullOrEmpty(s) ? "" : (s.Length > max ? s[..max] : s);

    static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_TRAYICON)
        {
            int ev = (int)(lParam.ToInt64() & 0xFFFF);
            if (ev == NIN_BALLOONUSERCLICK || ev == NIN_SELECT || ev == NIN_KEYSELECT
                || ev == WM_LBUTTONUP || ev == WM_LBUTTONDBLCLK)
            {
                var cb = _onClick;
                if (cb != null) Dispatcher.UIThread.Post(() => { try { cb(); } catch { } });
            }
            return IntPtr.Zero;
        }
        if (_taskbarCreated != 0 && msg == _taskbarCreated)
        {
            // 资源管理器重启过，托盘图标没了，重新加一次
            _added = false;
            AddIcon();
            return IntPtr.Zero;
        }
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    static NOTIFYICONDATAW NewData() => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = 1,
        uCallbackMessage = WM_TRAYICON,
        hIcon = _hicon,
        szTip = "悠悠有品 · 免费租狙击助手",
    };

    static void AddIcon()
    {
        if (_hwnd == IntPtr.Zero) return;
        var data = NewData();
        data.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP;
        _added = Shell_NotifyIcon(NIM_ADD, ref data);
    }

    static IntPtr LoadAppIcon(bool large)
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                var icons = new IntPtr[1];
                if (large)
                {
                    if (ExtractIconEx(exe, 0, icons, null, 1) > 0 && icons[0] != IntPtr.Zero) return icons[0];
                }
                else
                {
                    if (ExtractIconEx(exe, 0, null, icons, 1) > 0 && icons[0] != IntPtr.Zero) return icons[0];
                }
            }
        }
        catch { }
        return LoadIcon(IntPtr.Zero, (IntPtr)32512);   // IDI_APPLICATION
    }

    static void Run(object? readyObj)
    {
        var ready = (ManualResetEventSlim)readyObj!;
        try
        {
            _nativeThreadId = GetCurrentThreadId();
            _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
            _wndProc = WndProc;
            var wc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                hInstance = GetModuleHandle(null),
                lpszClassName = "YouypSniperNotifyWnd",
            };
            RegisterClassEx(ref wc);
            // 普通隐藏窗口（不用 message-only）：TaskbarCreated 是广播消息，message-only 窗口收不到
            _hwnd = CreateWindowEx(0, wc.lpszClassName, "YouypSniperNotify", 0,
                0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
            _hicon = LoadAppIcon(false);
            _hiconLarge = LoadAppIcon(true);
            if (_hwnd != IntPtr.Zero) AddIcon();
            _ready = _hwnd != IntPtr.Zero;
        }
        catch
        {
            _ready = false;
        }
        finally
        {
            ready.Set();
        }

        if (!_ready) return;
        while (GetMessage(out var msg, IntPtr.Zero, 0, 0))
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
    }

    static void EnsureThread()
    {
        lock (Gate)
        {
            if (_thread != null) return;
            using var ready = new ManualResetEventSlim(false);
            _thread = new Thread(Run) { IsBackground = true, Name = "DesktopNotify" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start(ready);
            ready.Wait(3000);
        }
    }

    /// <summary>弹出桌面通知；点击图标或气泡可回到主窗口。</summary>
    public static void Show(string title, string message, Action<string>? log = null, Action? onClick = null)
    {
        if (!Enabled) { log?.Invoke("[桌面通知] 已关闭"); return; }
        if (!OperatingSystem.IsWindows()) { log?.Invoke("[桌面通知] 仅支持 Windows"); return; }
        try
        {
            EnsureThread();
            if (!_ready) { log?.Invoke("[桌面通知] 托盘不可用，已跳过"); return; }
            if (onClick != null) _onClick = onClick;
            if (!_added) AddIcon();   // explorer 重启后图标被清掉了，先补上

            var data = NewData();
            data.uFlags = NIF_INFO | NIF_TIP;
            data.szInfoTitle = Trim(title, 63);
            data.szInfo = Trim(message, 255);
            // 气泡用的图标用程序自己的（拿不到就用系统信息图标）
            if (_hiconLarge != IntPtr.Zero)
            {
                data.dwInfoFlags = NIIF_USER | NIIF_LARGE_ICON;
                data.hBalloonIcon = _hiconLarge;
            }
            else
            {
                data.dwInfoFlags = NIIF_INFO;
            }
            data.uTimeoutOrVersion = 10000;
            Shell_NotifyIcon(NIM_MODIFY, ref data);
            log?.Invoke("[桌面通知] " + title + " — " + message.Replace("\n", " "));
        }
        catch (Exception ex)
        {
            log?.Invoke("[桌面通知] 失败: " + ex.Message);
        }
    }

    /// <summary>程序退出时移除托盘图标，避免残影。</summary>
    public static void Shutdown()
    {
        try
        {
            if (_hwnd == IntPtr.Zero) return;
            var data = NewData();
            Shell_NotifyIcon(NIM_DELETE, ref data);
            _added = false;
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
            if (_nativeThreadId != 0) PostThreadMessage(_nativeThreadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
            _nativeThreadId = 0;
            _thread = null;
            _ready = false;
        }
        catch { }
    }
}