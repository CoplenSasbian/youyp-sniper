using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace YouypSniper.Domain;

/// <summary>任务持久化：tasks/&lt;id&gt;.json + tasks/&lt;id&gt;.log。</summary>
public static class TaskStore
{
    public static string Dir => Path.Combine(Paths.Root, "tasks");

    static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static List<TaskRecord> LoadAll()
    {
        var list = new List<TaskRecord>();
        try
        {
            if (!Directory.Exists(Dir)) return list;
            foreach (var f in Directory.GetFiles(Dir, "*.json"))
            {
                try
                {
                    var rec = JsonSerializer.Deserialize<TaskRecord>(File.ReadAllText(f), Opts);
                    if (rec?.Def == null) continue;
                    if (rec.State == TaskStates.Running)   // 上次异常退出，视为已停止
                    {
                        rec.State = TaskStates.Stopped;
                        rec.EndedAt ??= DateTime.Now;
                    }
                    list.Add(rec);
                }
                catch { }
            }
        }
        catch { }
        return list.OrderByDescending(r => r.Def.CreatedAt).ToList();
    }

    /// <summary>按 id 读单条（详情页跟着后台写盘走，保证看到的是最新的）。</summary>
    public static TaskRecord? Load(string id)
    {
        try
        {
            string p = Path.Combine(Dir, id + ".json");
            if (!File.Exists(p)) return null;
            var rec = JsonSerializer.Deserialize<TaskRecord>(File.ReadAllText(p), Opts);
            return rec?.Def == null ? null : rec;
        }
        catch { return null; }
    }

    public static void Save(TaskRecord rec)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, rec.Def.Id + ".json"), JsonSerializer.Serialize(rec, Opts));
        }
        catch { }
    }

    public static void Delete(string id)
    {
        try
        {
            File.Delete(Path.Combine(Dir, id + ".json"));
            File.Delete(Path.Combine(Dir, id + ".log"));
        }
        catch { }
    }

    public static void Log(string id, string line)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(Path.Combine(Dir, id + ".log"),
                "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line + Environment.NewLine);
        }
        catch { }
    }

    public static string TailLog(string id, int maxLines = 200)
    {
        try
        {
            string p = Path.Combine(Dir, id + ".log");
            if (!File.Exists(p)) return "";
            var lines = File.ReadAllLines(p);
            return string.Join(Environment.NewLine, lines.Skip(Math.Max(0, lines.Length - maxLines)));
        }
        catch { return ""; }
    }
}
