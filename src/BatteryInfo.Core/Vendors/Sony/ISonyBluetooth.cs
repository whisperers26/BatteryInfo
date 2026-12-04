using BatteryInfo.Core.Model;

namespace BatteryInfo.Core.Vendors.Sony;

/// <summary>A paired Sony LE Audio device: its buds, grouped by Windows' device container.</summary>
/// <param name="ContainerId">Windows' container id shared by the buds, e.g. "AC002F4A-5DF2-5F20-9384-7BB97011E93D".</param>
/// <param name="Name">Its Bluetooth name, e.g. "WF-1000XM6".</param>
public sealed record SonyDevice(string ContainerId, string Name, DeviceKind Kind, IReadOnlyList<SonyBud> Buds);

/// <summary>What the Sony provider reads from Windows, behind an interface so it can be tested without a radio.
/// Nothing here talks to the devices: it reads values Windows already holds (docs/protocols/sony.md §3).</summary>
public interface ISonyBluetooth : IDisposable
{
    /// <summary>Paired Sony LE devices known to Windows, connected or not.</summary>
    IReadOnlyList<SonyDevice> FindPaired();

    /// <summary>Raised when a known bud connects or disconnects.</summary>
    event EventHandler? ConnectionChanged;
}
