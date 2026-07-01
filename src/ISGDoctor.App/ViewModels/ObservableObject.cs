using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace ISGDoctor.App.ViewModels;

/// <summary>INotifyPropertyChanged base with a SetProperty helper.
/// Raises change notifications on the UI dispatcher so background updates are safe.</summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        var app = Application.Current;
        if (app?.Dispatcher is { } d && !d.CheckAccess())
            d.Invoke(() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)));
        else
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
