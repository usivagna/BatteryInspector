using BatteryInspector.Controls;
using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Views;

/// <summary>How worn the battery is.</summary>
public sealed partial class HealthView : UserControl
{
    private HealthInsight? shown;

    public HealthView() => InitializeComponent();

    internal void Show(PowerMonitor source)
    {
        HealthInsight health = source.Health;
        if (shown is not null && health.Percent == shown.Percent && health.Runtime == shown.Runtime &&
            health.Facts.SequenceEqual(shown.Facts) && health.Trend.SequenceEqual(shown.Trend))
        {
            return;
        }
        shown = health;
        Banner.Show(health.Severity, health.Title, health.Detail);

        CapacityPanel.Visibility = Visible(health.Percent is not null);
        if (health.Percent is { } percent)
        {
            NowColumn.Width = new(percent, GridUnitType.Star);
            LostColumn.Width = new(100 - percent, GridUnitType.Star);
            NowText.Text = health.Now;
            NewText.Text = health.New;
        }

        Facts.Children.Clear();
        AddFact(health.Runtime, "\uE916");
        foreach (Fact fact in health.Facts)
        {
            AddFact(fact, fact.Title.StartsWith("Battery ", StringComparison.Ordinal) ? "\uE83F" : "\uE8EE");
        }
        FactsPanel.Visibility = Visible(Facts.Children.Count > 0);

        TrendPanel.Visibility = Visible(health.Trend.Count > 0);
        Trend.Show(health.Trend);
        CarePanel.Visibility = Visible(source.Reading.HasBattery);
    }

    private void AddFact(Fact? fact, string glyph)
    {
        if (fact is not null)
        {
            var row = new FactRow { Glyph = glyph, HasLine = Facts.Children.Count > 0 };
            row.Show(fact);
            Facts.Children.Add(row);
        }
    }

    private static Visibility Visible(bool isVisible) => isVisible ? Visibility.Visible : Visibility.Collapsed;
}
