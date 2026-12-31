using System.Globalization;
using BatteryInfo.Core.Interop;

namespace BatteryInfo.Core.Bluetooth;

internal sealed record LeBatteryNode(string Container, string Name, ulong Address,
    bool Connected, int? Percent, int? SideRank);

/// <summary>Reads cached properties of LE devices identified by their service nodes.</summary>
internal static unsafe class WindowsLeBatteryNodes
{
    private const uint DevpropTypeByte = 0x03;
    private const uint DevpropTypeGuid = 0x0D;
    private const uint DevpropTypeBoolean = 0x11;
    private const uint DevpropTypeString = 0x12;

    private static readonly CfgMgr32.DevPropKey FriendlyName = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
    private static readonly CfgMgr32.DevPropKey ContainerId = new(new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);
    private static readonly CfgMgr32.DevPropKey IsConnected = new(new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), 15);
    private static readonly CfgMgr32.DevPropKey BatteryLevel = new(new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);
    private static readonly CfgMgr32.DevPropKey SideRank = new(new Guid("995EF0B0-7EB3-4A8B-B9CE-068BB3F4AF69"), 4);

    internal static IReadOnlyList<LeBatteryNode> Read(string serviceMarker, BluetoothLEConnectionWatcher watcher)
    {
        var addresses = Addresses(CfgMgr32.GetPresentDeviceIds("BTHLEDEVICE"), serviceMarker);
        if (addresses.Count == 0) return [];

        var nodes = CfgMgr32.GetPresentDeviceIds("BTHLE");
        var devices = new List<LeBatteryNode>();
        foreach (var address in addresses)
        {
            if (DeviceNode(nodes, address) is not { } id ||
                CfgMgr32.CM_Locate_DevNode(out var devInst, id, CfgMgr32.CmLocateDevnodeNormal) != CfgMgr32.CrSuccess ||
                ReadGuid(devInst, ContainerId) is not { } container)
            {
                continue;
            }

            devices.Add(new LeBatteryNode(container.ToString("D").ToUpperInvariant(), ReadString(devInst, FriendlyName) ?? "",
                address, ReadByte(devInst, IsConnected, DevpropTypeBoolean) is > 0,
                ReadByte(devInst, BatteryLevel, DevpropTypeByte), ReadByte(devInst, SideRank, DevpropTypeByte)));
            watcher.Watch(address);
        }
        return devices;
    }

    /// <summary>The LE addresses of matching GATT service nodes, e.g. 0x581862BA4966 from
    /// BTHLEDEVICE\{0000180F-…}_DEV_VID&amp;02054C_PID&amp;0F86_REV&amp;0205_581862BA4966\C&amp;80B37D2&amp;0&amp;0031.</summary>
    internal static IReadOnlyList<ulong> Addresses(IEnumerable<string> serviceNodeIds, string serviceMarker)
    {
        var addresses = new SortedSet<ulong>();
        foreach (var id in serviceNodeIds)
        {
            if (!id.Contains(serviceMarker, StringComparison.OrdinalIgnoreCase)) continue;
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
