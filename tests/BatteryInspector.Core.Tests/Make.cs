using System.Globalization;
using System.Runtime.CompilerServices;
using BatteryInspector.Core.History;
using BatteryInspector.Core.Insight;
using BatteryInspector.Core.Reading;

namespace BatteryInspector.Core.Tests;

/// <summary>Shorthand for building what the tests need.</summary>
internal static class Make
{
    public static readonly DateTimeOffset Noon = new(new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Local));

    /// <summary>The wording follows the PC's language settings, so the tests pick theirs.</summary>
    [ModuleInitializer]
    internal static void UseEnglish() => CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

    /// <summary>A laptop with a 50 Wh battery that held 60 Wh when new.</summary>
    public static PowerReading Reading(double level, double? watts, bool pluggedIn, params UsbCPort[] ports) => new()
    {
        Time = Noon,
        PluggedIn = pluggedIn,
        Batteries =
        [
            new()
            {
                DesignCapacity = 60_000,
                FullCapacity = 50_000,
                Remaining = (int)(level * 500),
                Level = level,
                Rate = watts is null ? null : (int)(watts * 1000),
                Charging = watts > 0,
                Discharging = watts < 0,
            },
        ],
        UsbCPorts = ports,
    };

    public static UsbCPort Charger(double volts, double amps, UsbCCharging charging) => new()
    {
        Number = 1,
        CanCharge = true,
        Connected = true,
        TakesPower = true,
        Charging = charging,
        Agreed = new(volts, amps),
        Offers = [new(5, 3), new(volts, amps)],
    };

    public static NowInsight Now(PowerReading reading, UsualPower? usual = null)
    {
        var steady = new SteadyWatts();
        steady.Add(reading);
        return NowInsight.From(reading, steady, usual ?? UsualPower.Learn(new(), [.. Enumerable.Repeat(40.0, 60)], 60), "Test laptop");
    }

    /// <summary>A stretch of time that starts some minutes after noon. Levels are of a 50 Wh battery.</summary>
    public static UsageEntry Usage(double from, double to, UsageKind kind, bool pluggedIn, double startLevel, double endLevel) => new()
    {
        Start = Noon.AddMinutes(from),
        End = Noon.AddMinutes(to),
        Kind = kind,
        PluggedIn = pluggedIn,
        StartCapacity = (int)(startLevel * 500),
        EndCapacity = (int)(endLevel * 500),
        FullCapacity = 50_000,
    };

    public static PowerEvent Event(double minutes, PowerEventKind kind, int code = 0) => new() { Time = Noon.AddMinutes(minutes), Kind = kind, Code = code };

    public static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);
}
