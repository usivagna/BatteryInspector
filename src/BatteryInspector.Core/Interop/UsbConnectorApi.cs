using System.Runtime.InteropServices;

namespace BatteryInspector.Core.Interop;

/// <summary>
/// Reads USB-C connectors through UsbCApi.dll. The DLL is part of Windows but isn't documented, and nothing else tells
/// an app without administrator rights which connector is taking in power or what its charger offers. It is loaded by
/// hand, so the app also runs where it is missing. The values in it are the documented ones from ucmtypes.h.
/// </summary>
internal static unsafe class UsbConnectorApi
{
    private const int InformationSize = 0x10;
    private const int PropertiesSize = 0x20;
    private const int StateSize = 0x78;

    /// <summary>The DLL copies every power profile the driver has, whatever size it is given, so leave plenty of room.</summary>
    private const int BufferSize = 2048;

    private static readonly Functions? Api = Functions.Load();

    /// <summary>One connector, still in Windows' own numbers.</summary>
    internal readonly record struct Connector(
        bool PowerDelivery, uint PowerRoles, bool Attached, uint Partner, uint Current, uint PdState,
        uint Request, uint PowerRole, uint Charging, uint[] Offers);

    /// <summary>Every USB-C connector, or null when this PC doesn't report them.</summary>
    internal static List<Connector>? Read()
    {
        if (Api is not { } api)
        {
            return null;
        }

        uint count = 0;
        void** providers = null;
        if (api.GetProviders(&count, &providers) < 0 || count == 0)
        {
            return null;
        }

        var found = new List<Connector>();
        byte* buffer = stackalloc byte[BufferSize];
        try
        {
            for (uint p = 0; p < count; p++)
            {
                Clear(buffer, InformationSize);
                if (api.GetInformation(providers[p], buffer) < 0)
                {
                    continue;
                }
                // No PC has this many. A bigger number means that a newer Windows puts something else here.
                uint connectors = At<uint>(buffer, 4);
                for (uint i = 0; i < connectors && connectors <= 32; i++)
                {
                    Clear(buffer, PropertiesSize);
                    if (api.GetProperties(providers[p], i, buffer) < 0)
                    {
                        continue;
                    }
                    bool powerDelivery = At<byte>(buffer, 0x19) != 0;
                    uint powerRoles = At<uint>(buffer, 0x1C);

                    Clear(buffer, StateSize);
                    if (api.GetState(providers[p], i, buffer) < 0)
                    {
                        continue;
                    }
                    var offers = new uint[Math.Min(At<byte>(buffer, 0x50), (byte)7)];
                    for (int o = 0; o < offers.Length; o++)
                    {
                        offers[o] = At<uint>(buffer, 0x54 + 4 * o);
                    }
                    found.Add(new(
                        powerDelivery, powerRoles,
                        Attached: At<byte>(buffer, 0x08) != 0,
                        Partner: At<uint>(buffer, 0x10),
                        Current: At<uint>(buffer, 0x18),
                        PdState: At<uint>(buffer, 0x1C),
                        Request: At<uint>(buffer, 0x20),
                        PowerRole: At<uint>(buffer, 0x28),
                        Charging: At<uint>(buffer, 0x2C),
                        offers));
                }
            }
        }
        finally
        {
            api.FreeProviders(count, providers);
        }
        return found;
    }

    private static T At<T>(byte* buffer, int offset) where T : unmanaged => *(T*)(buffer + offset);

    /// <summary>Empties the buffer and says how big the structure in it is, which is how the DLL tells versions apart.</summary>
    private static void Clear(byte* buffer, int size)
    {
        new Span<byte>(buffer, BufferSize).Clear();
        *(int*)buffer = size;
    }

    private sealed class Functions
    {
        public delegate* unmanaged<uint*, void***, int> GetProviders;
        public delegate* unmanaged<uint, void**, void> FreeProviders;
        public delegate* unmanaged<void*, byte*, int> GetInformation;
        public delegate* unmanaged<void*, uint, byte*, int> GetProperties;
        public delegate* unmanaged<void*, uint, byte*, int> GetState;

        public static Functions? Load()
        {
            if (!NativeLibrary.TryLoad("UsbCApi.dll", typeof(Functions).Assembly, DllImportSearchPath.System32, out nint dll) ||
                !NativeLibrary.TryGetExport(dll, "UsbCApi_GetProviders", out nint getProviders) ||
                !NativeLibrary.TryGetExport(dll, "UsbCApi_FreeProviders", out nint freeProviders) ||
                !NativeLibrary.TryGetExport(dll, "UsbCApi_GetProviderInformation", out nint getInformation) ||
                !NativeLibrary.TryGetExport(dll, "UsbCApi_GetConnectorProperties", out nint getProperties) ||
                !NativeLibrary.TryGetExport(dll, "UsbCApi_GetConnectorState", out nint getState))
            {
                return null;
            }
            return new Functions
            {
                GetProviders = (delegate* unmanaged<uint*, void***, int>)getProviders,
                FreeProviders = (delegate* unmanaged<uint, void**, void>)freeProviders,
                GetInformation = (delegate* unmanaged<void*, byte*, int>)getInformation,
                GetProperties = (delegate* unmanaged<void*, uint, byte*, int>)getProperties,
                GetState = (delegate* unmanaged<void*, uint, byte*, int>)getState,
            };
        }
    }
}
