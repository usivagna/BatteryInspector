using BatteryInspector.Core.Reading;

namespace BatteryInspector.Core.Insight;

/// <summary>
/// Evens out the watts, which jump with every click, so that the time left doesn't jump with them. It follows quickly
/// after the charger is plugged in or out and becomes calmer the longer nothing changes.
/// </summary>
public sealed class SteadyWatts
{
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(20);

    /// <summary>A Surface Laptop 4 with an almost empty battery takes well over a minute to reach its normal speed.</summary>
    private static readonly TimeSpan Starting = TimeSpan.FromMinutes(3);

    private PowerReading? last;
    private DateTimeOffset since;
    private bool sawChange;

    /// <summary>Watts into the battery, or out of it when negative.</summary>
    public double? Watts { get; private set; }

    /// <summary>True for the first moments after plugging in or out, while the battery is still finding its speed.</summary>
    public bool IsSettling => sawChange && last is not null && last.Time - since < Settling;

    /// <summary>True for the first minutes after plugging in, when many laptops charge slowly before they speed up.</summary>
    public bool IsStarting => sawChange && last is { PluggedIn: true } && last.Time - since < Starting;

    public void Add(PowerReading reading)
    {
        double seconds = last is null ? 0 : (reading.Time - last.Time).TotalSeconds;
        if (last is null || last.PluggedIn != reading.PluggedIn || seconds is < 0 or > 600)
        {
            sawChange = last is not null && last.PluggedIn != reading.PluggedIn;
            since = reading.Time;
            Watts = reading.Watts;
        }
        else if (reading.Watts is { } now && Watts is { } before)
        {
            double memory = Math.Clamp((reading.Time - since).TotalSeconds / 2, 4, 120);
            Watts = before + (now - before) * (1 - Math.Exp(-seconds / memory));
        }
        else
        {
            Watts = reading.Watts;
        }
        last = reading;
    }
}
