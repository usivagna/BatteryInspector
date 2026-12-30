namespace BatteryInspector.Core.Reading;

/// <summary>What one battery says about itself. Whatever a battery doesn't report is null.</summary>
public sealed record BatteryReading
{
    public string? Name { get; init; }

    public string? Maker { get; init; }

    /// <summary>The four letters the battery uses for its type, such as LION.</summary>
    public string? Chemistry { get; init; }

    public DateOnly? Made { get; init; }

    /// <summary>What it held when new, in milliwatt-hours.</summary>
    public int? DesignCapacity { get; init; }

    /// <summary>What it holds now when fully charged, in milliwatt-hours.</summary>
    public int? FullCapacity { get; init; }

    /// <summary>What is left in it, in milliwatt-hours.</summary>
    public int? Remaining { get; init; }

    /// <summary>How full it is, from 0 to 100.</summary>
    public double? Level { get; init; }

    /// <summary>Milliwatts flowing in, or out when negative.</summary>
    public int? Rate { get; init; }

    public int? Millivolts { get; init; }

    public int? ChargeCycles { get; init; }

    public double? Celsius { get; init; }

    public bool Charging { get; init; }

    public bool Discharging { get; init; }
}
