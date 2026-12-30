using System.Globalization;
using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace BatteryInspector.Controls;

public sealed partial class TrendChart : UserControl
{
    private IReadOnlyList<HealthPoint> points = [];

    public TrendChart() => InitializeComponent();

    internal void Show(IReadOnlyList<HealthPoint> trend)
    {
        points = trend;
        if (points.Count > 0)
        {
            FirstLabel.Text = points[0].Date.ToString("Y", CultureInfo.CurrentCulture);
            LastLabel.Text = "Now";
            AutomationProperties.SetName(this,
                $"From {Words.Percent(points[0].Percent)} in {FirstLabel.Text} to {Words.Percent(points[^1].Percent)} now, compared with a new battery.");
            Draw();
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    private void Draw()
    {
        double width = Plot.ActualWidth, height = Plot.ActualHeight;
        if (points.Count == 0 || width <= 0 || height <= 0)
        {
            return;
        }

        // Starting at zero would make years of wear look flat. The label says where it does start.
        double lowest = Math.Max(0, Math.Floor((points.Min(p => p.Percent) - 10) / 10) * 10);
        BottomLabel.Text = Words.Percent(lowest);
        int first = points[0].Date.DayNumber, days = Math.Max(1, points[^1].Date.DayNumber - first);
        List<Point> line = [.. points.Select(p => new Point((p.Date.DayNumber - first) * width / days, (100 - p.Percent) / (100 - lowest) * height))];

        Curve.Data = Shape(line, isClosed: false);
        Area.Data = Shape([.. line, new(width, height), new(0, height)], isClosed: true);
    }

    private static PathGeometry Shape(IReadOnlyList<Point> corners, bool isClosed)
    {
        var segment = new PolyLineSegment();
        foreach (Point corner in corners.Skip(1))
        {
            segment.Points.Add(corner);
        }
        return new() { Figures = { new PathFigure { StartPoint = corners[0], IsClosed = isClosed, IsFilled = isClosed, Segments = { segment } } } };
    }
}
