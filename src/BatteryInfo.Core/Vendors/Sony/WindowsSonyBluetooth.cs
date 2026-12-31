using BatteryInfo.Core.Bluetooth;
using BatteryInfo.Core.Model;

namespace BatteryInfo.Core.Vendors.Sony;

/// <summary>The real side of the Sony provider: Sony LE buds found from their GATT service nodes, and each bud's
/// connected flag, battery level and side rank read from its <c>BTHLE\DEV_</c> node with cfgmgr32
/// (docs/protocols/sony.md §1-§3). Nothing is sent to the buds; connection events come from WinRT.</summary>
public sealed class WindowsSonyBluetooth : ISonyBluetooth
{
    private const string FallbackName = "Sony earbuds";

    /// <summary>Vendor id source 2 (USB-IF) and vendor 0x054C (Sony) in a BTHLEDEVICE service node id.</summary>
    internal const string SonyVendorMarker = "_DEV_VID&02054C_";

    private readonly BluetoothLEConnectionWatcher _watcher = new("Sony");

    public event EventHandler? ConnectionChanged
    {
        add => _watcher.Changed += value;
        remove => _watcher.Changed -= value;
    }

    public IReadOnlyList<SonyDevice> FindPaired()
    {
        var nodes = WindowsLeBatteryNodes.Read(SonyVendorMarker, _watcher);
        return nodes.GroupBy(b => b.Container)
            .Select(g => Device(g.Key, g.Select(b => b.Name), g.OrderBy(b => b.Address)
                .Select(b => new SonyBud(b.Address, b.Connected, b.Percent, b.SideRank)).ToList()))
            .ToList();
    }

    public void Dispose() => _watcher.Dispose();

    /// <summary>A pair of buds is earbuds; one LE node (headphones over LE Audio) is a headset.</summary>
    internal static SonyDevice Device(string container, IEnumerable<string> names, IReadOnlyList<SonyBud> buds)
    {
        var name = names.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? FallbackName;
        return new SonyDevice(container, name, buds.Count >= 2 ? DeviceKind.Earbuds : DeviceKind.Headset, buds);
    }
}
