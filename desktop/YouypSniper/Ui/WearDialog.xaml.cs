using System.Collections.Generic;
using System.Linq;
using System.Windows;
using YouypSniper.Domain;

namespace YouypSniper.Ui;

public partial class WearDialog
{
    private readonly List<FacetChip> _chips = new();

    private WearDialog(string skin, IEnumerable<string> current)
    {
        InitializeComponent();
        WindowTheme.Apply(this);
        SkinText.Text = skin;
        var set = current.ToHashSet();
        foreach (var w in Poll.AllWears)
            _chips.Add(new FacetChip { Name = w, IsChecked = set.Count == 0 || set.Contains(w) });
        WearList.ItemsSource = _chips;
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCloseChrome(object sender, RoutedEventArgs e) => DialogResult = false;

    /// <summary>返回选中的磨损；取消返回 null。</summary>
    public static List<string>? Show(Window owner, string skin, IEnumerable<string> current)
    {
        var dlg = new WearDialog(skin, current) { Owner = owner };
        if (dlg.ShowDialog() != true) return null;
        var picked = dlg._chips.Where(c => c.IsChecked).Select(c => c.Name).ToList();
        return picked.Count == 0 ? Poll.AllWears.ToList() : picked;
    }
}
