using BatteryInfo.Core.Diagnostics;
using BatteryInfo.Core.Model;
using BatteryInfo.Core.Monitoring;

namespace BatteryInfo.Core.Vendors.Sony;

/// <summary>Sony LE Audio earbuds (WF-1000XM6): each bud's GATT Battery Level, as Windows already keeps it
/// (docs/protocols/sony.md). Nothing is ever sent to the earbuds: Sony's own protocol would need the classic link,
/// which is not connected while LE Audio is in use, and its neighbouring commands change settings.</summary>
/// <remarks>Earbuds with no bud connected give no reading, so the store shows them as not connected with their last
/// real value; Windows keeps a bud's last level while it sits in its case.</remarks>
public sealed class SonyBatteryProvider : IBatteryProvider
{
    public const string VendorName = "Sony";

    /// <summary>The <see cref="DeviceReading.Source"/> of these readings.</summary>
    public const string GattSource = "GATT (Windows)";

    private readonly ISonyBluetooth _bluetooth;
    private readonly TimeProvider _time;
    private bool _disposed;

    /// <summary>Reads the earbuds through Windows' device properties.</summary>
    public SonyBatteryProvider() : this(new WindowsSonyBluetooth())
    {
    }

    public SonyBatteryProvider(ISonyBluetooth bluetooth, TimeProvider? time = null)
    {
        _bluetooth = bluetooth;
        _time = time ?? TimeProvider.System;
        _bluetooth.ConnectionChanged += OnConnectionChanged;
    }

    public string Vendor => VendorName;

    public event EventHandler? RefreshRequested;

    public static string DeviceId(string containerId) => "sony:" + containerId;

    public Task<IReadOnlyList<DeviceReading>> PollAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);
        var readings = new List<DeviceReading>();
        foreach (var device in FindPaired())
        {
            if (Read(device) is { } reading) readings.Add(reading);
        }
        return Task.FromResult<IReadOnlyList<DeviceReading>>(readings);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _bluetooth.ConnectionChanged -= OnConnectionChanged;
        _bluetooth.Dispose();
    }

    private void OnConnectionChanged(object? sender, EventArgs e) => RefreshRequested?.Invoke(this, EventArgs.Empty);

    private IReadOnlyList<SonyDevice> FindPaired()
    {
        try
        {
            return _bluetooth.FindPaired();
        }
        catch (Exception e)
        {
            Log.Error("Sony: listing paired Bluetooth LE devices failed", e);
            return [];
        }
    }

    private DeviceReading? Read(SonyDevice device)
    {
        if (!device.Buds.Any(b => b.Connected)) return null;

        var components = SonyBatteryLayout.Components(device.Buds);
        var known = components.Any(c => c.Percent is not null);
        return new DeviceReading(DeviceId(device.ContainerId), VendorName, device.Name, device.Kind,
            known ? DeviceStatus.Online : DeviceStatus.Asleep, known ? components : [], _time.GetUtcNow(), GattSource,
            Detail: known ? null : "Windows has no battery value for it yet");
    }
}
