using System.Windows.Media;
using ISGDoctor.Core.Models;

namespace ISGDoctor.App.ViewModels;

/// <summary>One row in the sidebar category list. Shows a live status dot that
/// fills in as each check finishes during a scan.</summary>
public sealed class CategoryNavViewModel : ObservableObject
{
    public CategoryNavViewModel(string name) => Name = name;

    public string Name { get; }

    private CheckStatus? _status;
    public CheckStatus? Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(DotBrush));
                OnPropertyChanged(nameof(Glyph));
            }
        }
    }

    public string Glyph => _status is null ? "○" : "●";

    public Brush DotBrush => new SolidColorBrush(_status switch
    {
        CheckStatus.Ok      => Color.FromRgb(0x2E, 0xE6, 0xA6),
        CheckStatus.Warning => Color.FromRgb(0xF5, 0xB5, 0x44),
        CheckStatus.Problem => Color.FromRgb(0xFF, 0x5C, 0x5C),
        CheckStatus.Info    => Color.FromRgb(0x38, 0xBD, 0xF8),
        CheckStatus.Skipped => Color.FromRgb(0x7E, 0x94, 0x8D),
        _                   => Color.FromRgb(0x2C, 0x40, 0x39)
    });
}
