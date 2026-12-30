using System.Globalization;
using System.Xml.Linq;
using Windows.Win32;
using Windows.Win32.System.EventLog;

namespace BatteryInspector.Core.History;

/// <summary>Reads Windows' system log for why the laptop went to sleep, woke up or turned off.</summary>
internal static unsafe class PowerEventLog
{
    private const string PowerProvider = "Microsoft-Windows-Kernel-Power";
    private const string BootProvider = "Microsoft-Windows-Kernel-Boot";

    // The time is two weeks in milliseconds, to match the battery report.
    private const string Query = $"""
        <QueryList><Query Id="0" Path="System">
        <Select>*[System[Provider[@Name='{PowerProvider}'] and (EventID=41 or EventID=506 or EventID=507) and TimeCreated[timediff(@SystemTime) &lt;= 1209600000]]]</Select>
        <Select>*[System[Provider[@Name='{BootProvider}'] and EventID=27 and TimeCreated[timediff(@SystemTime) &lt;= 1209600000]]]</Select>
        </Query></QueryList>
        """;

    internal static List<PowerEvent> Read()
    {
        var found = new List<PowerEvent>();
        EVT_HANDLE query;
        fixed (char* text = Query)
        {
            query = PInvoke.EvtQuery(default, null, text, (uint)EVT_QUERY_FLAGS.EvtQueryChannelPath);
        }
        if (query.IsNull)
        {
            return found;
        }

        const int batch = 64;
        nint* events = stackalloc nint[batch];
        uint count;
        while (PInvoke.EvtNext(query, batch, events, 2000, 0, &count) && count > 0)
        {
            for (int i = 0; i < count; i++)
            {
                var handle = (EVT_HANDLE)events[i];
                if (Render(handle) is { } xml && Parse(xml) is { } entry)
                {
                    found.Add(entry);
                }
                PInvoke.EvtClose(handle);
            }
        }
        PInvoke.EvtClose(query);
        return found;
    }

    internal static PowerEvent? Parse(string xml)
    {
        XElement entry = XElement.Parse(xml);
        XNamespace ns = entry.Name.Namespace;
        XElement? system = entry.Element(ns + "System");
        PowerEventKind? kind = ((string?)system?.Element(ns + "Provider")?.Attribute("Name"), (string?)system?.Element(ns + "EventID")) switch
        {
            (PowerProvider, "41") => PowerEventKind.StoppedUnexpectedly,
            (PowerProvider, "506") => PowerEventKind.StandbyStarted,
            (PowerProvider, "507") => PowerEventKind.StandbyEnded,
            (BootProvider, "27") => PowerEventKind.Started,
            _ => null,
        };
        if (kind is null || !DateTimeOffset.TryParse(
            (string?)system?.Element(ns + "TimeCreated")?.Attribute("SystemTime"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset time))
        {
            return null;
        }

        string? code = entry.Element(ns + "EventData")?.Elements(ns + "Data")
            .FirstOrDefault(d => (string?)d.Attribute("Name") is "Reason" or "BootType")?.Value;
        return new PowerEvent { Time = time, Kind = kind.Value, Code = int.TryParse(code, CultureInfo.InvariantCulture, out int value) ? value : 0 };
    }

    private static string? Render(EVT_HANDLE entry)
    {
        const uint asXml = (uint)EVT_RENDER_FLAGS.EvtRenderEventXml;
        uint size, properties;
        PInvoke.EvtRender(default, entry, asXml, 0, null, &size, &properties);
        if (size == 0)
        {
            return null;
        }
        char[] text = new char[size / sizeof(char) + 1];
        fixed (char* p = text)
        {
            return PInvoke.EvtRender(default, entry, asXml, size, p, &size, &properties) ? new string(p) : null;
        }
    }
}
