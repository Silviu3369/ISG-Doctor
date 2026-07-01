using System.Windows;
using System.Windows.Input;

namespace ISGDoctor.App.ViewModels;

/// <summary>Async ICommand that disables itself while running.
/// RaiseCanExecuteChanged is marshaled to the UI dispatcher — CommandManager
/// requeries on the UI thread, so recomputing CanExecute off-thread throws.</summary>
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _canExecute;
    private bool _isRunning;

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => !_isRunning && (_canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter)) return;
        _isRunning = true;
        RaiseCanExecuteChanged();
        try { await _execute().ConfigureAwait(true); }
        finally
        {
            _isRunning = false;
            RaiseCanExecuteChanged();
        }
    }

    public event EventHandler? CanExecuteChanged;

    public void RaiseCanExecuteChanged()
    {
        var app = Application.Current;
        if (app?.Dispatcher is { } d && !d.CheckAccess())
            d.Invoke(() => CanExecuteChanged?.Invoke(this, EventArgs.Empty));
        else
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
