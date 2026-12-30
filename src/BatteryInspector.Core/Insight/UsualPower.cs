using BatteryInspector.Core.History;

namespace BatteryInspector.Core.Insight;

/// <summary>From one number of watts to another.</summary>
public readonly record struct WattRange(double Low, double High)
{
    public bool Contains(double watts) => watts >= Low && watts <= High;
}

/// <summary>
/// What is normal for this laptop. No PC says how fast it should charge, so this works it out from how fast it has
/// charged before, or from the size of its battery until there is enough to go on.
/// </summary>
public sealed class UsualPower
{
    // Around the full speed. A laptop that someone is using often charges at not much more than half of it.
    private const double Low = 0.5;
    private const double High = 1.2;

    /// <summary>Watts into the battery while it is less than three quarters full.</summary>
    private readonly double? fullSpeed;

    /// <summary>The range to use when only the size of the battery is known, as a share of that size per hour.</summary>
    private static readonly WattRange BySize = new(0.35, 0.9);

    private readonly double? design;

    private UsualPower(double? fullSpeed, double? design, WattRange? inUse, bool isLearned)
    {
        this.fullSpeed = fullSpeed;
        this.design = design;
        InUse = inUse;
        IsLearned = isLearned;
    }

    /// <summary>True when the charging speed comes from this laptop's own history.</summary>
    public bool IsLearned { get; }

    /// <summary>Watts this laptop usually takes from the battery while someone uses it, or null when it hasn't been used on battery enough to tell.</summary>
    public WattRange? InUse { get; }

    /// <summary>Watts at full speed, or null when nothing is known about the battery.</summary>
    internal double? FullSpeed => fullSpeed ?? design * 0.6;

    /// <param name="recorded">Charging speeds this app saw below three quarters, in watts, one for each minute.</param>
    /// <param name="design">Watt-hours the battery held when new.</param>
    public static UsualPower Learn(PowerHistory history, IReadOnlyList<double> recorded, double? design)
    {
        // Half an hour of real measurements beats averages from Windows' report.
        double? speed = recorded.Count >= 30 ? Percentile(recorded, 0.75) : null;
        if (speed is null)
        {
            List<double> earlier = [.. history.Usage.Select(FullSpeedDuring).OfType<double>()];
            speed = earlier.Count >= 3 ? Percentile(earlier, 0.75) : null;
        }

        // A laptop that has only ever met weak chargers would make slow charging look normal. This little takes more than
        // four hours to fill a battery.
        if (speed < design / 4)
        {
            speed = null;
        }
        return new(speed, design, UseIn(history), speed is not null);
    }

    /// <summary>The normal charging speed at a level, which drops as the battery fills up.</summary>
    public WattRange? ChargingAt(double level)
    {
        double share = ChargeCurve.SpeedAt(level);
        return fullSpeed is { } speed ? new(speed * Low * share, speed * High * share)
            : design is { } size ? new(size * BySize.Low * share, size * BySize.High * share)
            : null;
    }

    /// <summary>
    /// The full speed behind the average of one stretch of charging. The average itself is lower if part of it was near
    /// the top. Once the battery is full, the time says nothing, so those stretches don't count.
    /// </summary>
    private static double? FullSpeedDuring(UsageEntry entry)
    {
        double from = 100.0 * entry.StartCapacity / entry.FullCapacity, to = 100.0 * entry.EndCapacity / entry.FullCapacity;
        double hours = (entry.End - entry.Start).TotalHours;
        return entry.PluggedIn && to - from >= 3 && to <= 96 && hours >= 1 / 20.0
            ? ChargeCurve.Time(from, to, entry.FullCapacity / 1000.0, fullSpeed: 1).TotalHours / hours
            : null;
    }

    private static WattRange? UseIn(PowerHistory history)
    {
        var spells = new List<(double Watts, double Hours)>();
        foreach (UsageEntry entry in history.Usage)
        {
            double hours = (entry.End - entry.Start).TotalHours;
            double watts = (entry.StartCapacity - entry.EndCapacity) / 1000.0 / hours;
            if (entry is { Kind: UsageKind.InUse, PluggedIn: false } && hours >= 1 / 12.0 && watts > 0)
            {
                spells.Add((watts, hours));
            }
        }
        if (spells.Sum(s => s.Hours) < 1)
        {
            return null;
        }

        // Most of the time it falls between these two. Long spells count for more than short ones.
        spells.Sort();
        return new(At(0.15), At(0.85));

        double At(double share)
        {
            double left = share * spells.Sum(s => s.Hours);
            foreach ((double watts, double hours) in spells)
            {
                left -= hours;
                if (left <= 0)
                {
                    return watts;
                }
            }
            return spells[^1].Watts;
        }
    }

    private static double Percentile(IReadOnlyList<double> values, double share)
    {
        double[] sorted = [.. values.Order()];
        double place = share * (sorted.Length - 1);
        int below = (int)place;
        return below + 1 < sorted.Length ? sorted[below] + (sorted[below + 1] - sorted[below]) * (place - below) : sorted[below];
    }
}
