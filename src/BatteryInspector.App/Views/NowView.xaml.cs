using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Views;

/// <summary>What is happening with the power right now.</summary>
public sealed partial class NowView : UserControl
{
    private PowerMonitor? monitor;
    private IReadOnlyList<Detail> numbers = [];

    public NowView() => InitializeComponent();

    internal event Action? HealthRequested;

    internal event Action? HistoryRequested;

    internal event Action? IconTipClosed;

    internal void ShowIconTip()
    {
        // While it is collapsed, it doesn't leave a gap.
        IconTip.Visibility = Visibility.Visible;
        IconTip.IsOpen = true;
    }

    internal void Show(PowerMonitor source)
    {
        monitor = source;
        NowInsight now = source.Now;
        Banner.Show(now.Severity, now.Title, now.Detail, now.Tip);
        MapPanel.Visibility = Visible(now.Map is not null);
        SpeedPanel.Visibility = Visible(now.Speed is not null);
        FactsPanel.Visibility = Numbers.Visibility = Visible(source.Reading.HasBattery);
        if (now is { Map: { } map, Speed: { } speed, Charger: { } charger })
        {
            Map.Show(map);
            Speed.Show(speed);
            ChargerRow.Show(charger);
        }

        HealthInsight health = source.Health;
        LifeRow.Show(health.Runtime);
        HealthRow.Show(new(health.Title, health.Detail, health.Severity));
        SleepRow.Show(source.History?.LastSleep);
        ShowNumbers();
    }

    private void ShowNumbers()
    {
        // The list is made again whenever it changes, so leave it alone while it is closed or still the same.
        if (Numbers.IsExpanded && monitor is not null)
        {
            IReadOnlyList<Detail> latest = Details.From(monitor.Reading);
            if (!latest.SequenceEqual(numbers))
            {
                numbers = latest;
                NumberList.ItemsSource = latest.ToList();
            }
        }
    }

    private void Numbers_Expanding(Expander sender, ExpanderExpandingEventArgs args) => DispatcherQueue.TryEnqueue(ShowNumbers);

    private void Health_Selected() => HealthRequested?.Invoke();

    private void History_Selected() => HistoryRequested?.Invoke();

    private void IconTip_Closed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        IconTip.Visibility = Visibility.Collapsed;
        if (args.Reason == InfoBarCloseReason.CloseButton)
        {
            IconTipClosed?.Invoke();
        }
    }

    private static Visibility Visible(bool isVisible) => isVisible ? Visibility.Visible : Visibility.Collapsed;
}
