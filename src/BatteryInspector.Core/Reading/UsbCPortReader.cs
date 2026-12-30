using BatteryInspector.Core.Interop;

namespace BatteryInspector.Core.Reading;

/// <summary>Finds the PC's USB-C ports and what is plugged into them.</summary>
internal static class UsbCPortReader
{
    // From UCM_POWER_ROLE and UCM_TYPEC_PARTNER.
    private const uint TakesPower = 1;
    private const uint CableWithNothingOnIt = 3;

    internal static IReadOnlyList<UsbCPort>? Read() =>
        UsbConnectorApi.Read()?.Select((connector, i) => Describe(connector, i + 1)).ToList();

    internal static UsbCPort Describe(UsbConnectorApi.Connector connector, int number)
    {
        bool connected = connector.Attached && connector.Partner != CableWithNothingOnIt;
        bool takesPower = connected && connector.PowerRole == TakesPower;
        List<UsbCPower> offers = takesPower
            ? [.. connector.Offers.Select(PowerDelivery.Offer).OfType<UsbCPower>().Where(o => o.Watts > 0)]
            : [];
        UsbCPower? agreed = takesPower ? PowerDelivery.Agreed(connector.Request, connector.Offers) : null;

        // A charger without USB Power Delivery says how much it can give through the plug itself, always at 5 volts.
        if (takesPower && agreed is null && offers.Count == 0)
        {
            agreed = connector.Current switch { 1 => new(5, 0.5), 2 => new(5, 1.5), 3 => new(5, 3), _ => null };
        }

        return new UsbCPort
        {
            Number = number,
            CanCharge = connector.PowerDelivery && (connector.PowerRoles & TakesPower) != 0,
            Connected = connected,
            TakesPower = takesPower,
            // From UCM_CHARGING_STATE.
            Charging = !takesPower ? UsbCCharging.Unknown : connector.Charging switch
            {
                1 => UsbCCharging.NotCharging,
                2 => UsbCCharging.Normal,
                3 => UsbCCharging.Slow,
                4 => UsbCCharging.VerySlow,
                _ => UsbCCharging.Unknown,
            },
            Agreed = agreed,
            Offers = offers,
        };
    }
}
