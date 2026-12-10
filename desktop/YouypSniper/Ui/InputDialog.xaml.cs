using System.Windows;

namespace YouypSniper.Ui;

public partial class InputDialog
{
    public InputDialog()
    {
        InitializeComponent();
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

    public static string? Show(Window owner, string title, string prompt, string initial = "")
    {
        var dlg = new InputDialog { Owner = owner, Title = title };
        dlg.Prompt.Text = prompt;
        dlg.Input.Text = initial;
        dlg.Input.SelectAll();
        dlg.Input.Focus();
        return dlg.ShowDialog() == true ? dlg.Input.Text.Trim() : null;
    }
}
