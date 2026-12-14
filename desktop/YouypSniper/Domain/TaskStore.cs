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
                    list.Add(rec);
                }
                catch { }
            }
        }
        catch { }
        return list.OrderByDescending(r => r.Def.CreatedAt).ToList();
    }

    /// <summary>程序启动时调用一次：把上次异常退出遗留的“运行中”改记为已停止。
    /// 不能在 LoadAll 里做——界面运行期间也会反复读盘，真在跑的任务会被误判成已停止。</summary>
    public static void RecoverInterrupted()
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            foreach (var f in Directory.GetFiles(Dir, "*.json"))
            {
                try
                {
                    var rec = JsonSerializer.Deserialize<TaskRecord>(File.ReadAllText(f), Opts);
                    if (rec?.Def == null || rec.State != TaskStates.Running) continue;
                    rec.State = TaskStates.Stopped;
                    rec.EndedAt ??= DateTime.Now;
                    if (rec.FailReason.Length == 0) rec.FailReason = "程序退出";
                    Save(rec);
                }
                catch { }
            }
        }
        catch { }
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

    static readonly object SaveGate = new();

    public static void Save(TaskRecord rec)
    {
        // 先写临时文件再替换：界面每秒读盘时不会读到写了一半的 json（否则那一瞬间任务会显示成旧状态/消失）
        lock (SaveGate)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string path = Path.Combine(Dir, rec.Def.Id + ".json");
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(rec, Opts));
                File.Move(tmp, path, overwrite: true);
            }
            catch { }
        }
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
