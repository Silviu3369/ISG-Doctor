using System.Windows.Media;
using ISGDoctor.Core.Abstractions;

namespace ISGDoctor.App.ViewModels;

public enum RepairStatus { Idle, Running, Done, Failed }

/// <summary>One repair tool card. Wraps an <see cref="IRepairAction"/> and tracks
/// its run state. The actual confirm-and-execute flow lives in MainViewModel (one
/// place to gate the write path); this VM just invokes the delegate it was given.</summary>
public sealed class RepairToolViewModel : ObservableObject
{
    private readonly IRepairAction _action;

    public RepairToolViewModel(IRepairAction action, Func<RepairToolViewModel, Task> run, Func<bool> canRun)
    {
        _action = action;
        RunCommand = new AsyncRelayCommand(() => run(this), () => Status != RepairStatus.Running && canRun());
    }

    public IRepairAction Action => _action;
    public string Id => _action.Id;
    public string Title => _action.Title;
    public string Description => _action.Description;
    public bool RequiresElevation => _action.RequiresElevation;
    public string ElevationTag => _action.RequiresElevation ? "ADMIN" : "USER";

    public AsyncRelayCommand RunCommand { get; }

    private RepairStatus _status = RepairStatus.Idle;
    public RepairStatus Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusBrush));
                RunCommand.RaiseCanExecuteChanged();
            }
        }
    }

    private bool _isRecommended;
    public bool IsRecommended
    {
        get => _isRecommended;
        set
        {
            if (SetProperty(ref _isRecommended, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(StatusBrush));
                OnPropertyChanged(nameof(AccentBrush));
            }
        }
    }

    private string _resultSummary = string.Empty;
    public string ResultSummary
    {
        get => _resultSummary;
        set => SetProperty(ref _resultSummary, value);
    }

    public string StatusText => Status switch
    {
        RepairStatus.Running => "RUNNING",
        RepairStatus.Done    => "DONE",
        RepairStatus.Failed  => "FAILED",
        _                    => IsRecommended ? "RECOMMENDED" : "READY"
    };

    public Brush StatusBrush => new SolidColorBrush(Status switch
    {
        RepairStatus.Running => Color.FromRgb(0x38, 0xBD, 0xF8),
        RepairStatus.Done    => Color.FromRgb(0x2E, 0xE6, 0xA6),
        RepairStatus.Failed  => Color.FromRgb(0xFF, 0x5C, 0x5C),
        _                    => IsRecommended ? Color.FromRgb(0xF5, 0xB5, 0x44) : Color.FromRgb(0x8A, 0xA3, 0x9B)
    });

    /// <summary>Left edge accent — amber when this fix is recommended by the scan.</summary>
    public Brush AccentBrush => new SolidColorBrush(IsRecommended
        ? Color.FromRgb(0xF5, 0xB5, 0x44)
        : Color.FromRgb(0x1F, 0x2E, 0x29));
}
