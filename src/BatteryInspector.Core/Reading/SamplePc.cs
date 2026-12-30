using System.Text.Json;
using System.Text.Json.Serialization;
using BatteryInspector.Core.History;

namespace BatteryInspector.Core.Reading;

/// <summary>One situation in a sample, such as "On battery".</summary>
public sealed record SampleMoment
{
    public string Name { get; init; } = "";

    public PowerReading Reading { get; init; } = new();
}

/// <summary>
/// A made-up laptop from a file, to see what the app shows without having that laptop. Its days are moved so that the
/// sample always ends today, every reading is a minute after the last, and an hour passes before the next moment. Times in the file have no time zone, so
/// they are the same time of day everywhere.
/// </summary>
public sealed class SamplePc : IPowerSource
{
    private readonly PowerHistory history;
    private readonly DateTimeOffset start;
    private TimeSpan passed;
    private int moment;

    private SamplePc(SampleFile file)
    {
        PcName = file.PcName;
        TimeSpan shift = TimeSpan.FromDays((DateTime.Now.Date - file.Made.LocalDateTime.Date).Days);
        start = file.Made + shift;
        Moments = file.Moments;
        history = file.History with
        {
            Usage = [.. file.History.Usage.Select(u => u with { Start = u.Start + shift, End = u.End + shift })],
            Events = [.. file.History.Events.Select(e => e with { Time = e.Time + shift })],
            Capacity = [.. file.History.Capacity.Select(c => c with { Date = c.Date.AddDays(shift.Days) })],
        };
    }

    public string PcName { get; }

    public IReadOnlyList<SampleMoment> Moments { get; }

    /// <summary>Which of the moments is happening now.</summary>
    public int Moment
    {
        get => moment;
        set => (moment, passed) = (value, passed + TimeSpan.FromHours(1));
    }

    public static SamplePc Open(string file)
    {
        using FileStream stream = File.OpenRead(file);
        SampleFile sample = JsonSerializer.Deserialize(stream, SampleJson.Default.SampleFile) ?? throw new JsonException("The file is empty.");
        return sample.Moments.Count > 0 ? new(sample) : throw new JsonException("The file has no moments.");
    }

    public PowerReading Read()
    {
        PowerReading reading = Moments[Moment].Reading with { Time = start + passed };
        passed += TimeSpan.FromMinutes(1);
        return reading;
    }

    public PowerHistory ReadHistory() => history;
}

internal sealed record SampleFile
{
    public string PcName { get; init; } = "Sample laptop";

    public DateTimeOffset Made { get; init; }

    public IReadOnlyList<SampleMoment> Moments { get; init; } = [];

    public PowerHistory History { get; init; } = new();
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(SampleFile))]
internal sealed partial class SampleJson : JsonSerializerContext;
