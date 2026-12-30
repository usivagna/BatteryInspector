using BatteryInspector.Core.Insight;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BatteryInspector.Controls;

public sealed partial class PlugIcon : UserControl
{
    public PlugIcon() => InitializeComponent();

    internal void Show(PlugKind plug)
    {
        UsbC.Visibility = Visible(plug == PlugKind.UsbC);
        Round.Visibility = Visible(plug is PlugKind.Other or PlugKind.Unknown);
        Nothing.Visibility = Visible(plug == PlugKind.None);
    }

    private static Visibility Visible(bool isVisible) => isVisible ? Visibility.Visible : Visibility.Collapsed;
}
