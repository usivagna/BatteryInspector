using BatteryInspector.Tray;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace BatteryInspector;

/// <summary>The part of the app with windows. It only exists once someone wanted to see one.</summary>
public partial class App : Application
{
    /// <summary>How long to keep WinUI ready for the next click before giving its memory back.</summary>
    private static readonly TimeSpan StaysReady = TimeSpan.FromMinutes(2);

    private readonly Request first;
    private readonly PowerMonitor monitor;
    private readonly TrayWindow tray;
    private readonly Settings settings;
    private DispatcherQueueTimer? rest;
    private MainWindow? window;
    private FlyoutWindow? flyout;

    private App(Request first, PowerMonitor monitor, TrayWindow tray, Settings settings)
    {
        this.first = first;
        this.monitor = monitor;
        this.tray = tray;
        this.settings = settings;
        InitializeComponent();
    }

    /// <summary>Shows what was asked for, and returns when the app exits.</summary>
    internal static void Run(Request first, PowerMonitor monitor, TrayWindow tray, Settings settings)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App(first, monitor, tray, settings);
        });
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // The icon stays when the last window is closed.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        rest = DispatcherQueue.GetForCurrentThread().CreateTimer();
        rest.Interval = StaysReady;
        rest.IsRepeating = false;
        rest.Tick += (_, _) => Rest();

        tray.Requested += Open;
        tray.ExitRequested += Exit;
        Open(first);
    }

    private void Open(Request request)
    {
        if (request == Request.Flyout && window is null)
        {
            if (flyout is null)
            {
                flyout = new FlyoutWindow(monitor, tray);
                flyout.OpenRequested += () => Open(Request.Window);
                flyout.IsShownChanged += WindowsChanged;
            }
            flyout.Toggle();
            return;
        }

        // The window shows everything the flyout does, so there is no use for both.
        flyout?.Dismiss();
        if (window is null)
        {
            window = new MainWindow(monitor, tray, settings);
            window.Closed += (_, _) =>
            {
                window = null;
                if (!settings.ShowIcon)
                {
                    Exit();
                    return;
                }
                tray.SayItKeepsRunning();
                WindowsChanged();
            };
        }
        window.Show();
        WindowsChanged();
    }

    private void WindowsChanged()
    {
        bool isLooking = window is not null || flyout?.IsShown == true;
        monitor.Watch(isLooking);
        if (isLooking)
        {
            rest?.Stop();
        }
        else
        {
            rest?.Start();
        }
    }

    private void Rest()
    {
        if (window is null && flyout?.IsShown != true && !Program.IsSample)
        {
            Program.StartOver();
            Exit();
        }
    }
}
