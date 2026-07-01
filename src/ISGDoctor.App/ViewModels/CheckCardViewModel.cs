using System.Windows.Media;
using ISGDoctor.Core.Models;

namespace ISGDoctor.App.ViewModels;

/// <summary>View model for one result card. Maps a CheckResult to display state
/// (accent color + glyph per status). Read-only; built from a finished result.</summary>
public sealed class CheckCardViewModel : ObservableObject
{
    public CheckCardViewModel(CheckResult result)
    {
        Category = result.Category;
        Summary = string.IsNullOrWhiteSpace(result.Error) ? result.Summary : result.Error!;
        Status = result.Status;
        Items = result.Items.Select(i => new CheckItemViewModel(i)).ToList();
        HasFix = result.RecommendedRepairs.Count > 0;
    }

    public string Category { get; }
    public string Summary { get; }
    public CheckStatus Status { get; }
    public IReadOnlyList<CheckItemViewModel> Items { get; }

    /// <summary>True when the scan flagged a one-click fix for this category.</summary>
    public bool HasFix { get; }
    public string FixHint => "▸ fix available in REPAIR";

    public string Glyph => Status switch
    {
        CheckStatus.Ok => "OK",
        CheckStatus.Problem => "!!",
        CheckStatus.Warning => "!",
        CheckStatus.Skipped => "--",
        _ => "i"
    };

    public Brush StatusBrush => new SolidColorBrush(Status switch
    {
        CheckStatus.Ok => Color.FromRgb(0x2E, 0xE6, 0xA6),
        CheckStatus.Info => Color.FromRgb(0x38, 0xBD, 0xF8),
        CheckStatus.Warning => Color.FromRgb(0xF5, 0xB5, 0x44),
        CheckStatus.Problem => Color.FromRgb(0xFF, 0x5C, 0x5C),
        _ => Color.FromRgb(0x7E, 0x94, 0x8D)
    });
}
