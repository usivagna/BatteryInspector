using BatteryInspector.Core.Insight;
using BatteryInspector.Tray;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace BatteryInspector;

/// <summary>The essentials, right above the icon next to the clock. It goes away when someone clicks elsewhere.</summary>
public sealed partial class FlyoutWindow : Window
{
    /// <summary>The space Windows' own flyouts leave to the edges of the screen.</summary>
    private const int Gap = 12;

    private readonly PowerMonitor monitor;
    private readonly TrayWindow tray;
    private long dismissed;

    internal FlyoutWindow(PowerMonitor monitor, TrayWindow tray)
    {
        this.monitor = monitor;
        this.tray = tray;
        InitializeComponent();

        AppWindow.IsShownInSwitchers = false;
        var presenter = OverlappedPresenter.Create();
        presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        presenter.IsAlwaysOnTop = true;
        presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
        AppWindow.SetPresenter(presenter);

        monitor.Changed += OnChanged;
        Closed += (_, _) => monitor.Changed -= OnChanged;
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                Dismiss();
            }
        };
        Panel.SizeChanged += (_, _) => Place();
    }

    internal event Action? OpenRequested;

    internal event Action? IsShownChanged;

    internal bool IsShown { get; private set; }

    internal void Toggle()
    {
        // Clicking the icon to close the flyout first makes it lose the focus, which already closes it.
        if (IsShown || Environment.TickCount64 - dismissed < 300)
        {
            Dismiss();
            return;
        }
        IsShown = true;
        OnChanged();
        Place();
        Activate();
        PInvoke.SetForegroundWindow((HWND)WinRT.Interop.WindowNative.GetWindowHandle(this));
        IsShownChanged?.Invoke();
    }

    internal void Dismiss()
    {
        if (IsShown)
        {
            IsShown = false;
            dismissed = Environment.TickCount64;
            AppWindow.Hide();
            IsShownChanged?.Invoke();
        }
    }

    private void OnChanged()
    {
        if (!IsShown)
        {
            return;
        }
        NowInsight now = monitor.Now;
        Banner.Show(now.Severity, now.Title, now.Detail, now.Tip);
        Speed.Visibility = ChargerText.Visibility = now.Speed is null ? Visibility.Collapsed : Visibility.Visible;
        if (now is { Speed: { } speed, Charger: { } charger })
        {
            Speed.Show(speed);
            ChargerText.Text = Words.KeepTogether($"{charger.Title}. {charger.Detail}");
        }
    }

    /// <summary>Puts the flyout next to the icon, on whichever side of the screen the taskbar is.</summary>
    private void Place()
    {
        if (!IsShown)
        {
            return;
        }
        RECT? icon = tray.IconPlace();
        var near = icon is { } i ? new PointInt32((i.left + i.right) / 2, (i.top + i.bottom) / 2) : new PointInt32(int.MaxValue / 2, int.MaxValue / 2);
        RectInt32 screen = DisplayArea.GetFromPoint(near, DisplayAreaFallback.Nearest).WorkArea;

        double scale = PInvoke.GetDpiForWindow((HWND)WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        Panel.Measure(new Size(Panel.Width, double.PositiveInfinity));

        // Windows counts an edge that nobody sees as part of the window, on both sides and below.
        int sides = AppWindow.Size.Width - AppWindow.ClientSize.Width, below = AppWindow.Size.Height - AppWindow.ClientSize.Height;
        int width = (int)Math.Ceiling(Panel.Width * scale) + sides, height = Math.Min((int)Math.Ceiling(Panel.DesiredSize.Height * scale) + below, screen.Height);
        int gap = (int)(Gap * scale), nearest = screen.X + gap - sides / 2;
        int left = Math.Clamp(near.X - width / 2, nearest, Math.Max(nearest, screen.X + screen.Width - width - gap + sides / 2));
        int top = near.Y > screen.Y + screen.Height / 2 ? screen.Y + screen.Height - height - gap + below : screen.Y + gap;
        AppWindow.MoveAndResize(new(left, top, width, height));
    }

    private void Open_Click(object sender, RoutedEventArgs e) => OpenRequested?.Invoke();

    private void Escape_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        Dismiss();
    }
}
