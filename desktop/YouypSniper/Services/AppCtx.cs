using System;
using System.IO;
using YouypSniper.Domain;

namespace YouypSniper;

public static class AppCtx
{
    public static Api Api { get; } = new();
    public static AppConfig Cfg { get; private set; } = null!;
    public static string Token { get; private set; } = "";
    public static string Sid { get; private set; } = "";
    public static long Uid { get; private set; }

    public static void Init()
    {
        Cfg = AppConfig.Load(Paths.Root);
        SkinCatalog.EnsureLoaded(Paths.Root);
        TaskStore.RecoverInterrupted();   // 只在这里把上次异常退出的“运行中”改记为已停止
        ReloadAccount();
        Sid = File.Exists(Cfg.SidPath) ? File.ReadAllText(Cfg.SidPath).Trim() : "";
        if (Sid.Length != 32)
        {
            Sid = Crypto.RandHex(32);
            try { File.WriteAllText(Cfg.SidPath, Sid); } catch { }
        }
    }

    public static void ReloadAccount()
    {
        var acc = AccountStore.Newest(AccountStore.EnsureMigration(Cfg.TokenPath));
        Token = acc?.Token ?? "";
        Uid = acc?.Uid ?? 0;
    }

    public static bool Logged => Token.Length > 0;
}
