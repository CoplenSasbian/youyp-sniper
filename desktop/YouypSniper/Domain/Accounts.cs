using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace YouypSniper.Domain;

public sealed class Account
{
    public long Uid { get; set; }
    public string Name { get; set; } = "";
    public string Token { get; set; } = "";
    public DateTime SavedAt { get; set; } = DateTime.Now;

    public DateTime? ExpireAt
    {
        get
        {
            var info = Api.DecodeJwt(Token);
            long? exp = info?.Exp;
            return exp == null ? null : DateTimeOffset.FromUnixTimeSeconds(exp.Value).LocalDateTime;
        }
    }

    public bool IsExpired => ExpireAt is { } t && t <= DateTime.Now;
    public bool IsValid => Token.Length > 0 && !IsExpired;
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "uid " + Uid : Name;
    public string ExpText => ExpireAt is { } t
        ? t.ToString("yyyy-MM-dd HH:mm") + (IsExpired ? "（已过期）" : "")
        : "无过期信息";
}

/// <summary>多账号：accounts/&lt;uid&gt;.json（按保存时间排序，无"当前账号"概念）。</summary>
public static class AccountStore
{
    public static string Dir => Path.Combine(Paths.Root, "accounts");
    static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static List<Account> LoadAll()
    {
        var list = new List<Account>();
        try
        {
            if (Directory.Exists(Dir))
                foreach (var f in Directory.GetFiles(Dir, "*.json"))
                {
                    try
                    {
                        var a = JsonSerializer.Deserialize<Account>(File.ReadAllText(f), Opts);
                        if (a != null && a.Token.Length > 0) list.Add(a);
                    }
                    catch { }
                }
        }
        catch { }
        return list.OrderByDescending(a => a.SavedAt).ToList();
    }

    static string MigratedMarker => Path.Combine(Dir, ".migrated");

    /// <summary>历史 token 只导入一次（写 .migrated 标记），否则删掉账号后会被反复重建。</summary>
    public static List<Account> EnsureMigration(string legacyTokenPath)
    {
        var list = LoadAll();
        if (File.Exists(MigratedMarker)) return list;
        try
        {
            Directory.CreateDirectory(Dir);
            if (list.Count == 0 && File.Exists(legacyTokenPath))
            {
                string token = File.ReadAllText(legacyTokenPath).Trim();
                if (token.Length > 0)
                {
                    var acc = SaveToken(token);
                    if (acc != null) list.Add(acc);
                }
            }
            File.WriteAllText(MigratedMarker, DateTime.Now.ToString("s"));
        }
        catch { }
        return list;
    }

    public static Account? SaveToken(string token)
    {
        var info = Api.DecodeJwt(token);
        if (info?.Id == null) return null;
        var acc = new Account
        {
            Uid = info.Id.Value,
            Name = info.Name ?? "",
            Token = token.Trim(),
            SavedAt = DateTime.Now,
        };
        Save(acc);
        return acc;
    }

    public static void Save(Account acc)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, acc.Uid + ".json"), JsonSerializer.Serialize(acc, Opts));
        }
        catch { }
    }

    public static void Delete(long uid)
    {
        try { File.Delete(Path.Combine(Dir, uid + ".json")); } catch { }
    }

    /// <summary>最近保存的账号（仅用于默认选中，不代表"当前登录"概念）。</summary>
    public static Account? Newest(List<Account>? list = null)
    {
        list ??= LoadAll();
        return list.OrderByDescending(a => a.SavedAt).FirstOrDefault();
    }
}
