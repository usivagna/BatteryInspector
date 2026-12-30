using System.Text.Json.Serialization;

namespace BatteryInspector.Core.Reading;

/// <summary>Everything Windows says about power at one moment.</summary>
public sealed record PowerReading
{
    public DateTimeOffset Time { get; init; }

    public bool PluggedIn { get; init; }

    public bool BatterySaver { get; init; }

    /// <summary>The percentage on the taskbar, so that this app never shows a different one.</summary>
    public int? WindowsLevel { get; init; }

    public IReadOnlyList<BatteryReading> Batteries { get; init; } = [];

    /// <summary>The PC's USB-C ports, or null when Windows doesn't report on them.</summary>
    public IReadOnlyList<UsbCPort>? UsbCPorts { get; init; }

    [JsonIgnore]
    public bool HasBattery => Batteries.Count > 0;

    /// <summary>How full the batteries are together, from 0 to 100.</summary>
    [JsonIgnore]
    public double Level => WindowsLevel ?? (Remaining is { } left && Full is > 0 and { } full
        ? Math.Min(100, 100 * left / full)
        : Batteries.Select(b => b.Level ?? 0).DefaultIfEmpty().Average());

    /// <summary>Watts flowing into the batteries, or out when negative. Null when no battery measures it.</summary>
    [JsonIgnore]
    public double? Watts => Sum(b => b.Rate);

    /// <summary>Watt-hours left.</summary>
    [JsonIgnore]
    public double? Remaining => Sum(b => b.Remaining);

    /// <summary>Watt-hours when fully charged.</summary>
    [JsonIgnore]
    public double? Full => Sum(b => b.FullCapacity);

    /// <summary>Watt-hours when new. Only known if every battery reports it.</summary>
    [JsonIgnore]
    public double? Design => Batteries.All(b => b.DesignCapacity > 0) ? Sum(b => b.DesignCapacity) : null;

    private double? Sum(Func<BatteryReading, int?> value) =>
        Batteries.Any(b => value(b) is not null) ? Batteries.Sum(b => value(b) ?? 0) / 1000.0 : null;
}
