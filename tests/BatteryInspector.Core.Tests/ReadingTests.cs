using BatteryInspector.Core.History;
using BatteryInspector.Core.Interop;
using BatteryInspector.Core.Reading;

namespace BatteryInspector.Core.Tests;

public class ReadingTests
{
    // 5 V 3 A, 9 V 3 A, 15 V 3 A and 20 V 3.25 A, as a 65 W charger sends them.
    private static readonly uint[] SixtyFiveWatts = [Fixed(5, 3), Fixed(9, 3), Fixed(15, 3), Fixed(20, 3.25)];

    [Fact]
    public void Usb_c_charger_shows_what_was_agreed_and_offered()
    {
        UsbCPort port = Describe(offers: SixtyFiveWatts, request: (4u << 28) | (325u << 10) | 325u);

        Assert.True(port is { Connected: true, TakesPower: true, CanCharge: true, Charging: UsbCCharging.Normal });
        Assert.Equal(65, port.Agreed!.Value.Watts, 3);
        Assert.Equal([15, 27, 45, 65], port.Offers.Select(o => Math.Round(o.Watts)));
    }

    [Fact]
    public void Laptop_may_ask_for_less_than_the_charger_can_give()
    {
        UsbCPort port = Describe(offers: [Fixed(5, 3), Fixed(20, 5)], request: (2u << 28) | (325u << 10) | 325u);

        Assert.Equal(65, port.Agreed!.Value.Watts, 3);
        Assert.Equal(100, port.MostWatts!.Value, 3);
    }

    [Fact]
    public void Programmable_and_battery_profiles_are_understood()
    {
        // 3.3 to 11 V at up to 5 A, asked for at 9 V and 3 A.
        uint programmable = (3u << 30) | (110u << 17) | (33u << 8) | 100u;
        Assert.Equal(27, PowerDelivery.Agreed((1u << 28) | (450u << 9) | 60u, [programmable])!.Value.Watts, 3);

        // 60 W between 9 and 20 V.
        Assert.Equal(60, PowerDelivery.Offer((1u << 30) | (400u << 20) | (180u << 10) | 240u)!.Value.Watts, 3);
    }

    [Theory]
    [InlineData(1, 2.5)]
    [InlineData(2, 7.5)]
    [InlineData(3, 15)]
    public void Charger_without_power_delivery_is_judged_by_its_plug(uint current, double watts) =>
        Assert.Equal(watts, Describe(offers: [], request: 0, current: current).Agreed!.Value.Watts);

    [Fact]
    public void Request_that_matches_no_offer_is_left_out() =>
        Assert.Null(Describe(offers: [Fixed(5, 3)], request: 4u << 28).Agreed);

    [Fact]
    public void Device_and_bare_cable_are_not_chargers()
    {
        UsbCPort device = Describe(offers: SixtyFiveWatts, request: 1u << 28, powerRole: 2, partner: 1);
        Assert.True(device is { Connected: true, TakesPower: false, Agreed: null, Offers.Count: 0 });

        Assert.False(Describe(offers: [], request: 0, partner: 3).Connected);
    }

    [Fact]
    public void Battery_report_becomes_stretches_of_time()
    {
        PowerHistory history = BatteryReport.Parse("""
            <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012">
              <RuntimeEstimates>
                <DesignCapacity><Capacity>45800</Capacity><ActiveRuntime>PT4H30M14S</ActiveRuntime></DesignCapacity>
                <FullChargeCapacity><Capacity>39580</Capacity><ActiveRuntime>PT0S</ActiveRuntime></FullChargeCapacity>
              </RuntimeEstimates>
              <RecentUsage>
                <UsageEntry Timestamp="2026-12-28T21:38:26Z" EntryType="Active" Ac="1" ChargeCapacity="9880" FullChargeCapacity="40250" />
                <UsageEntry Timestamp="2026-12-28T21:55:46Z" EntryType="BatteryChanged" Ac="0" ChargeCapacity="8110" FullChargeCapacity="40250" />
                <UsageEntry Timestamp="2026-12-28T21:55:46Z" EntryType="ConnectedStandby" Ac="0" ChargeCapacity="8110" FullChargeCapacity="40250" />
                <UsageEntry Timestamp="2026-12-28T22:55:46Z" EntryType="ReportGenerated" Ac="0" ChargeCapacity="8000" FullChargeCapacity="40250" />
              </RecentUsage>
              <History>
                <HistoryEntry EndDate="2023-08-03T05:11:23Z" DesignCapacity="45800" FullChargeCapacity="40439" />
                <HistoryEntry EndDate="2024-12-30T15:06:00Z" DesignCapacity="0" FullChargeCapacity="0" />
              </History>
            </BatteryReport>
            """);

        Assert.Collection(history.Usage,
            charging => Assert.True(charging is { Kind: UsageKind.InUse, PluggedIn: true, StartCapacity: 9880, EndCapacity: 8110 }),
            asleep => Assert.Equal(TimeSpan.FromHours(1), asleep is { Kind: UsageKind.Asleep, PluggedIn: false } ? asleep.End - asleep.Start : default));
        Assert.Equal(40439, Assert.Single(history.Capacity).FullCapacity);
        Assert.Equal(new TimeSpan(4, 30, 14), history.NewChargeLasted);
        Assert.Null(history.FullChargeLasts);
    }

    [Fact]
    public void Log_entry_says_what_woke_the_laptop()
    {
        PowerEvent? woke = PowerEventLog.Parse("""
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <System><Provider Name="Microsoft-Windows-Kernel-Power" /><EventID>507</EventID><TimeCreated SystemTime="2026-12-30T16:58:01.5Z" /></System>
              <EventData><Data Name="EnergyDrain">0</Data><Data Name="Reason">15</Data></EventData>
            </Event>
            """);

        Assert.Equal(new PowerEvent { Time = new(2026, 12, 30, 16, 58, 1, 500, TimeSpan.Zero), Kind = PowerEventKind.StandbyEnded, Code = 15 }, woke);
    }

    [Fact]
    public void Charge_log_only_keeps_what_says_something_about_normal_speed()
    {
        string file = Path.Combine(Path.GetTempPath(), $"BatteryInspector-test-{Guid.NewGuid():N}.json");
        try
        {
            var log = new ChargeLog(file);
            void Minute(int minute, PowerReading reading) => log.Add(reading with { Time = Make.Noon.AddMinutes(minute) });

            Minute(0, Make.Reading(40, 12, true));
            Minute(1, Make.Reading(40, 30, true));
            Minute(2, Make.Reading(41, 40, true));
            Minute(3, Make.Reading(42, 41, true));
            Minute(4, Make.Reading(80, 20, true));
            Minute(5, Make.Reading(42, 8, true, Make.Charger(5, 3, UsbCCharging.Slow)));
            Minute(6, Make.Reading(42, -9, false));
            log.Save();

            Assert.Equal([40, 41], new ChargeLog(file).Speeds);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void This_pc_can_be_read()
    {
        PowerReading reading = new ThisPc().Read();

        Assert.All(reading.Batteries, b => Assert.InRange(b.Level ?? 0, 0, 100));
        Assert.InRange(reading.Level, 0, 100);
    }

    private static uint Fixed(double volts, double amps) => ((uint)(volts * 20) << 10) | (uint)(amps * 100);

    private static UsbCPort Describe(uint[] offers, uint request, uint current = 3, uint powerRole = 1, uint partner = 2) =>
        UsbCPortReader.Describe(new UsbConnectorApi.Connector(
            PowerDelivery: true, PowerRoles: 3, Attached: true, partner, current, PdState: 3, request, powerRole, Charging: 2, offers), 1);
}
