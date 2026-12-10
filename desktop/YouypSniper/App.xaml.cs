using System;
using System.IO;
using System.Windows;
using YouypSniper.Domain;
using YouypSniper.Ui;

namespace YouypSniper;

public partial class App : Application
{
    static App()
    {
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            try { File.WriteAllText(Path.Combine(Paths.Root, "uuyp-crash.log"), e.ExceptionObject.ToString()); } catch { }
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (s, e2) =>
        {
            try { File.WriteAllText(Path.Combine(Paths.Root, "uuyp-crash.log"), e2.Exception.ToString()); } catch { }
            e2.Handled = true;
        };
        Wpf.Ui.Appearance.ApplicationThemeManager.Apply(Wpf.Ui.Appearance.ApplicationTheme.Dark);

        var vm = new MainViewModel();
        var win = new MainWindow { DataContext = vm };
        win.Show();
    }
}
