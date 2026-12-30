using System.Text;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Devices.DeviceAndDriverInstallation;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Power;

namespace BatteryInspector.Core.Reading;

/// <summary>
/// Asks each battery's driver what it knows. Facts such as the maker take the laptop's hardware about 30 milliseconds
/// each to answer, so they are only asked for once in a while. The charge and the watts are asked for every time.
/// </summary>
internal sealed unsafe class BatteryReader
{
    private static readonly TimeSpan FactsLast = TimeSpan.FromMinutes(10);

    // From poclass.h.
    private const uint RelativeCapacity = 0x40000000;
    private const uint ShortTerm = 0x20000000;
    private const uint Unknown = 0xFFFFFFFF;
    private const uint UnknownRate = 0x80000000;
    private const uint Discharging = 2;
    private const uint Charging = 4;

    private readonly Dictionary<string, (uint Tag, long Asked, Facts About)> known = [];

    /// <summary>The part that hardly ever changes. The reading in it has no charge or watts yet.</summary>
    private sealed record Facts(BatteryReading Reading, uint FullCapacity, bool InWatts);

    internal List<BatteryReading> Read()
    {
        var found = new List<BatteryReading>();
        foreach (string path in DevicePaths())
        {
            using SafeFileHandle device = PInvoke.CreateFile(
                path, 0xC0000000, FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE,
                null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, 0, null);
            if (!device.IsInvalid && Read(path, device) is { } battery)
            {
                found.Add(battery);
            }
        }
        return found;
    }

    private BatteryReading? Read(string path, SafeFileHandle device)
    {
        // Without a tag there is a battery bay here, but no battery in it. The tag changes with the battery.
        uint wait = 0;
        if (!Ask(device, PInvoke.IOCTL_BATTERY_QUERY_TAG, wait, out uint tag) || tag == 0)
        {
            return null;
        }
        if (!known.TryGetValue(path, out var entry) || entry.Tag != tag || Environment.TickCount64 - entry.Asked > FactsLast.TotalMilliseconds)
        {
            if (Describe(device, tag) is not { } facts)
            {
                return null;
            }
            known[path] = entry = (tag, Environment.TickCount64, facts);
        }

        var ask = new BATTERY_WAIT_STATUS { BatteryTag = tag };
        if (!Ask(device, PInvoke.IOCTL_BATTERY_QUERY_STATUS, ask, out BATTERY_STATUS now))
        {
            return null;
        }
        uint state = (uint)now.PowerState;
        return entry.About.Reading with
        {
            Remaining = entry.About.InWatts ? Known(now.Capacity, zeroIsKnown: true) : null,
            Level = now.Capacity != Unknown && entry.About.FullCapacity is > 0 and < Unknown
                ? Math.Min(100, 100.0 * now.Capacity / entry.About.FullCapacity)
                : null,
            Rate = entry.About.InWatts && (uint)now.Rate != UnknownRate ? now.Rate : null,
            Millivolts = Known(now.Voltage),
            Charging = (state & Charging) != 0,
            Discharging = (state & Discharging) != 0,
        };
    }

    private static Facts? Describe(SafeFileHandle device, uint tag)
    {
        if (!Query(device, tag, BATTERY_QUERY_INFORMATION_LEVEL.BatteryInformation, out BATTERY_INFORMATION about) ||
            // A desktop PC's backup power supply also counts as a battery to Windows.
            (about.Capabilities & ShortTerm) != 0)
        {
            return null;
        }

        // Some batteries count in percent, or in units of their own, so their numbers can't be shown as watts.
        bool inWatts = (about.Capabilities & RelativeCapacity) == 0;
        var reading = new BatteryReading
        {
            Name = Text(device, tag, BATTERY_QUERY_INFORMATION_LEVEL.BatteryDeviceName),
            Maker = Text(device, tag, BATTERY_QUERY_INFORMATION_LEVEL.BatteryManufactureName),
            Chemistry = Clean(Encoding.ASCII.GetString((byte*)&about.Chemistry, 4)),
            Made = Query(device, tag, BATTERY_QUERY_INFORMATION_LEVEL.BatteryManufactureDate, out BATTERY_MANUFACTURE_DATE made)
                ? Date(made.Year, made.Month, made.Day)
                : null,
            DesignCapacity = inWatts ? Known(about.DesignedCapacity) : null,
            FullCapacity = inWatts ? Known(about.FullChargedCapacity) : null,
            ChargeCycles = Known(about.CycleCount),
            Celsius = Query(device, tag, BATTERY_QUERY_INFORMATION_LEVEL.BatteryTemperature, out uint tenthsOfKelvin)
                ? Celsius(tenthsOfKelvin)
                : null,
        };
        return new(reading, about.FullChargedCapacity, inWatts);
    }
    private static int? Known(uint value, bool zeroIsKnown = false) =>
        value is Unknown or > int.MaxValue || (value == 0 && !zeroIsKnown) ? null : (int)value;

