using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace YouypSniper.Ui;

public partial class MainWindow
{
    public MainWindow()
    {
        InitializeComponent();
        Closing += (_, _) => (DataContext as MainViewModel)?.Shutdown();
        Loaded += (_, _) => (DataContext as MainViewModel)?.InitTasks();
    }

    public void ShowPage(int index)
    {
        if (index >= 0 && index < NavList.Items.Count) NavList.SelectedIndex = index;
    }

    public void GoTasks(object sender, RoutedEventArgs e) => ShowPage(1);

    public void OpenPicker(string? keyword = null) => (DataContext as MainViewModel)?.OpenPickerWith(keyword);

    private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NavList == null || PageHome == null) return;
        int idx = NavList.SelectedIndex;
        PageHome.Visibility = idx == 0 ? Visibility.Visible : Visibility.Collapsed;
        PageTasks.Visibility = idx == 1 ? Visibility.Visible : Visibility.Collapsed;
        PageUsers.Visibility = idx == 2 ? Visibility.Visible : Visibility.Collapsed;
        PageBrowse.Visibility = idx == 3 ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = idx == 4 ? Visibility.Visible : Visibility.Collapsed;
    }

}
