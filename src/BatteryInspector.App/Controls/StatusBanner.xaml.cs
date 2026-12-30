using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Controls;

public sealed partial class StatusBanner : UserControl
{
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

    internal void Show(Severity severity, string title, string detail, string? tip = null)
    {
        Sign.Show(severity);
        TitleText.Text = title;
        DetailText.Text = Words.KeepTogether(detail);
        TipText.Text = Words.KeepTogether(tip ?? "");
        TipText.Visibility = tip is null ? Visibility.Collapsed : Visibility.Visible;
        LevelText.Text = SeverityIcon.WordFor(severity);
        VisualStateManager.GoToState(this, severity.ToString(), useTransitions: false);
    }
}
