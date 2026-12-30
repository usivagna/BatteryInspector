using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Controls;

public sealed partial class FactRow : UserControl
{
    public FactRow() => InitializeComponent();

    /// <summary>Someone chose the row. Only happens when <see cref="LinkName"/> is set.</summary>
    public event Action? Selected;

    public string Glyph
    {
        get => Icon.Glyph;
        set => Icon.Glyph = value;
    }

    /// <summary>Whether a line keeps it apart from the row above.</summary>
    public bool HasLine
    {
        get => Root.BorderThickness.Top > 0;
        set => Root.BorderThickness = new(0, value ? 1 : 0, 0, 0);
    }

    /// <summary>Where the row leads, for people who hear the app instead of seeing it. Without it the row can't be chosen.</summary>
    public string LinkName
    {
        get => AutomationProperties.GetHelpText(Link);
        set
        {
            AutomationProperties.SetHelpText(Link, value);
            Link.Visibility = Chevron.Visibility = Visibility.Visible;

            // The button says it all, so that nobody hears it twice.
            AutomationProperties.SetAccessibilityView(TitleText, AccessibilityView.Raw);
            AutomationProperties.SetAccessibilityView(DetailText, AccessibilityView.Raw);
        }
    }

    /// <summary>Hides the row when there is no fact.</summary>
    internal void Show(Fact? fact)
    {
        Visibility = fact is null ? Visibility.Collapsed : Visibility.Visible;
        if (fact is not null)
        {
            TitleText.Text = Words.KeepTogether(fact.Title);
            DetailText.Text = Words.KeepTogether(fact.Detail);
            bool stands = fact.Severity is Severity.Warning or Severity.Problem;
            Level.Show(stands ? SeverityIcon.WordFor(fact.Severity) : null, fact.Severity);
            AutomationProperties.SetName(Link, $"{(stands ? $"{SeverityIcon.WordFor(fact.Severity)}: " : "")}{fact.Title}. {fact.Detail}");
        }
    }

    private void Link_Click(object sender, RoutedEventArgs e) => Selected?.Invoke();
}
