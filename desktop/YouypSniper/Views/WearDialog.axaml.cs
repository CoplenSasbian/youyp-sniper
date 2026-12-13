using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using YouypSniper.Domain;

namespace YouypSniper.Views;

public partial class WearDialog : Window
{
    readonly List<CheckBox> _boxes = new();
    public List<string> Result { get; private set; } = new();

    public WearDialog() : this("", new List<string>()) { }

    public WearDialog(string name, IEnumerable<string> selected)
    {
        InitializeComponent();
        TitleText.Text = name;
        var set = selected.ToHashSet();
        foreach (var w in new[] { "崭新出厂", "略有磨损", "久经沙场", "破损不堪", "战痕累累" })
        {
            var cb = new CheckBox { Content = w, IsChecked = set.Contains(w) };
            _boxes.Add(cb);
            WearHost.Children.Add(cb);
        }
    }

    void OnOk(object? sender, RoutedEventArgs e)
    {
        Result = _boxes.Where(b => b.IsChecked == true).Select(b => b.Content as string ?? "").ToList();
        Close(true);
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

    public static async System.Threading.Tasks.Task<List<string>?> Show(Window owner, string name, IEnumerable<string> selected)
    {
        var dlg = new WearDialog(name, selected);
        var ok = await dlg.ShowDialog<bool>(owner);
        return ok ? dlg.Result : null;
    }
}