    private static double? Celsius(uint tenthsOfKelvin)
    {
        double celsius = tenthsOfKelvin / 10.0 - 273.15;
        return celsius is > -30 and < 100 ? celsius : null;
    }

    private static DateOnly? Date(int year, int month, int day) =>
        year is > 1990 and < 2200 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
            ? new(year, month, day)
            : null;

    private static string? Text(SafeFileHandle device, uint tag, BATTERY_QUERY_INFORMATION_LEVEL what)
    {
        // The driver interface allows 128 characters.
        Span<char> text = stackalloc char[130];
        text.Clear();
        var ask = new BATTERY_QUERY_INFORMATION { BatteryTag = tag, InformationLevel = what };
        uint size;
        fixed (char* p = text)
        {
            return PInvoke.DeviceIoControl((HANDLE)device.DangerousGetHandle(), PInvoke.IOCTL_BATTERY_QUERY_INFORMATION,
                &ask, (uint)sizeof(BATTERY_QUERY_INFORMATION), p, 128 * sizeof(char), &size, null)
                ? Clean(new string(p))
                : null;
        }
    }

    private static string? Clean(string text)
    {
        int end = text.IndexOf('\0');
        text = (end < 0 ? text : text[..end]).Trim();
        return text.Length == 0 ? null : text;
    }

    private static bool Query<T>(SafeFileHandle device, uint tag, BATTERY_QUERY_INFORMATION_LEVEL what, out T answer) where T : unmanaged =>
        Ask(device, PInvoke.IOCTL_BATTERY_QUERY_INFORMATION,
            new BATTERY_QUERY_INFORMATION { BatteryTag = tag, InformationLevel = what }, out answer);

    private static bool Ask<TQuestion, TAnswer>(SafeFileHandle device, uint code, TQuestion question, out TAnswer answer)
        where TQuestion : unmanaged where TAnswer : unmanaged
    {
        TAnswer buffer = default;
        uint size;
        bool worked = PInvoke.DeviceIoControl((HANDLE)device.DangerousGetHandle(), code,
            &question, (uint)sizeof(TQuestion), &buffer, (uint)sizeof(TAnswer), &size, null);
        answer = buffer;
        return worked && size == sizeof(TAnswer);
    }

    private static string[] DevicePaths()
    {
        Guid batteries = PInvoke.GUID_DEVICE_BATTERY;
        uint length;
        if (PInvoke.CM_Get_Device_Interface_List_Size(&length, &batteries, default, CM_GET_DEVICE_INTERFACE_LIST_FLAGS.CM_GET_DEVICE_INTERFACE_LIST_PRESENT) != CONFIGRET.CR_SUCCESS || length < 2)
        {
            return [];
        }
        char[] list = new char[length];
        fixed (char* p = list)
        {
            return PInvoke.CM_Get_Device_Interface_List(&batteries, default, p, length, CM_GET_DEVICE_INTERFACE_LIST_FLAGS.CM_GET_DEVICE_INTERFACE_LIST_PRESENT) == CONFIGRET.CR_SUCCESS
                ? new string(list).Split('\0', StringSplitOptions.RemoveEmptyEntries)
                : [];
        }
    }
}
