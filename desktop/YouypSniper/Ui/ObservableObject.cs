using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace YouypSniper.Ui;

public class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name!));
        }
    }

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name!));
}

public sealed class RelayCommand : ICommand
{
    private readonly Func<Task> _run;
    private bool _busy;

    public RelayCommand(Func<Task> run) => _run = run;

    public bool CanExecute(object? parameter) => !_busy;

    public async void Execute(object? parameter)
    {
        if (_busy) return;
        _busy = true;
        try { await _run(); }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("[cmd] " + ex);
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(Domain.Paths.Root, "uuyp-crash.log"), "[RelayCommand] " + ex + Environment.NewLine); } catch { }
        }
        finally
        {
            _busy = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public event EventHandler? CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }
}

public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _run;

    public RelayCommand(Action<T?> run) => _run = run;

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter)
    {
        try { _run(parameter is T t ? t : default); }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("[cmdT] " + ex);
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(Domain.Paths.Root, "uuyp-crash.log"), "[RelayCommand<T>] " + ex + Environment.NewLine); } catch { }
        }
    }

    public event EventHandler? CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }
}
