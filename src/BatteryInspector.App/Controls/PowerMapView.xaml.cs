using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Controls;

public sealed partial class PowerMapView : UserControl
{
    /// <summary>Below this there isn't room for three cards next to each other.</summary>
    private const double EnoughWidth = 600;

    private bool? isVertical;

    public PowerMapView() => InitializeComponent();

    internal void Show(PowerMap map)
    {
        Plug.Show(map.Plug);
        ChargerTitle.Text = map.ChargerTitle;
        ChargerDetail.Text = Words.KeepTogether(map.ChargerDetail);
        LaptopTitle.Text = map.LaptopTitle;
        LaptopDetail.Text = map.LaptopDetail;
        BatteryDetail.Text = $"{Words.Percent(map.Level)} full";
        Battery.Show(map.Level, map.BatterySeverity, map.ChargerFeedsBattery);
        ChargerWire.Show(map.ChargerFeedsLaptop ? Flow.Forward : Flow.None, null, Severity.Good);
        BatteryWire.Show(map.ChargerFeedsBattery ? Flow.Forward : map.BatteryFeedsLaptop ? Flow.Back : Flow.None, map.BatteryWatts, map.BatterySeverity);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool vertical = e.NewSize.Width < EnoughWidth;
        if (vertical == isVertical)
        {
            return;
        }
        isVertical = vertical;
        FrameworkElement[] parts = [ChargerCard, ChargerWire, LaptopCard, BatteryWire, BatteryCard];
        for (int i = 0; i < parts.Length; i++)
        {
            Grid.SetColumn(parts[i], vertical ? 0 : i);
            Grid.SetRow(parts[i], vertical ? i : 0);
            Grid.SetColumnSpan(parts[i], vertical ? parts.Length : 1);
        }
        ChargerWire.IsVertical = BatteryWire.IsVertical = vertical;
    }
}
