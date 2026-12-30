using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Controls;

public sealed partial class BatteryIcon : UserControl
{
    public BatteryIcon() => InitializeComponent();

    internal void Show(double level, Severity severity, bool isCharging)
    {
        // Even an almost empty battery shows a sliver.
        Charge.Width = Math.Clamp(46 * level / 100, 3, 46);
        Bolt.Visibility = isCharging ? Visibility.Visible : Visibility.Collapsed;
        VisualStateManager.GoToState(this, severity.ToString(), useTransitions: false);
    }
}
