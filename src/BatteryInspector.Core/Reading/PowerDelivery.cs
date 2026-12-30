namespace BatteryInspector.Core.Reading;

/// <summary>
/// Decodes the 32-bit power profiles that USB-C chargers send. Their layout is in the USB Power Delivery specification,
/// and Microsoft documents it as UCM_PD_POWER_DATA_OBJECT and UCM_PD_REQUEST_DATA_OBJECT.
/// </summary>
internal static class PowerDelivery
{
    /// <summary>What one profile offers at most, or null for a kind that isn't known.</summary>
    internal static UsbCPower? Offer(uint profile) => (profile >> 30) switch
    {
        // Fixed voltage: volts in steps of 0.05, amps in steps of 0.01.
        0 => new(Bits(profile, 10, 10) * 0.05, Bits(profile, 0, 10) * 0.01),
        // Battery: watts in steps of 0.25 between two voltages.
        1 when Bits(profile, 20, 10) is > 0 and var volts => new(volts * 0.05, Bits(profile, 0, 10) * 0.25 / (volts * 0.05)),
        // Variable voltage: amps between two voltages.
        2 => new(Bits(profile, 20, 10) * 0.05, Bits(profile, 0, 10) * 0.01),
        // Programmable: volts in steps of 0.1, amps in steps of 0.05.
        3 when Bits(profile, 28, 2) == 0 => new(Bits(profile, 17, 8) * 0.1, Bits(profile, 0, 7) * 0.05),
        _ => null,
    };

    /// <summary>What the laptop asked for, given the profiles it could choose from.</summary>
    internal static UsbCPower? Agreed(uint request, IReadOnlyList<uint> offers)
    {
        int chosen = (int)Bits(request, 28, 4) - 1;
        if (chosen < 0 || chosen >= offers.Count)
        {
            return null;
        }
        uint profile = offers[chosen];
        return (profile >> 30) switch
        {
            0 or 2 when Offer(profile) is { } offer => new(offer.Volts, Bits(request, 10, 10) * 0.01),
            1 when Offer(profile) is { Volts: > 0 } offer => new(offer.Volts, Bits(request, 10, 10) * 0.25 / offer.Volts),
            3 when Bits(profile, 28, 2) == 0 => new(Bits(request, 9, 12) * 0.02, Bits(request, 0, 7) * 0.05),
            _ => null,
        };
    }

    private static uint Bits(uint value, int first, int count) => (value >> first) & ((1u << count) - 1);
}
