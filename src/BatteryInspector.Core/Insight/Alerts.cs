namespace BatteryInspector.Core.Insight;

/// <summary>
/// Decides when something is worth interrupting someone for. It has to last, so that a busy moment doesn't count, and
/// for each time the charger is plugged in, a warning and a problem are mentioned at most once.
/// </summary>
public sealed class Alerts
{
    private static readonly TimeSpan ProblemLasts = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan WarningLasts = TimeSpan.FromMinutes(3);

    private readonly HashSet<Severity> told = [];
    private Severity current;
    private DateTimeOffset since;

    /// <summary>Looks at the latest reading. Returns true when it is time to say something about it.</summary>
    public bool IsDue(NowInsight now, DateTimeOffset time)
    {
        if (now.Situation is Situation.OnBattery or Situation.NoBattery)
        {
            // Windows itself warns about a low battery, so this is only about charging.
            told.Clear();
            current = Severity.Info;
            return false;
        }
        if (now.Severity != current)
        {
            current = now.Severity;
            since = time;
        }

        // Windows itself already said so when it is the one that calls a USB-C charger weak.
        if (current == Severity.Warning && now.Charger?.Severity == Severity.Warning)
        {
            return false;
        }
        TimeSpan needed = current == Severity.Problem ? ProblemLasts : WarningLasts;
        return current is Severity.Warning or Severity.Problem && time - since >= needed && !told.Contains(Severity.Problem) && told.Add(current);
    }
}
