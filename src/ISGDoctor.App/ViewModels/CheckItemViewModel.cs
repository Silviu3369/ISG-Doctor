using System.Windows.Media;
using ISGDoctor.Core.Models;

namespace ISGDoctor.App.ViewModels;

/// <summary>Wraps a CheckItem so XAML can bind a per-item status color.</summary>
public sealed class CheckItemViewModel
{
    public CheckItemViewModel(CheckItem item)
    {
        Label = item.Label;
        Value = item.Value;
        Status = item.Status;
    }

    public string Label { get; }
    public string Value { get; }
    public CheckStatus Status { get; }

    public Brush ValueBrush => new SolidColorBrush(Status switch
    {
        CheckStatus.Warning => Color.FromRgb(0xF5, 0xB5, 0x44),
        CheckStatus.Problem => Color.FromRgb(0xFF, 0x5C, 0x5C),
        CheckStatus.Ok => Color.FromRgb(0x2E, 0xE6, 0xA6),
        _ => Color.FromRgb(0xB9, 0xCF, 0xC8)
    });
}
