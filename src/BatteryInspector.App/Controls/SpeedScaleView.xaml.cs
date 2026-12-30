using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace BatteryInspector.Controls;

public sealed partial class SpeedScaleView : UserControl
{
    private SpeedScale? speed;

    public SpeedScaleView() => InitializeComponent();

    internal void Show(SpeedScale current)
    {
        speed = current;
        TitleText.Text = current.Title;
        ValueText.Text = current.Value;
        Verdict.Show(current.Verdict, current.Severity);
        ExplanationText.Text = Words.KeepTogether(current.Explanation);
        HelpText.Text = current.Help;
        Ruler.Visibility = current.Watts is null ? Visibility.Collapsed : Visibility.Visible;
        Place();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Place();

    private void Place()
    {
        double width = Ruler.ActualWidth;
        if (speed is null || width <= 0)
        {
            return;
        }

        double At(double watts) => Math.Clamp(watts / speed.Max, 0, 1) * width;

        Canvas.SetLeft(Marker, Math.Clamp(At(speed.Watts ?? 0) - Marker.Width / 2, 0, width - Marker.Width));

        Zone.Visibility = ZoneText.Visibility = speed.Normal is null ? Visibility.Collapsed : Visibility.Visible;
        if (speed.Normal is { } normal)
        {
            double left = At(normal.Low), right = At(normal.High);
            Canvas.SetLeft(Zone, left);
            Zone.Width = Math.Max(right - left, 14);

            ZoneText.Text = $"Normal: {Words.Watts(normal)}";
            ZoneText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(ZoneText, Math.Clamp((left + right - ZoneText.DesiredSize.Width) / 2, 0, Math.Max(0, width - ZoneText.DesiredSize.Width)));
        }
    }
}
