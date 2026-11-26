using CommunityToolkit.Mvvm.ComponentModel;
using PortalBoxImager.Core.Runs;

namespace PortalBoxImager.ViewModels;

/// <summary>One line of the run checklist.</summary>
public sealed partial class StepRow(string title) : ObservableObject
{
    public string Title { get; } = title;

    [ObservableProperty]
    public partial StepStatus Status { get; set; }
}
