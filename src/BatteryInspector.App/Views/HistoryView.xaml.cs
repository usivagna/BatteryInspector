using BatteryInspector.Controls;
using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

// WinUI gets these lists as plain objects, so the compiler has to be told that they will be used there.
[assembly: WinRT.GeneratedWinRTExposedExternalType(typeof(List<Detail>))]
[assembly: WinRT.GeneratedWinRTExposedExternalType(typeof(List<HistoryDay>))]
[assembly: WinRT.GeneratedWinRTExposedExternalType(typeof(List<HistoryRow>))]

namespace BatteryInspector.Views;

/// <summary>When the laptop was plugged in, used and asleep, and what that did to the battery.</summary>
public sealed partial class HistoryView : UserControl
{
    private PowerMonitor? monitor;

    public HistoryView() => InitializeComponent();

    public static string Glyph(SessionKind kind) => kind switch
    {
        SessionKind.PluggedIn => "\uE945",
        SessionKind.Asleep => "\uE708",
        SessionKind.Off => "\uE7E8",
        _ => "\uE7F8",
    };

    /// <summary>Only what stands out gets a label, or none of them would.</summary>
    public static string NameOf(Severity severity) => severity is Severity.Warning or Severity.Problem ? SeverityIcon.WordFor(severity) : "";

    /// <summary>WinUI can't show the lists that a collection expression makes.</summary>
    public static object ToList(IReadOnlyList<HistoryRow> rows) => rows.ToList();

    internal void Show(PowerMonitor source)
    {
        monitor = source;
        if (source.History is { } history)
        {
            TitleText.Text = history.Title;
            DetailText.Text = Words.KeepTogether(history.Detail);
            ChartPanel.Visibility = history.Usage.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Days.ItemsSource = history.Days.ToList();
            ShowChart();
        }
    }

    private void Range_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => ShowChart();

    private void ShowChart()
    {
        if (monitor?.History is { Usage.Count: > 0 } history)
        {
            DateTimeOffset end = history.Usage[^1].End;
            Chart.Show(history.Usage, end.AddDays(Range.SelectedItem == Day ? -1 : -7), end);
        }
    }
}
