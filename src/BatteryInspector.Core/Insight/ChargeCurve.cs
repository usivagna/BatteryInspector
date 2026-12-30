namespace BatteryInspector.Core.Insight;

/// <summary>
/// How fast a laptop battery takes in power at each level, as a share of its full speed. It charges at a steady speed to
/// about three quarters, then slows down on purpose, because filling the last part quickly would wear it out.
/// </summary>
internal static class ChargeCurve
{
    private const double SlowsDownAt = 75;
    private const double NearlyFullAt = 95;
    private const double SpeedWhenNearlyFull = 0.28;
    private const double SpeedWhenFull = 0.12;

    internal static double SpeedAt(double level) => level switch
    {
        <= SlowsDownAt => 1,
        <= NearlyFullAt => Between(1, SpeedWhenNearlyFull, (level - SlowsDownAt) / (NearlyFullAt - SlowsDownAt)),
        _ => Between(SpeedWhenNearlyFull, SpeedWhenFull, (Math.Min(level, 100) - NearlyFullAt) / (100 - NearlyFullAt)),
    };

    /// <summary>
    /// How long it takes to get from one level to another.
    /// </summary>
    /// <param name="full">Watt-hours when fully charged.</param>
    /// <param name="fullSpeed">Watts below three quarters, with nothing holding it back.</param>
    /// <param name="limit">Watts the charger can spare, if that is what holds it back.</param>
    internal static TimeSpan Time(double from, double to, double full, double fullSpeed, double limit = double.PositiveInfinity)
    {
        const double step = 0.5;
        double hours = 0;
        for (double level = from; level < to; level += step)
        {
            double part = Math.Min(step, to - level);
            hours += part / 100 * full / Math.Min(limit, fullSpeed * SpeedAt(level + part / 2));
        }
        return TimeSpan.FromHours(Math.Min(hours, 1000));
    }

    private static double Between(double from, double to, double share) => from + (to - from) * share;
}
