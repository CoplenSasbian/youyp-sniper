using System.IO;
namespace YouypSniper.Domain;

public static class Paths
{
    public static string LocateRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent!)
        {
            if (File.Exists(Path.Combine(dir.FullName, "config.json"))
                || File.Exists(Path.Combine(dir.FullName, "config.example.json"))
                || Directory.Exists(Path.Combine(dir.FullName, "reference")))
                return dir.FullName;
        }
        return Directory.GetCurrentDirectory();
    }

    public static readonly string Root = LocateRoot();

    public static string Resolve(string p) =>
        string.IsNullOrWhiteSpace(p) ? p
        : Path.IsPathRooted(p) ? p
        : Path.Combine(Root, p);
}
