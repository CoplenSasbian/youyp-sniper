using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace YouypSniper.Domain;

/// <summary>打开目录/文件。优先走 Shell.Application COM（由已在运行的 Explorer 执行，
/// 不新建进程、不经 cmd），失败再退回 ShellExecuteEx / 直接启动。</summary>
public static class ShellOpen
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpVerb;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpParameters;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);

    const uint SEE_MASK_FLAG_NO_UI = 0x00000400;

    static string LogPath => Path.Combine(AppContext.BaseDirectory, "shellopen.log");

    static void Trace(string msg)
    {
        try { File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine); }
        catch { }
    }

    static object? CreateShell()
    {
        try
        {
            var t = Type.GetTypeFromProgID("Shell.Application");
            return t == null ? null : Activator.CreateInstance(t);
        }
        catch { return null; }
    }

    static bool ComInvoke(string method, string target)
    {
        try
        {
            var shell = CreateShell();
            if (shell == null) return false;
            shell.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, shell, new object[] { target });
            return true;
        }
        catch (Exception ex) { Trace("COM " + method + " 失败: " + ex.Message); return false; }
    }

    static bool ShellExec(string verb, string target)
    {
        var info = new SHELLEXECUTEINFO
        {
            cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(),
            fMask = SEE_MASK_FLAG_NO_UI,
            lpVerb = verb,
            lpFile = target,
            nShow = 1,
        };
        bool ok = ShellExecuteEx(ref info);
        if (!ok) Trace("ShellExecuteEx(" + verb + ") err=" + Marshal.GetLastWin32Error());
        return ok;
    }

    static string SystemRoot => Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";

    static ProcessStartInfo CleanStart(string exe, string args)
    {
        var psi = new ProcessStartInfo { FileName = exe, Arguments = args, UseShellExecute = false };
        psi.Environment.Clear();
        string root = SystemRoot;
        psi.Environment["SystemRoot"] = root;
        psi.Environment["windir"] = root;
        psi.Environment["PATH"] = Path.Combine(root, "System32") + ";" + root;
        string temp = Path.GetTempPath();
        psi.Environment["TEMP"] = temp;
        psi.Environment["TMP"] = temp;
        psi.Environment["USERPROFILE"] = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        psi.Environment["APPDATA"] = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        psi.Environment["LOCALAPPDATA"] = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        psi.Environment["ComSpec"] = Path.Combine(root, "System32", "cmd.exe");
        return psi;
    }

    public static bool OpenFolder(string dir)
    {
        if (!Directory.Exists(dir)) return false;
        Trace("OpenFolder " + dir);

        if (ComInvoke("Explore", dir)) { Trace("  → COM Explore 成功"); return true; }
        if (ShellExec("explore", dir)) { Trace("  → ShellExecute explore 成功"); return true; }
        if (ShellExec("open", dir)) { Trace("  → ShellExecute open 成功"); return true; }

        try
        {
            string explorer = Path.Combine(SystemRoot, "explorer.exe");
            Process.Start(CleanStart(File.Exists(explorer) ? explorer : "explorer.exe", "\"" + dir + "\""));
            Trace("  → 直接启动 explorer.exe 成功");
            return true;
        }
        catch (Exception ex) { Trace("  → 直接启动失败: " + ex.Message); }
        return false;
    }

    public static bool OpenFile(string path)
    {
        if (!File.Exists(path)) return false;
        Trace("OpenFile " + path);

        if (ComInvoke("ShellExecute", path)) { Trace("  → COM ShellExecute 成功"); return true; }
        if (ShellExec("open", path)) { Trace("  → ShellExecuteEx 成功"); return true; }

        try
        {
            string notepad = Path.Combine(SystemRoot, "System32", "notepad.exe");
            Process.Start(CleanStart(notepad, "\"" + path + "\""));
            Trace("  → 记事本启动成功");
            return true;
        }
        catch (Exception ex) { Trace("  → 记事本失败: " + ex.Message); }
        return false;
    }
}
