using BatteryInspector.Core.History;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.System.Power;

namespace BatteryInspector.Core.Reading;

/// <summary>Where the app gets its numbers: this PC, or a sample file.</summary>
public interface IPowerSource
{
    string PcName { get; }

    /// <summary>What is happening right now. Quick enough to call every second.</summary>
    PowerReading Read();

    /// <summary>What Windows remembers. Takes about a second, so don't call it on the UI thread.</summary>
    PowerHistory ReadHistory();
}

/// <summary>The PC the app is running on. Nothing here needs administrator rights.</summary>
public sealed class ThisPc : IPowerSource
{
    private readonly BatteryReader batteryReader = new();

    public string PcName { get; } = Model() ?? "This laptop";

    public PowerReading Read()
    {
        // From SYSTEM_POWER_STATUS: 1 is plugged in, and 255 is a level that isn't known.
        PInvoke.GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
        List<BatteryReading> batteries = batteryReader.Read();
        return new PowerReading
        {
            Time = DateTimeOffset.Now,
            PluggedIn = status.ACLineStatus == 1,
            BatterySaver = status.SystemStatusFlag == 1,
            WindowsLevel = batteries.Count > 0 && status.BatteryLifePercent <= 100 ? status.BatteryLifePercent : null,
            Batteries = batteries,
            UsbCPorts = UsbCPortReader.Read(),
        };
    }

    public PowerHistory ReadHistory() => BatteryReport.Read() with { Events = PowerEventLog.Read() };

    /// <summary>The name on the box, such as "Surface Laptop 4".</summary>
    private static string? Model()
    {
        using RegistryKey? bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        // Lenovo puts a part number where others put the name.
        bool lenovo = string.Equals(Text(bios, "SystemManufacturer"), "LENOVO", StringComparison.OrdinalIgnoreCase);
        string? name = Text(bios, lenovo ? "SystemVersion" : "SystemProductName");

        // PCs that were put together from parts often have a placeholder here.
        return name is null || name.Contains("O.E.M", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("System ", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Default ", StringComparison.OrdinalIgnoreCase)
            ? null
            : name;
    }

    private static string? Text(RegistryKey? key, string name) => key?.GetValue(name) is string { Length: > 0 } text ? text.Trim() : null;
}
