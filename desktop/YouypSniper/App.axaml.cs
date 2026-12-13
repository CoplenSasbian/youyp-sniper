using System;
using System.IO;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace YouypSniper;

public partial class App : Application
{
    static void Trace(string msg)
    {
        try
        {
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "startup.log"),
                DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + Environment.NewLine);
        }
        catch { }
    }

    public override void Initialize()
    {
        Trace("App.Initialize");
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Trace("OnFrameworkInitializationCompleted");
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                AppCtx.Init();
                Trace("AppCtx ok root=" + YouypSniper.Domain.Paths.Root + " logged=" + AppCtx.Logged);
                if (Array.Exists(Environment.GetCommandLineArgs(), a => a == "--test-newtask"))
                {
                    var nt = new Views.NewTaskWindow();
                    desktop.MainWindow = nt;
                    Trace("test newtask as main window");
                }
                else if (Array.Exists(Environment.GetCommandLineArgs(), a => a == "--test-picker"))
                {
                    var pick = new Views.SkinPickerWindow();
                    desktop.MainWindow = pick;
                    Trace("test picker as main window");
                }
                else
                {
                    WindowFit.FixedPosition = new PixelPoint(60, 60);
                    var mw = new MainWindow();
                    WindowFit.Attach(mw);
                    desktop.MainWindow = mw;
                }
            }
            catch (Exception ex)
            {
                Trace("startup FAILED: " + ex);
                throw;
            }

            // 退出时把托盘图标收掉，避免留下残影
            desktop.Exit += (_, __) =>
            {
                try { YouypSniper.Domain.DesktopNotify.Shutdown(); } catch { }
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
