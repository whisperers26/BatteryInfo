using System.Globalization;
using BatteryInfo.Core.Bluetooth;
using BatteryInfo.Core.Interop;
using BatteryInfo.Core.Model;

namespace BatteryInfo.Core.Vendors.Sony;

/// <summary>The real side of the Sony provider: Sony LE buds found from their GATT service nodes, and each bud's
/// connected flag, battery level and side rank read from its <c>BTHLE\DEV_</c> node with cfgmgr32
/// (docs/protocols/sony.md §1-§3). Nothing is sent to the buds; connection events come from WinRT.</summary>
public sealed unsafe class WindowsSonyBluetooth : ISonyBluetooth
{
    private const string FallbackName = "Sony earbuds";

    /// <summary>Vendor id source 2 (USB-IF) and vendor 0x054C (Sony) in a BTHLEDEVICE service node id.</summary>
    private const string SonyVendorMarker = "_DEV_VID&02054C_";

    private const uint DevpropTypeByte = 0x03;
    private const uint DevpropTypeGuid = 0x0D;
    private const uint DevpropTypeBoolean = 0x11;
    private const uint DevpropTypeString = 0x12;

    private static readonly CfgMgr32.DevPropKey FriendlyName = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
    private static readonly CfgMgr32.DevPropKey ContainerId = new(new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);
    private static readonly CfgMgr32.DevPropKey IsConnected = new(new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), 15);
    private static readonly CfgMgr32.DevPropKey BatteryLevel = new(new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);
    private static readonly CfgMgr32.DevPropKey SideRank = new(new Guid("995EF0B0-7EB3-4A8B-B9CE-068BB3F4AF69"), 4);

    private readonly BluetoothLEConnectionWatcher _watcher = new("Sony");

    public event EventHandler? ConnectionChanged
    {
        add => _watcher.Changed += value;
        remove => _watcher.Changed -= value;
    }

    public IReadOnlyList<SonyDevice> FindPaired()
    {
        var addresses = SonyAddresses(CfgMgr32.GetPresentDeviceIds("BTHLEDEVICE"));
        if (addresses.Count == 0) return [];

        var nodes = CfgMgr32.GetPresentDeviceIds("BTHLE");
        var buds = new List<(string Container, string Name, SonyBud Bud)>();
        foreach (var address in addresses)
        {
            if (DeviceNode(nodes, address) is not { } id ||
                CfgMgr32.CM_Locate_DevNode(out var devInst, id, CfgMgr32.CmLocateDevnodeNormal) != CfgMgr32.CrSuccess ||
                ReadGuid(devInst, ContainerId) is not { } container)
            {
                continue;
            }

            var bud = new SonyBud(address, ReadByte(devInst, IsConnected, DevpropTypeBoolean) is > 0,
                ReadByte(devInst, BatteryLevel, DevpropTypeByte), ReadByte(devInst, SideRank, DevpropTypeByte));
            buds.Add((container.ToString("D").ToUpperInvariant(), ReadString(devInst, FriendlyName) ?? "", bud));
            _watcher.Watch(address);
        }

        return buds.GroupBy(b => b.Container)
            .Select(g => Device(g.Key, g.Select(b => b.Name), g.Select(b => b.Bud).OrderBy(b => b.Address).ToList()))
            .ToList();
    }

    public void Dispose() => _watcher.Dispose();

    /// <summary>The LE addresses of Sony GATT service nodes, e.g. 0x581862BA4966 from
    /// BTHLEDEVICE\{0000180F-…}_DEV_VID&amp;02054C_PID&amp;0F86_REV&amp;0205_581862BA4966\C&amp;80B37D2&amp;0&amp;0031.</summary>
    internal static IReadOnlyList<ulong> SonyAddresses(IEnumerable<string> serviceNodeIds)
    {
        var addresses = new SortedSet<ulong>();
        foreach (var id in serviceNodeIds)
        {
            if (!id.Contains(SonyVendorMarker, StringComparison.OrdinalIgnoreCase)) continue;
            var device = id.Split('\\') is [_, var part, ..] ? part : "";
            var underscore = device.LastIndexOf('_');
            if (underscore < 0 || device.Length - underscore - 1 != 12) continue;
            if (ulong.TryParse(device.AsSpan(underscore + 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var address))
            {
                addresses.Add(address);
            }
        }
        return addresses.ToList();
    }

    /// <summary>The bud's own node, e.g. BTHLE\DEV_581862BA4966\B&amp;44EB812&amp;0&amp;581862BA4966.</summary>
    internal static string? DeviceNode(IEnumerable<string> bthleIds, ulong address)
    {
        var prefix = $@"BTHLE\DEV_{BluetoothBatteryProperty.FormatAddress(address)}\";
        return bthleIds.FirstOrDefault(id => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A pair of buds is earbuds; one LE node (headphones over LE Audio) is a headset.</summary>
    internal static SonyDevice Device(string container, IEnumerable<string> names, IReadOnlyList<SonyBud> buds)
    {
        var name = names.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? FallbackName;
        return new SonyDevice(container, name, buds.Count >= 2 ? DeviceKind.Earbuds : DeviceKind.Headset, buds);
    }

    private static int? ReadByte(uint devInst, CfgMgr32.DevPropKey key, uint expectedType)
    {
        byte value;
        uint size = 1;
        var cr = CfgMgr32.CM_Get_DevNode_Property(devInst, ref key, out var type, &value, ref size, 0);
        return cr == CfgMgr32.CrSuccess && type == expectedType && size == 1 ? value : null;
    }

    private static Guid? ReadGuid(uint devInst, CfgMgr32.DevPropKey key)
    {
        Guid value;
        uint size = (uint)sizeof(Guid);
        var cr = CfgMgr32.CM_Get_DevNode_Property(devInst, ref key, out var type, (byte*)&value, ref size, 0);
        return cr == CfgMgr32.CrSuccess && type == DevpropTypeGuid && size == sizeof(Guid) ? value : null;
    }

    private static string? ReadString(uint devInst, CfgMgr32.DevPropKey key)
    {
        const int capacity = 256;
        var buffer = stackalloc char[capacity];
        uint size = capacity * sizeof(char);
        var cr = CfgMgr32.CM_Get_DevNode_Property(devInst, ref key, out var type, (byte*)buffer, ref size, 0);
        if (cr != CfgMgr32.CrSuccess || type != DevpropTypeString || size < sizeof(char)) return null;
        return new string(buffer, 0, (int)(size / sizeof(char))).TrimEnd('\0');
    }
}
