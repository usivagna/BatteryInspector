using System.Text.Json.Serialization;

namespace BatteryInspector.Core.Reading;

/// <summary>Windows' own opinion of how well a USB-C charger does.</summary>
public enum UsbCCharging { Unknown, NotCharging, Normal, Slow, VerySlow }

/// <summary>A voltage and a current, as agreed between a USB-C charger and the laptop.</summary>
public readonly record struct UsbCPower(double Volts, double Amps)
{
    [JsonIgnore]
    public double Watts => Volts * Amps;
}

/// <summary>One USB-C port and what is plugged into it.</summary>
public sealed record UsbCPort
{
    /// <summary>Counts from 1, in Windows' order. The PC doesn't say where each one is.</summary>
    public int Number { get; init; }

    /// <summary>Whether the laptop can be charged through this port.</summary>
    public bool CanCharge { get; init; }

    public bool Connected { get; init; }

    /// <summary>True when the laptop takes power from what is plugged in, false when it gives power.</summary>
    public bool TakesPower { get; init; }

    public UsbCCharging Charging { get; init; }

    /// <summary>What the charger and the laptop settled on, or null when Windows doesn't know.</summary>
    public UsbCPower? Agreed { get; init; }

    /// <summary>Everything the charger offered.</summary>
    public IReadOnlyList<UsbCPower> Offers { get; init; } = [];

    /// <summary>The most power the charger can give, or null when unknown.</summary>
    [JsonIgnore]
    public double? MostWatts => Offers.Count > 0 ? Offers.Max(o => o.Watts) : Agreed?.Watts;
}
