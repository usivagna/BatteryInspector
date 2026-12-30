using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace BatteryInspector;

/// <summary>The few things someone can choose. They are kept per Windows account.</summary>
internal sealed partial class Settings
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string SwitchedOffKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string RunName = "BatteryInspector";

    /// <summary>Where the app keeps what it remembers.</summary>
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryInspector");

    private static string File => Path.Combine(Folder, "settings.json");

    /// <summary>Whether the icon next to the clock stays when the window is closed.</summary>
    public bool ShowIcon { get; set; } = true;

    /// <summary>Whether to show a notification when charging doesn't go well.</summary>
    public bool TellsProblems { get; set; } = true;

    /// <summary>Whether it was already explained that closing the window leaves the icon.</summary>
    public bool KnowsItKeepsRunning { get; set; }

    /// <summary>Whether the tip about finding the icon was closed.</summary>
    public bool KnowsWhereTheIconIs { get; set; }

    /// <summary>
    /// Whether the icon appears when someone signs in. Windows' own list of startup apps can switch this off too, which
    /// it notes with an odd number in the first byte.
    /// </summary>
    [JsonIgnore]
    public bool StartsWithWindows
    {
        get
        {
            using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey);
            using RegistryKey? switchedOff = Registry.CurrentUser.OpenSubKey(SwitchedOffKey);
            return run?.GetValue(RunName) is string && !(switchedOff?.GetValue(RunName) is byte[] { Length: > 0 } state && (state[0] & 1) == 1);
        }
        set
        {
            using RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value)
            {
                run.SetValue(RunName, $"\"{Environment.ProcessPath}\" --tray");
                using RegistryKey? switchedOff = Registry.CurrentUser.OpenSubKey(SwitchedOffKey, writable: true);
                switchedOff?.DeleteValue(RunName, throwOnMissingValue: false);
            }
            else
            {
                run.DeleteValue(RunName, throwOnMissingValue: false);
            }
        }
    }

    public static Settings Load()
    {
        try
        {
            return System.IO.File.Exists(File) ? JsonSerializer.Deserialize(System.IO.File.ReadAllText(File), Json.Default.Settings) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this, Json.Default.Settings));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The choice still holds until the app is closed.
        }
    }

    [JsonSerializable(typeof(Settings))]
    private sealed partial class Json : JsonSerializerContext;
}
