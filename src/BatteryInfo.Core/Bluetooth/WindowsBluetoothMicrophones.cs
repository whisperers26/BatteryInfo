using System.Runtime.InteropServices;
using BatteryInfo.Core.Interop;

namespace BatteryInfo.Core.Bluetooth;

/// <summary>Reads session states on active Windows capture endpoints. No audio client or stream is created.</summary>
internal static class WindowsBluetoothMicrophones
{
    private static readonly Guid EnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly CfgMgr32.DevPropKey Bus = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 24);
    private static readonly CfgMgr32.DevPropKey Form = new(new Guid("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E"), 0);
    private static readonly CfgMgr32.DevPropKey Container = new(new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);
    private static readonly CfgMgr32.DevPropKey Name = new(new Guid("B3F8FA53-0004-438E-9003-51A46E139BFC"), 6);

    internal static IReadOnlyList<BluetoothMicrophone> Read()
    {
        const int capture = 1, active = 1;
        var type = Type.GetTypeFromCLSID(EnumeratorClass, throwOnError: true)!;
        using var enumerator = new Com<IMMDeviceEnumerator>((IMMDeviceEnumerator)Activator.CreateInstance(type)!);
        using var devices = new Com<IMMDeviceCollection>(enumerator.Value.EnumAudioEndpoints(capture, active));
        var microphones = new List<BluetoothMicrophone>();
        var count = devices.Value.GetCount();
        for (var i = 0; i < count; i++)
        {
            using var device = new Com<IMMDevice>(devices.Value.Item(i));
            using var store = new Com<IPropertyStore>(device.Value.OpenPropertyStore(0)); // STGM_READ
            var properties = store.Value;
            if (Property(properties, Form) is not uint form ||
                Property(properties, Bus) is not string bus || !BluetoothMicrophone.IsHeadset(bus, form) ||
                Property(properties, Container) is not Guid id || id == Guid.Empty) continue;

            var name = BluetoothMicrophone.DisplayName(Property(properties, Name) as string ?? "");
            microphones.Add(new(id, name, InUse(SessionStates(device.Value))));
        }
        return microphones;
    }

    internal static bool InUse(IEnumerable<int> states) => states.Contains(1); // AudioSessionStateActive

    private static IEnumerable<int> SessionStates(IMMDevice device)
    {
        const int clsctxAll = 23;
        var iid = typeof(IAudioSessionManager2).GUID;
        using var manager = new Com<IAudioSessionManager2>(device.Activate(ref iid, clsctxAll, IntPtr.Zero));
        using var sessions = new Com<IAudioSessionEnumerator>(manager.Value.GetSessionEnumerator());
        var count = sessions.Value.GetCount();
        for (var i = 0; i < count; i++)
        {
            using var session = new Com<IAudioSessionControl>(sessions.Value.GetSession(i));
            yield return session.Value.GetState();
        }
    }

    private static object? Property(IPropertyStore store, CfgMgr32.DevPropKey key)
    {
        store.GetValue(ref key, out var value);
        try
        {
            return (VarEnum)value.Type switch
            {
                VarEnum.VT_UI4 => value.Number,
                VarEnum.VT_LPWSTR => Marshal.PtrToStringUni(value.Pointer),
                VarEnum.VT_CLSID when value.Pointer != IntPtr.Zero => Marshal.PtrToStructure<Guid>(value.Pointer),
                _ => null,
            };
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public uint Number;
        [FieldOffset(8)] public IntPtr Pointer;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    private readonly struct Com<T>(T value) : IDisposable where T : class
    {
        public T Value { get; } = value;
        public void Dispose() => Marshal.ReleaseComObject(Value);
    }

    // Only the leading vtable slots through the last method used, in Windows SDK order.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        IMMDeviceCollection EnumAudioEndpoints(int flow, int state);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        int GetCount();
        IMMDevice Item(int index);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        IAudioSessionManager2 Activate(ref Guid iid, int context, IntPtr parameters);
        IPropertyStore OpenPropertyStore(int access);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount();
        void GetAt();
        void GetValue(ref CfgMgr32.DevPropKey key, out PropVariant value);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        IAudioSessionEnumerator GetSessionEnumerator();
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        int GetCount();
        IAudioSessionControl GetSession(int index);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        int GetState();
    }
}
