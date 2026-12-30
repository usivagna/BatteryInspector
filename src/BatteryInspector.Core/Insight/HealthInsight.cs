using System.Globalization;
using BatteryInspector.Core.History;
using BatteryInspector.Core.Reading;

namespace BatteryInspector.Core.Insight;

/// <summary>How much the battery could hold on one day, as a percentage of what it held when new.</summary>
public readonly record struct HealthPoint(DateOnly Date, double Percent);

/// <summary>How worn the battery is, and what that means for the person using it.</summary>
public sealed record HealthInsight
{
    public required string Title { get; init; }

    public required string Detail { get; init; }

    public Severity Severity { get; init; }

    /// <summary>What it holds as a percentage of what it held when new, or null when the battery doesn't say.</summary>
    public double? Percent { get; init; }

    public string Now { get; init; } = "";

    public string New { get; init; } = "";

    public string Lost { get; init; } = "";

    /// <summary>How long a full charge lasts, or null until Windows has seen enough to tell.</summary>
    public Fact? Runtime { get; init; }

    public IReadOnlyList<Fact> Facts { get; init; } = [];

    /// <summary>Empty unless there is enough to draw a line through.</summary>
    public IReadOnlyList<HealthPoint> Trend { get; init; } = [];

    public static HealthInsight From(PowerReading reading, PowerHistory history)
    {
        if (!reading.HasBattery)
        {
            return new() { Title = "This PC doesn't have a battery", Detail = "There is nothing to check." };
        }

        Fact? runtime = DescribeRuntime(history);
        List<Fact> facts = [.. DescribeBatteries(reading)];
        if (reading.Full is not { } full || reading.Design is not (> 0 and { } design))
        {
            return new()
            {
                Title = "This battery doesn't report its health",
                Detail = "It doesn't tell Windows how much it holds, so its wear can't be worked out.",
                Runtime = runtime,
                Facts = facts,
            };
        }

        // New batteries often hold a little more than promised.
        double percent = Math.Min(100, 100 * full / design);
        (string title, string detail, Severity severity) = Math.Round(percent) switch
        {
            >= 95 => ("Your battery is as good as new", $"It holds {Words.Percent(percent)} of what it did when new.", Severity.Good),
            >= 80 => ("Your battery is in good shape", $"It holds {Words.Percent(percent)} of what it did when new. Every battery loses some with age.", Severity.Good),
            >= 60 => ("Your battery is showing its age", $"It holds {Words.Percent(percent)} of what it did when new, so you have to charge more often.", Severity.Info),
            _ => ("Your battery is worn out", $"It holds only {Words.Percent(percent)} of what it did when new. A new battery would make a big difference.", Severity.Warning),
        };
        return new()
        {
            Title = title,
            Detail = detail,
            Severity = severity,
            Percent = percent,
            Now = Words.WattHours(full),
            New = Words.WattHours(design),
            Lost = Words.WattHours(Math.Max(0, design - full)),
            Runtime = runtime,
            Facts = facts,
            Trend = DrawTrend(history, percent, DateOnly.FromDateTime(reading.Time.LocalDateTime)),
        };
    }

    private static Fact? DescribeRuntime(PowerHistory history)
    {
        if (history.FullChargeLasts is not { } now)
        {
            return null;
        }
        const string basis = "That is for the way you have been using it.";
        return new($"A full charge lasts {Words.About(now)}", history.NewChargeLasted is { } before && before > now * 1.05
            ? $"{basis} When the battery was new, it would have been {Words.About(before)}."
            : basis);
    }

    private static IEnumerable<Fact> DescribeBatteries(PowerReading reading)
    {
        if (reading.Batteries is [{ ChargeCycles: { } cycles }])
        {
            yield return new($"Charged {cycles.ToString("N0", CultureInfo.CurrentCulture)} {(cycles == 1 ? "time" : "times")} so far",
                "Counted in full charges, so two half charges make one. Most laptop batteries are built for at least 300.");
        }

        if (reading.Batteries.Count > 1)
        {
            foreach ((int i, BatteryReading battery) in reading.Batteries.Index())
            {
                string health = battery is { FullCapacity: { } full, DesignCapacity: > 0 and { } design }
                    ? $"Holds {Words.Percent(Math.Min(100, 100.0 * full / design))} of what it did when new."
                    : "Doesn't report its health.";
                string cyclesText = battery.ChargeCycles is { } count ? $" Charged {count.ToString("N0", CultureInfo.CurrentCulture)} times." : "";
                yield return new($"Battery {i + 1}: {Words.Percent(battery.Level ?? 0)} full", health + cyclesText);
            }
        }
    }

    /// <summary>One point a week is enough for something that changes over years.</summary>
    private static List<HealthPoint> DrawTrend(PowerHistory history, double percent, DateOnly today)
    {
        var points = new List<HealthPoint>();
        foreach (CapacityEntry entry in history.Capacity.OrderBy(e => e.Date))
        {
            var point = new HealthPoint(entry.Date, Math.Min(100, 100.0 * entry.FullCapacity / entry.DesignCapacity));
            if (entry.Date < today && (points.Count == 0 || entry.Date.DayNumber - points[^1].Date.DayNumber >= 7))
            {
                points.Add(point);
            }
        }
        points.Add(new(today, percent));
        return points.Count >= 3 && today.DayNumber - points[0].Date.DayNumber >= 28 ? points : [];
    }
}
