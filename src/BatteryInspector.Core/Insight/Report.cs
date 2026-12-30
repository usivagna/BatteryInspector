using System.Globalization;
using System.Text;
using BatteryInspector.Core.Reading;

namespace BatteryInspector.Core.Insight;

/// <summary>A name and a value, for people who want the exact numbers.</summary>
public sealed record Detail(string Name, string Value);

/// <summary>The numbers behind the plain words.</summary>
public static class Details
{
    public static IReadOnlyList<Detail> From(PowerReading reading)
    {
        var details = new List<Detail>();
        bool several = reading.Batteries.Count > 1;
        foreach ((int i, BatteryReading battery) in reading.Batteries.Index())
        {
            string which = several ? $"Battery {i + 1}, " : "";
            if (battery is { Remaining: { } left, FullCapacity: { } full })
            {
                Add("Energy left", $"{Words.WattHours(left / 1000.0)} of {Words.WattHours(full / 1000.0)}");
            }
            if (battery.DesignCapacity is { } design)
            {
                Add("Held when new", Words.WattHours(design / 1000.0));
            }
            if (battery.Rate is { } rate)
            {
                double watts = Math.Abs(rate) / 1000.0;
                Add("Power", rate == 0 ? "0 W" : Format($"{watts:0.0} W {(rate > 0 ? "into" : "out of")} the battery"));
            }
            if (battery.Millivolts is { } volts)
            {
                Add("Voltage", Format($"{volts / 1000.0:0.00} V"));
            }
            if (battery.Celsius is { } celsius)
            {
                Add("Temperature", Format($"{celsius:0} °C"));
            }
            if (battery.ChargeCycles is { } cycles)
            {
                Add("Charge cycles", Format($"{cycles:N0}"));
            }
            if (Kind(battery) is { Length: > 0 } kind)
            {
                Add("Type", kind);
            }
            if (battery.Made is { } made)
            {
                Add("Made", made.ToString("Y", CultureInfo.CurrentCulture));
            }

            void Add(string name, string value) => details.Add(new(which.Length == 0 ? name : which + char.ToLowerInvariant(name[0]) + name[1..], value));
        }

        foreach (UsbCPort port in reading.UsbCPorts ?? [])
        {
            details.Add(new(reading.UsbCPorts!.Count == 1 ? "USB-C port" : $"USB-C port {port.Number}", Describe(port)));
        }
        if (reading.BatterySaver)
        {
            details.Add(new("Energy saver", "On"));
        }
        return details;
    }

    private static string Describe(UsbCPort port)
    {
        if (!port.Connected)
        {
            return port.CanCharge ? "Empty. Can charge this laptop." : "Empty";
        }
        if (!port.TakesPower)
        {
            return "Something is plugged in that doesn't charge this laptop";
        }

        var text = new StringBuilder("Charger");
        if (port.Agreed is { } agreed)
        {
            text.Append(Format($", giving up to {Volts(agreed)}, which is {agreed.Watts:0} W"));
        }
        if (port.Offers.Count > 1)
        {
            text.Append($". It can also give {string.Join(", ", port.Offers.Where(o => o != port.Agreed).Select(Volts))}");
        }
        return text.Append('.').ToString();

        static string Volts(UsbCPower power) => Format($"{power.Volts:0.#} V at {power.Amps:0.##} A");
    }

    private static string Kind(BatteryReading battery)
    {
        string? chemistry = battery.Chemistry?.ToUpperInvariant() switch
        {
            "LION" or "LI-I" or "LIO" => "Lithium-ion",
            "LIP" or "LIPO" or "LI-P" => "Lithium-polymer",
            "NIMH" => "Nickel-metal hydride",
            "NICD" => "Nickel-cadmium",
            "PBAC" => "Lead-acid",
            var other => other,
        };
        string name = string.Join(' ', new[] { battery.Maker, battery.Name }.OfType<string>().Distinct());
        return chemistry is null ? name : name.Length == 0 ? chemistry : $"{chemistry}, {name}";
    }

    private static string Format(FormattableString text) => text.ToString(CultureInfo.CurrentCulture);
}

/// <summary>Everything on one page of plain text, to paste into a message to someone who is helping.</summary>
public static class Report
{
    public static string Write(string pcName, PowerReading reading, NowInsight now, HealthInsight health, HistoryInsight history)
    {
        var text = new StringBuilder();
        Line($"{pcName}, {reading.Time.LocalDateTime.ToString("f", CultureInfo.CurrentCulture)}");
        Line();
        Line(now.Title);
        Line(now.Detail);
        if (!reading.HasBattery)
        {
            return text.ToString();
        }
        if (now.Speed is { } speed)
        {
            Line($"{speed.Title}: {speed.Value}{(speed.Verdict.Length > 0 ? $" ({speed.Verdict.ToLowerInvariant()})" : "")}. {speed.Explanation}");
        }
        if (now.Charger is { } charger)
        {
            Line($"{charger.Title}. {charger.Detail}");
        }
        Line();
        Line(health.Title);
        Line(health.Detail);
        IEnumerable<Fact?> facts = [health.Runtime, .. health.Facts, history.LastSleep];
        foreach (Fact fact in facts.OfType<Fact>())
        {
            Line($"{fact.Title}. {fact.Detail}");
        }

        Line();
        Line("Exact numbers");
        foreach (Detail detail in Details.From(reading))
        {
            Line($"{detail.Name}: {detail.Value}");
        }

        if (history.Days.Count > 0)
        {
            Line();
            Line("Last days");
            foreach (HistoryDay day in history.Days.Take(3))
            {
                Line(day.Title);
                foreach (HistoryRow row in day.Rows)
                {
                    Line($"  {row.Time}: {row.Title}{(row.Change.Length > 0 ? $", {row.Change}" : "")}. {row.Detail}");
                }
            }
        }
        return text.ToString();

        void Line(string line = "") => text.AppendLine(line);
    }
}
