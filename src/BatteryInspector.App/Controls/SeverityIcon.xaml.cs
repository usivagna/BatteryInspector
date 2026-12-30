using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Controls;

public sealed partial class SeverityIcon : UserControl
{
    public SeverityIcon() => InitializeComponent();

    /// <summary>The word that goes with each sign.</summary>
    internal static string WordFor(Severity severity) => severity switch
    {
        Severity.Good => "All good",
        Severity.Warning => "Warning",
        Severity.Problem => "Problem",
        _ => "Information",
    };

    internal void Show(Severity severity)
    {
        InfoSign.Visibility = Visible(severity == Severity.Info);
        GoodSign.Visibility = Visible(severity == Severity.Good);
        WarningSign.Visibility = Visible(severity == Severity.Warning);
        ProblemSign.Visibility = Visible(severity == Severity.Problem);
        AutomationProperties.SetName(this, WordFor(severity));
    }

    private static Visibility Visible(bool isVisible) => isVisible ? Visibility.Visible : Visibility.Collapsed;
}
