using System.Reflection;
using BatteryInspector.Core.Insight;
using BatteryInspector.Core.Reading;
using BatteryInspector.Tray;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.UI.ViewManagement;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace BatteryInspector;

public sealed partial class MainWindow : Window
{
    /// <summary>In a narrower window the words next to the copy button would push pages out of sight.</summary>
    private const double RoomForCopyText = 560;

    private readonly PowerMonitor monitor;
    private readonly TrayWindow tray;
    private readonly Settings settings;
    private bool isLoadingSettings;

    internal MainWindow(PowerMonitor monitor, TrayWindow tray, Settings settings)
    {
        this.monitor = monitor;
        this.tray = tray;
        this.settings = settings;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon("Assets/AppIcon.ico");
        FitToScreen();

        if (monitor.Source is SamplePc sample)
        {
            SampleBar.Visibility = Visibility.Visible;
            SampleMoments.ItemsSource = sample.Moments.Select(m => m.Name).ToList();
            SampleMoments.SelectedIndex = sample.Moment;
        }
        else if (settings.ShowIcon && !settings.KnowsWhereTheIconIs && monitor.Reading.HasBattery)
        {
            NowPage.ShowIconTip();
        }

        var words = new UISettings();
        SizeChanged += (_, e) => CopyText.Visibility = e.Size.Width < RoomForCopyText * words.TextScaleFactor ? Visibility.Collapsed : Visibility.Visible;

        NowPage.Show(monitor);
        HealthPage.Show(monitor);
        HistoryPage.Show(monitor);
        monitor.Changed += OnChanged;
        monitor.HistoryChanged += OnHistoryChanged;
        Closed += (_, _) =>
        {
            monitor.Changed -= OnChanged;
            monitor.HistoryChanged -= OnHistoryChanged;
        };
    }

    /// <summary>Brings the window to the front, even when it was minimized.</summary>
    internal void Show()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }
        Activate();
        PInvoke.SetForegroundWindow((HWND)WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    /// <summary>Tall enough to see most of the first page, but never larger than the screen.</summary>
    private void FitToScreen()
    {
        double scale = PInvoke.GetDpiForWindow((HWND)WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        RectInt32 screen = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        int width = Math.Min((int)(940 * scale), screen.Width), height = Math.Min((int)(860 * scale), screen.Height);
        AppWindow.MoveAndResize(new(screen.X + (screen.Width - width) / 2, screen.Y + (screen.Height - height) / 2, width, height));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(420 * scale);
            presenter.PreferredMinimumHeight = (int)(400 * scale);
        }
    }

    private void OnChanged()
    {
        NowPage.Show(monitor);
        HealthPage.Show(monitor);
    }

    private void OnHistoryChanged() => HistoryPage.Show(monitor);

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var item = (NavigationViewItem)args.SelectedItem;
        NowPage.Visibility = item == NowItem ? Visibility.Visible : Visibility.Collapsed;
        HealthPage.Visibility = item == HealthItem ? Visibility.Visible : Visibility.Collapsed;
        HistoryPage.Visibility = item == HistoryItem ? Visibility.Visible : Visibility.Collapsed;
        Scroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void NowPage_HealthRequested() => Nav.SelectedItem = HealthItem;

    private void NowPage_HistoryRequested() => Nav.SelectedItem = HistoryItem;

    private void NowPage_IconTipClosed()
    {
        settings.KnowsWhereTheIconIs = true;
        settings.Save();
    }

    private async void Copy_Click(object sender, RoutedEventArgs e)
    {
        var package = new DataPackage();
        package.SetText(Report.Write(monitor.Source.PcName, monitor.Reading, monitor.Now, monitor.Health,
            monitor.History ?? new() { Title = "", Detail = "" }));
        Clipboard.SetContent(package);

        // Without this the text is gone once the app closes.
        Clipboard.Flush();
        CopyIcon.Glyph = "\uE73E";
        CopyText.Text = "Copied";
        await Task.Delay(2000);
        CopyIcon.Glyph = "\uE8C8";
        CopyText.Text = "Copy summary";
    }

    private void Settings_Opening(object sender, object e)
    {
        isLoadingSettings = true;
        ShowIconSwitch.IsOn = settings.ShowIcon;
        StartupSwitch.IsOn = settings.StartsWithWindows;
        TellSwitch.IsOn = settings.TellsProblems;
        StartupSwitch.IsEnabled = TellSwitch.IsEnabled = settings.ShowIcon;
        VersionText.Text = $"Version {Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)}";
        isLoadingSettings = false;
    }

    private void ShowIcon_Toggled(object sender, RoutedEventArgs e)
    {
        if (!isLoadingSettings)
        {
            settings.ShowIcon = ShowIconSwitch.IsOn;
            settings.Save();

            // Without the icon there is nothing to start with Windows, and nowhere for a notification to come from.
            StartupSwitch.IsOn &= settings.ShowIcon;
            StartupSwitch.IsEnabled = TellSwitch.IsEnabled = settings.ShowIcon;
            tray.Update();
        }
    }

    private void Startup_Toggled(object sender, RoutedEventArgs e)
    {
        if (!isLoadingSettings)
        {
            settings.StartsWithWindows = StartupSwitch.IsOn;
        }
    }

    private void Tell_Toggled(object sender, RoutedEventArgs e)
    {
        if (!isLoadingSettings)
        {
            settings.TellsProblems = TellSwitch.IsOn;
            settings.Save();
        }
    }

    private void SampleMoments_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (monitor.Source is SamplePc sample && SampleMoments.SelectedIndex >= 0)
        {
            sample.Moment = SampleMoments.SelectedIndex;
            monitor.Read();
        }
    }

}
