using System.Globalization;
using BatteryInspector.Core.History;
using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace BatteryInspector.Controls;

public sealed partial class LevelChart : UserControl
{
    private IReadOnlyList<UsageEntry> usage = [];
    private DateTimeOffset from;
    private DateTimeOffset to;

    public LevelChart() => InitializeComponent();

    /// <param name="all">Oldest first.</param>
    internal void Show(IReadOnlyList<UsageEntry> all, DateTimeOffset start, DateTimeOffset end)
    {
        usage = [.. all.Where(u => u.End > start && u.Start < end)];
        from = start;
        to = end;
        if (usage.Count > 0)
        {
            AutomationProperties.SetName(this,
                $"Battery level over time. The lowest was {Words.Percent(usage.Min(EndLevel))} and the highest {Words.Percent(usage.Max(StartLevel))}. The list below has the details.");
        }
        Draw();
    }

    private static double StartLevel(UsageEntry entry) => Math.Min(100, 100.0 * entry.StartCapacity / entry.FullCapacity);

    private static double EndLevel(UsageEntry entry) => Math.Min(100, 100.0 * entry.EndCapacity / entry.FullCapacity);

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    private double X(DateTimeOffset time) => Math.Clamp((time - from) / (to - from), 0, 1) * Plot.ActualWidth;

    private double Y(double level) => (1 - level / 100) * Plot.ActualHeight;

    private void Draw()
    {
        if (Plot.ActualWidth <= 0 || to <= from)
        {
            return;
        }

        PathGeometry pluggedIn = new(), asleep = new(), curve = new(), days = new();
        PolyLineSegment? line = null;
        DateTimeOffset reached = default;
        foreach (UsageEntry entry in usage)
        {
            double left = X(entry.Start), right = X(entry.End);
            if (entry.PluggedIn || entry.Kind != UsageKind.InUse)
            {
                (entry.PluggedIn ? pluggedIn : asleep).Figures.Add(Box(left, right));
            }

            // A gap in the records shouldn't look like something that happened.
            if (line is null || entry.Start - reached > TimeSpan.FromMinutes(5))
            {
                line = new PolyLineSegment();
                curve.Figures.Add(new() { StartPoint = new(left, Y(LevelAt(entry, from > entry.Start ? from : entry.Start))), IsFilled = false, Segments = { line } });
            }
            line.Points.Add(new(right, Y(EndLevel(entry))));
            reached = entry.End;
        }

        // A time goes under its line, and a day in the middle between two lines.
        TimeLabels.Children.Clear();
        DateTime start = from.LocalDateTime;
        if (to - from < TimeSpan.FromHours(30))
        {
            for (DateTimeOffset time = new(start.Date.AddHours(start.Hour / 4 * 4 + 4)); time < to; time = time.AddHours(4))
            {
                days.Figures.Add(Line(X(time)));
                AddLabel(time.LocalDateTime.ToString("t", CultureInfo.CurrentCulture), X(time), room: null);
            }
        }
        else
        {
            for (DateTimeOffset day = from, next; day < to; day = next)
            {
                next = new(day.LocalDateTime.Date.AddDays(1));
                days.Figures.Add(Line(X(day)));
                AddLabel(next >= to ? "Today" : day.LocalDateTime.ToString("ddd", CultureInfo.CurrentCulture), (X(day) + X(next)) / 2, X(next) - X(day));
            }
        }

        PluggedInBands.Data = pluggedIn;
        AsleepBands.Data = asleep;
        DayLines.Data = days;
        Curve.Data = curve;
        Cursor.Height = Plot.ActualHeight;
    }

    /// <summary>Leaves out what doesn't fit.</summary>
    private void AddLabel(string text, double middle, double? room)
    {
        var label = new TextBlock { Text = text, Style = (Style)Resources["LabelStyle"] };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = label.DesiredSize.Width, left = middle - width / 2;
        if (left >= 0 && left + width <= Plot.ActualWidth && !(width > room))
        {
            Canvas.SetLeft(label, left);
            TimeLabels.Children.Add(label);
        }
    }

    private PathFigure Line(double x) => new()
    {
        StartPoint = new(x, 0),
        IsFilled = false,
        Segments = { new LineSegment { Point = new(x, Plot.ActualHeight) } },
    };

    private PathFigure Box(double left, double right) => new()
    {
        StartPoint = new(left, 0),
        IsClosed = true,
        Segments = { new PolyLineSegment { Points = { new(right, 0), new(right, Plot.ActualHeight), new(left, Plot.ActualHeight) } } },
    };

    private static double LevelAt(UsageEntry entry, DateTimeOffset time) =>
        StartLevel(entry) + (EndLevel(entry) - StartLevel(entry)) * ((time - entry.Start) / (entry.End - entry.Start));

    private void Plot_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        double x = e.GetCurrentPoint(Plot).Position.X;
        DateTimeOffset time = from + (to - from) * Math.Clamp(x / Plot.ActualWidth, 0, 1);
        UsageEntry? entry = usage.LastOrDefault(u => u.Start <= time && u.End >= time);
        Cursor.Visibility = CursorDot.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        if (entry is null)
        {
            Readout.Text = "";
            return;
        }

        double level = LevelAt(entry, time);
        Canvas.SetLeft(Cursor, x);
        Canvas.SetLeft(CursorDot, x - CursorDot.Width / 2);
        Canvas.SetTop(CursorDot, Y(level) - CursorDot.Height / 2);
        string doing = entry.PluggedIn ? "plugged in" : entry.Kind == UsageKind.InUse ? "on battery" : "asleep or off";
        Readout.Text = string.Create(CultureInfo.CurrentCulture, $"{time.LocalDateTime:ddd} {time.LocalDateTime:t}: {Words.Percent(level)}, {doing}");
    }

    private void Plot_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        Cursor.Visibility = CursorDot.Visibility = Visibility.Collapsed;
        Readout.Text = "";
    }
}
