using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Controls;

public sealed partial class Chip : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(Chip), new PropertyMetadata("", (d, _) => ((Chip)d).Update()));

    public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(
        nameof(Severity), typeof(Severity), typeof(Chip), new PropertyMetadata(Severity.Info, (d, _) => ((Chip)d).Update()));

    public Chip()
    {
        InitializeComponent();
        Loaded += (_, _) => Update();
    }

    /// <summary>The chip hides when there is nothing to say.</summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public Severity Severity
    {
        get => (Severity)GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    internal void Show(string? text, Severity severity)
    {
        Text = text ?? "";
        Severity = severity;
    }

    private void Update()
    {
        Visibility = Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Label.Text = Text;
        Sign.Show(Severity);
        Sign.Visibility = Severity is Severity.Warning or Severity.Problem ? Visibility.Visible : Visibility.Collapsed;
        VisualStateManager.GoToState(this, Severity.ToString(), useTransitions: false);
    }
}