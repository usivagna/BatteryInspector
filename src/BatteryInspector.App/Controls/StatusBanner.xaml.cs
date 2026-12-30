using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Controls;

public sealed partial class StatusBanner : UserControl
{
    /// <summary>With less room, the word for the level goes above the title instead of next to it.</summary>
    private const double RoomForLevel = 520;

    private Severity severity;

    public StatusBanner() => InitializeComponent();

    /// <summary>For the flyout, which has less room.</summary>
    public bool IsCompact
    {
        get => Sign.Width < 36;
        set
        {
            Sign.Width = Sign.Height = value ? 28 : 36;
            Shape.Padding = value ? new(14, 12, 14, 12) : new(20, 16, 20, 16);
            TitleText.Style = (Style)Application.Current.Resources[value ? "SubtitleTextBlockStyle" : "PageTitleStyle"];
            DetailText.Style = TipText.Style = (Style)Application.Current.Resources[value ? "SecondaryTextStyle" : "PageDetailStyle"];
            TipText.Foreground = TitleText.Foreground;
        }
    }

    internal void Show(Severity level, string title, string detail, string? tip = null)
    {
        severity = level;
        Sign.Show(severity);
        TitleText.Text = title;
        DetailText.Text = Words.KeepTogether(detail);
        TipText.Text = Words.KeepTogether(tip ?? "");
        TipText.Visibility = tip is null ? Visibility.Collapsed : Visibility.Visible;
        LevelText.Text = LevelAbove.Text = SeverityIcon.WordFor(severity);
        VisualStateManager.GoToState(this, severity.ToString(), useTransitions: false);
        PlaceLevel();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => PlaceLevel();

    private void PlaceLevel()
    {
        bool stands = severity is Severity.Warning or Severity.Problem, fits = ActualWidth >= RoomForLevel;
        LevelText.Visibility = stands && fits ? Visibility.Visible : Visibility.Collapsed;
        LevelAbove.Visibility = stands && !fits ? Visibility.Visible : Visibility.Collapsed;
    }
}
