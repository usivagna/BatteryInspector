using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace BatteryInspector.Controls;

/// <summary>Which way the power goes, seen from the card before the wire.</summary>
internal enum Flow { None, Forward, Back }

public sealed partial class Wire : UserControl
{
    public Wire() => InitializeComponent();

    /// <summary>Whether the cards are below each other instead of side by side.</summary>
    public bool IsVertical
    {
        get => DownPart.Visibility == Visibility.Visible;
        set
        {
            DownPart.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            AcrossPart.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    internal void Show(Flow flow, string? watts, Severity severity)
    {
        AcrossChip.Show(watts, severity);
        DownChip.Show(watts, severity);

        bool flows = flow != Flow.None, back = flow == Flow.Back;
        AcrossArrow.Visibility = DownArrow.Visibility = flows ? Visibility.Visible : Visibility.Collapsed;
        AcrossArrow.HorizontalAlignment = back ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        DownArrow.VerticalAlignment = back ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        AcrossArrow.RenderTransformOrigin = DownArrow.RenderTransformOrigin = new(0.5, 0.5);
        AcrossArrow.RenderTransform = new ScaleTransform { ScaleX = back ? -1 : 1 };
        DownArrow.RenderTransform = new ScaleTransform { ScaleY = back ? -1 : 1 };
        Across.StrokeDashArray = flows ? null : [2, 3];
        Down.StrokeDashArray = flows ? null : [2, 3];
        VisualStateManager.GoToState(this, flows ? severity.ToString() : "Idle", useTransitions: false);
    }
}
