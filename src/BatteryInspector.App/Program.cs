using BatteryInspector.Core.Reading;
using BatteryInspector.Tray;

namespace BatteryInspector;

/// <summary>What someone asked to see.</summary>
internal enum Request { Window, Flyout }

/// <summary>
/// Starts as nothing but an icon next to the clock, which takes about 4 MB of memory. WinUI only loads once there is
/// something to show.
/// </summary>
internal static class Program
{
    private static Mutex? onlyOne;

    /// <summary>Set by "--sample file.json", which shows a made-up laptop.</summary>
    public static bool IsSample { get; private set; }

    [STAThread]
    private static int Main(string[] args)
    {
        int at = Array.IndexOf(args, "--sample");
        IsSample = at >= 0 && at + 1 < args.Length;
        if (!IsSample && !TakeTurn(wait: args.Contains("--again")))
        {
            TrayWindow.ShowTheOneRunning();
            return 0;
        }

        Settings settings = Settings.Load();
        var monitor = new PowerMonitor(IsSample ? SamplePc.Open(args[at + 1]) : new ThisPc(), settings);
        using var tray = new TrayWindow(monitor, settings);
        monitor.Start(tray);

        Request? request = args.Contains("--tray") ? tray.WaitForRequest() : Request.Window;
        if (request is { } first)
        {
            App.Run(first, monitor, tray, settings);
        }
        monitor.Save();
        return 0;
    }

    /// <summary>Gives back the memory that WinUI took, by starting over as just the icon.</summary>
    public static void StartOver()
    {
        onlyOne?.Dispose();
        onlyOne = null;
        System.Diagnostics.Process.Start(Environment.ProcessPath!, "--tray --again")?.Dispose();
    }

    private static bool TakeTurn(bool wait)
    {
        for (int tries = wait ? 50 : 1; tries > 0; tries--)
        {
            onlyOne = new Mutex(false, @"Local\BatteryInspector-b2b2c1f0", out bool isFirst);
            if (isFirst)
            {
                return true;
            }
            onlyOne.Dispose();
            Thread.Sleep(wait ? 100 : 0);
        }
        return false;
    }
}
