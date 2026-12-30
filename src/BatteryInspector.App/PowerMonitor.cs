using BatteryInspector.Core.History;
using BatteryInspector.Core.Insight;
using BatteryInspector.Core.Reading;
using BatteryInspector.Tray;

namespace BatteryInspector;

/// <summary>
/// Keeps an eye on the battery and tells the rest of the app what it means. Reading happens in the background, and
/// everything else on the UI thread.
/// </summary>
internal sealed class PowerMonitor(IPowerSource source, Settings settings)
{
    /// <summary>While someone is looking, or the charger was just plugged in or out.</summary>
    private const int Often = 2_000;

    /// <summary>With just the icon to keep up to date.</summary>
    private const int Seldom = 30_000;

    private static readonly TimeSpan HistoryLasts = TimeSpan.FromMinutes(15);

    private readonly ChargeLog log = new(Path.Combine(Settings.Folder, "charging-speeds.json"));
    private readonly SteadyWatts steady = new();
    private readonly Alerts alerts = new();
    private TrayWindow tray = null!;
    private PowerHistory history = new();
    private UsualPower usual = UsualPower.Learn(new(), [], null);
    private bool hasReading;
    private bool isReading;
    private bool isReadingHistory;
    private bool isWatched;
    private bool isScreenOff;
    private long historyRead;
    private long hurryUntil;

    public IPowerSource Source => source;

    public PowerReading Reading { get; private set; } = new();

    public NowInsight Now { get; private set; } = null!;

    public HealthInsight Health { get; private set; } = null!;

    /// <summary>Null until Windows' records have been read, which takes about a second.</summary>
    public HistoryInsight? History { get; private set; }

    /// <summary>There is a new reading.</summary>
    public event Action? Changed;

    /// <summary>Windows' records were read again.</summary>
    public event Action? HistoryChanged;

    public void Start(TrayWindow window)
    {
        tray = window;
        Take(source.Read());
        ReadHistory();
        SetPace();
    }

    /// <summary>Reads more often while the window or the flyout is open.</summary>
    public void Watch(bool isLooking)
    {
        isWatched = isLooking;
        if (isLooking)
        {
            Read();
            if (Environment.TickCount64 - historyRead > HistoryLasts.TotalMilliseconds)
            {
                ReadHistory();
            }
        }
        SetPace();
    }

    /// <summary>The charger was plugged in or out, or the laptop woke up.</summary>
    public void Hurry()
    {
        hurryUntil = Environment.TickCount64 + 60_000;
        Read();
        SetPace();
    }

    /// <summary>Nobody can see the icon while the screen is off, so let the laptop rest.</summary>
    public void ScreenChanged(bool isOn)
    {
        isScreenOff = !isOn;
        if (isOn)
        {
            Hurry();
        }
        SetPace();
    }

    public async void Read()
    {
        if (isReading)
        {
            return;
        }
        isReading = true;
        PowerReading reading = await Task.Run(source.Read).ConfigureAwait(false);
        tray.Post(() =>
        {
            isReading = false;
            Take(reading);
            if (hurryUntil != 0 && Environment.TickCount64 > hurryUntil)
            {
                hurryUntil = 0;
                SetPace();
            }
        });
    }

    public async void ReadHistory()
    {
        if (isReadingHistory)
        {
            return;
        }
        isReadingHistory = true;
        PowerHistory read = await Task.Run(source.ReadHistory).ConfigureAwait(false);
        tray.Post(() =>
        {
            isReadingHistory = false;
            historyRead = Environment.TickCount64;
            history = read;
            usual = UsualPower.Learn(history, log.Speeds, Reading.Design);
            History = HistoryInsight.From(history, usual, Reading.Time);
            Explain();
            HistoryChanged?.Invoke();

            // Reading thousands of records took memory that the icon alone has no use for.
            if (!isWatched)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            }
        });
    }

    public void Save() => log.Save();

    private void Take(PowerReading reading)
    {
        bool isNews = hasReading && Reading.PluggedIn != reading.PluggedIn;
        hasReading = true;
        Reading = reading;
        steady.Add(reading);
        if (!Program.IsSample)
        {
            log.Add(reading);
        }

        // What happened until now becomes a session once the charger is plugged in or out.
        if (isNews && isWatched)
        {
            ReadHistory();
        }
        Explain();

        // Someone who has the window open already sees it there.
        if (alerts.IsDue(Now, DateTimeOffset.Now) && settings.TellsProblems && !isWatched)
        {
            tray.Tell(Now.Severity, Now.Title, Now.Tip ?? Now.Detail);
        }
    }

    private void Explain()
    {
        Now = NowInsight.From(Reading, steady, usual, source.PcName);
        Health = HealthInsight.From(Reading, history);
        tray.Update();
        Changed?.Invoke();
    }

    private void SetPace() => tray.SetTimer(isScreenOff ? 0 : isWatched || hurryUntil != 0 ? Often : Seldom);
}
