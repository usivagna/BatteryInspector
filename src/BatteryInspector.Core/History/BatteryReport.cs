using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace BatteryInspector.Core.History;

/// <summary>
/// Reads the battery report that Windows keeps, whether or not this app was running. It is the one that
/// "powercfg /batteryreport" makes, which doesn't need administrator rights.
/// </summary>
internal static class BatteryReport
{
    /// <summary>The most that powercfg gives details for.</summary>
    private const int Days = 14;

    internal static PowerHistory Read()
    {
        string file = Path.Combine(Path.GetTempPath(), $"BatteryInspector-{Guid.NewGuid():N}.xml");
        try
        {
            using Process? powercfg = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "powercfg.exe"),
                Arguments = $"/batteryreport /xml /duration {Days} /output \"{file}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            return powercfg is not null && powercfg.WaitForExit(TimeSpan.FromSeconds(30)) && File.Exists(file)
                ? Parse(File.ReadAllText(file))
                : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or FormatException or OverflowException or Win32Exception)
        {
            return new();
        }
        finally
        {
            // It holds the PC's name and the battery's serial number.
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    internal static PowerHistory Parse(string xml)
    {
        XElement report = XElement.Parse(xml);
        XNamespace ns = report.Name.Namespace;
        XElement? runtimes = report.Element(ns + "RuntimeEstimates");
        return new PowerHistory
        {
            Usage = Usage([.. report.Element(ns + "RecentUsage")?.Elements(ns + "UsageEntry") ?? []]),
            Capacity = Capacity(report.Element(ns + "History")?.Elements(ns + "HistoryEntry") ?? []),
            FullChargeLasts = Runtime(runtimes?.Element(ns + "FullChargeCapacity")?.Element(ns + "ActiveRuntime")),
            NewChargeLasted = Runtime(runtimes?.Element(ns + "DesignCapacity")?.Element(ns + "ActiveRuntime")),
        };
    }

    /// <summary>An entry only says what the battery held when it began, so the next one says how it ended.</summary>
    private static List<UsageEntry> Usage(XElement[] entries)
    {
        var usage = new List<UsageEntry>();
        for (int i = 0; i + 1 < entries.Length; i++)
        {
            UsageKind? kind = (string?)entries[i].Attribute("EntryType") switch
            {
                "Active" => UsageKind.InUse,
                "ConnectedStandby" => UsageKind.Asleep,
                "Suspend" => UsageKind.Suspended,
                _ => null,
            };
            DateTimeOffset start = Time(entries[i], "Timestamp"), end = Time(entries[i + 1], "Timestamp");
            int full = Number(entries[i], "FullChargeCapacity");
            if (kind is not null && end > start && full > 0)
            {
                usage.Add(new UsageEntry
                {
                    Start = start,
                    End = end,
                    Kind = kind.Value,
                    PluggedIn = Number(entries[i], "Ac") != 0,
                    StartCapacity = Number(entries[i], "ChargeCapacity"),
                    EndCapacity = Number(entries[i + 1], "ChargeCapacity"),
                    FullCapacity = full,
                });
            }
        }
        return usage;
    }

    private static List<CapacityEntry> Capacity(IEnumerable<XElement> entries) =>
    [
        .. from entry in entries
           let full = Number(entry, "FullChargeCapacity")
           let design = Number(entry, "DesignCapacity")
           where full > 0 && design > 0
           select new CapacityEntry { Date = DateOnly.FromDateTime(Time(entry, "EndDate").LocalDateTime), FullCapacity = full, DesignCapacity = design },
    ];

    /// <summary>Windows writes zero, or a few seconds, until it has seen enough use to tell.</summary>
    private static TimeSpan? Runtime(XElement? duration) =>
        duration is { Value.Length: > 0 } && XmlConvert.ToTimeSpan(duration.Value) is { TotalMinutes: >= 10 } time ? time : null;

    private static DateTimeOffset Time(XElement entry, string name) =>
        DateTimeOffset.Parse((string?)entry.Attribute(name) ?? "", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private static int Number(XElement entry, string name) =>
        int.TryParse((string?)entry.Attribute(name), CultureInfo.InvariantCulture, out int value) ? value : 0;
}
