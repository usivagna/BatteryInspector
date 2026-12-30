using BatteryInspector.Core.History;

namespace BatteryInspector.Core.Insight;

public enum SessionKind { OnBattery, PluggedIn, Asleep, Off }

/// <summary>A stretch of time as a person would remember it, such as "it was plugged in all afternoon".</summary>
public sealed record Session
{
    public DateTimeOffset Start { get; init; }

    public DateTimeOffset End { get; init; }

    public SessionKind Kind { get; init; }

    /// <summary>How full the battery was at the start, from 0 to 100.</summary>
    public double StartLevel { get; init; }

    public double EndLevel { get; init; }

    /// <summary>Watt-hours that went into the battery, or came out when negative.</summary>
    public double WattHours { get; init; }

    /// <summary>What made it go to sleep, as a POWER_MONITOR_REQUEST_REASON, or 0.</summary>
    public int SleepReason { get; init; }

    /// <summary>What woke it up, as a POWER_MONITOR_REQUEST_REASON, or 0.</summary>
    public int WakeReason { get; init; }

    public bool StoppedUnexpectedly { get; init; }

    public TimeSpan Length => End - Start;

    public double Change => EndLevel - StartLevel;

    /// <summary>Average watts into the battery, or out when negative.</summary>
    public double Watts => WattHours / Length.TotalHours;
}

/// <summary>
/// Turns Windows' records into sessions. Windows starts a new record whenever anything changes, so an evening with one
/// loose charger can take thirty of them.
/// </summary>
public static class Sessions
{
    private static readonly TimeSpan TooShort = TimeSpan.FromMinutes(3);

    /// <summary>A restart, or a moment awake during the night, isn't worth breaking a session for.</summary>
    private static readonly TimeSpan TooShortForAPause = TimeSpan.FromMinutes(5);

    /// <summary>How far an event may be from the edge of a session that it explains.</summary>
    private static readonly TimeSpan Nearby = TimeSpan.FromSeconds(90);

    public static IReadOnlyList<Session> From(PowerHistory history)
    {
        var parts = new LinkedList<Part>();
        foreach (UsageEntry entry in history.Usage.OrderBy(e => e.Start))
        {
            Append(parts, new Part(KindOf(entry, history.Events), entry));
        }
        while (Shortest(parts) is { } brief)
        {
            Absorb(parts, brief);
        }
        return [.. parts.Select(p => Describe(p, history.Events))];
    }

    private static SessionKind KindOf(UsageEntry entry, IReadOnlyList<PowerEvent> events)
    {
        // Hibernating also looks like a start, but one with code 2. To the person it was just asleep.
        bool wasOff = entry.Kind == UsageKind.Suspended && events.Any(e =>
            e is { Kind: PowerEventKind.Started, Code: 0 or 1 } && e.Time >= entry.Start && e.Time <= entry.End + Nearby);
        return wasOff ? SessionKind.Off
            : entry.PluggedIn ? SessionKind.PluggedIn
            : entry.Kind == UsageKind.InUse ? SessionKind.OnBattery
            : SessionKind.Asleep;
    }

    private static void Append(LinkedList<Part> parts, Part part)
    {
        if (parts.Last is { } last && last.Value.Kind == part.Kind && part.Start - last.Value.End < TooShort)
        {
            last.Value = last.Value.Through(part);
        }
        else
        {
            parts.AddLast(part);
        }
    }

    private static LinkedListNode<Part>? Shortest(LinkedList<Part> parts)
    {
        LinkedListNode<Part>? found = null;
        for (LinkedListNode<Part>? node = parts.First; parts.Count > 1 && node is not null; node = node.Next)
        {
            Part part = node.Value;
            bool isPause = part.Kind == SessionKind.Off || (node.Previous?.Value.Kind == node.Next?.Value.Kind && part.Kind != SessionKind.PluggedIn);
            if (part.Length < (isPause ? TooShortForAPause : TooShort) && (found is null || part.Length < found.Value.Length))
            {
                found = node;
            }
        }
        return found;
    }

    /// <summary>Gives a short part to the one before it, and joins what is then the same on both sides.</summary>
    private static void Absorb(LinkedList<Part> parts, LinkedListNode<Part> brief)
    {
        if (brief.Previous is { } before)
        {
            before.Value = before.Value.Through(brief.Value);
            parts.Remove(brief);
            if (before.Next is { } after && after.Value.Kind == before.Value.Kind)
            {
                before.Value = before.Value.Through(after.Value);
                parts.Remove(after);
            }
        }
        else if (brief.Next is { } after)
        {
            after.Value = brief.Value.Through(after.Value) with { Kind = after.Value.Kind };
            parts.Remove(brief);
        }
    }

    private static Session Describe(Part part, IReadOnlyList<PowerEvent> events)
    {
        bool asleep = part.Kind == SessionKind.Asleep;
        return new Session
        {
            Start = part.Start,
            End = part.End,
            Kind = part.Kind,
            StartLevel = Math.Min(100, 100.0 * part.StartCapacity / part.StartFull),
            EndLevel = Math.Min(100, 100.0 * part.EndCapacity / part.EndFull),
            WattHours = (part.EndCapacity - part.StartCapacity) / 1000.0,
            SleepReason = asleep ? Reason(PowerEventKind.StandbyStarted, part.Start) : 0,
            WakeReason = asleep ? Reason(PowerEventKind.StandbyEnded, part.End) : 0,
            StoppedUnexpectedly = part.Kind == SessionKind.Off && events.Any(e =>
                e.Kind == PowerEventKind.StoppedUnexpectedly && e.Time >= part.Start && e.Time <= part.End + 2 * Nearby),
        };

        int Reason(PowerEventKind kind, DateTimeOffset time) =>
            events.Where(e => e.Kind == kind && (e.Time - time).Duration() <= Nearby).MinBy(e => (e.Time - time).Duration())?.Code ?? 0;
    }
    private readonly record struct Part(
        SessionKind Kind, DateTimeOffset Start, DateTimeOffset End, int StartCapacity, int EndCapacity, int StartFull, int EndFull)
    {
        public Part(SessionKind kind, UsageEntry entry)
            : this(kind, entry.Start, entry.End, entry.StartCapacity, entry.EndCapacity, entry.FullCapacity, entry.FullCapacity)
        {
        }

        public TimeSpan Length => End - Start;

        public Part Through(Part next) => this with { End = next.End, EndCapacity = next.EndCapacity, EndFull = next.EndFull };
    }
}
