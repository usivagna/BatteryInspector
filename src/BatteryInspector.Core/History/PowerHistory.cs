namespace BatteryInspector.Core.History;

public enum UsageKind
{
    InUse,
    Asleep,

    /// <summary>Hibernated or turned off, or in the kind of sleep that older laptops have. Windows' report can't tell them apart.</summary>
    Suspended,
}

/// <summary>A stretch of time in which the laptop did one thing.</summary>
public sealed record UsageEntry
{
    public DateTimeOffset Start { get; init; }

    public DateTimeOffset End { get; init; }

    public UsageKind Kind { get; init; }

    public bool PluggedIn { get; init; }

    /// <summary>Milliwatt-hours left at the start.</summary>
    public int StartCapacity { get; init; }

    /// <summary>Milliwatt-hours left at the end.</summary>
    public int EndCapacity { get; init; }

    /// <summary>Milliwatt-hours when fully charged, as measured at the time.</summary>
    public int FullCapacity { get; init; }
}

/// <summary>How much the battery could hold on one day, in milliwatt-hours.</summary>
public sealed record CapacityEntry
{
    public DateOnly Date { get; init; }

    public int FullCapacity { get; init; }

    public int DesignCapacity { get; init; }
}

public enum PowerEventKind
{
    /// <summary>The laptop went to sleep with the screen off, still connected. The code is a POWER_MONITOR_REQUEST_REASON.</summary>
    StandbyStarted,

    /// <summary>It woke up from that. The code is a POWER_MONITOR_REQUEST_REASON.</summary>
    StandbyEnded,

    /// <summary>Windows started. The code is 0 after being turned off, 1 for a fast startup and 2 after hibernating.</summary>
    Started,

    /// <summary>The last time it was turned off, Windows didn't get to shut down.</summary>
    StoppedUnexpectedly,
}

/// <summary>Something from Windows' system log that explains a stretch of time.</summary>
public sealed record PowerEvent
{
    public DateTimeOffset Time { get; init; }

    public PowerEventKind Kind { get; init; }

    public int Code { get; init; }
}

/// <summary>What Windows remembers about the battery.</summary>
public sealed record PowerHistory
{
    public IReadOnlyList<UsageEntry> Usage { get; init; } = [];

    public IReadOnlyList<CapacityEntry> Capacity { get; init; } = [];

    public IReadOnlyList<PowerEvent> Events { get; init; } = [];

    /// <summary>How long a full charge lasts the way this laptop is used, as worked out by Windows.</summary>
    public TimeSpan? FullChargeLasts { get; init; }

    /// <summary>The same, for the capacity the battery had when new.</summary>
    public TimeSpan? NewChargeLasted { get; init; }
}
