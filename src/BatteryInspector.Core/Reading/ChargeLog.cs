using System.Text.Json;
using System.Text.Json.Serialization;

namespace BatteryInspector.Core.Reading;

/// <summary>
/// Remembers how fast this laptop charges, to know what is normal for it. Windows' own records only have averages, so
/// this gets better the longer the app runs. It only holds watts, one number for each minute.
/// </summary>
public sealed partial class ChargeLog(string file)
{
    /// <summary>Above this level laptops slow down on purpose.</summary>
    private const double Highest = 75;

    /// <summary>Ten hours of charging, so that a new battery or charger is what counts after a while.</summary>
    private const int Keep = 600;

    private static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(10);

    private readonly List<double> speeds = Load(file);
    private DateTimeOffset pluggedIn = DateTimeOffset.MaxValue;
    private DateTimeOffset recorded;
    private DateTimeOffset saved;

    public IReadOnlyList<double> Speeds => speeds;

    public void Add(PowerReading reading)
    {
        // A charger that Windows calls weak says nothing about what is normal.
        bool weak = reading.UsbCPorts?.Any(p => p.TakesPower && p.Charging is UsbCCharging.Slow or UsbCCharging.VerySlow) == true;
        if (!reading.PluggedIn || weak)
        {
            pluggedIn = DateTimeOffset.MaxValue;
            return;
        }
        pluggedIn = pluggedIn < reading.Time ? pluggedIn : reading.Time;

        // It takes a while to get up to speed.
        if (reading.Watts is > 1 and { } watts && reading.Level < Highest &&
            reading.Time - pluggedIn > TimeSpan.FromMinutes(1) && reading.Time - recorded >= TimeSpan.FromMinutes(1))
        {
            speeds.Add(Math.Round(watts, 1));
            if (speeds.Count > Keep)
            {
                speeds.RemoveRange(0, speeds.Count - Keep);
            }
            recorded = reading.Time;
            if (reading.Time - saved > SaveEvery)
            {
                Save();
                saved = reading.Time;
            }
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(speeds, Json.Default.ListDouble));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Without it, what is normal comes from Windows' records.
        }
    }

    private static List<double> Load(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize(File.ReadAllText(file), Json.Default.ListDouble) ?? [] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    [JsonSerializable(typeof(List<double>))]
    private sealed partial class Json : JsonSerializerContext;
}
