using BatteryInfo.Core.Bluetooth;
using BatteryInfo.Core.Diagnostics;
using BatteryInfo.Core.Model;
using BatteryInfo.Core.Monitoring;

namespace BatteryInfo.Core.Vendors.Samsung;

internal sealed class SamsungBatteryProvider : IBatteryProvider
{
    internal const string ServiceMarker = "{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&010075_PID&A013_";
    private readonly Func<IReadOnlyList<LeBatteryNode>> _read;
    private readonly BluetoothLEConnectionWatcher _watcher = new("Samsung");

    public SamsungBatteryProvider(Func<IReadOnlyList<LeBatteryNode>>? read = null)
    {
        _read = read ?? (() => WindowsLeBatteryNodes.Read(ServiceMarker, _watcher));
        _watcher.Changed += OnChanged;
    }

    public string Vendor => "Samsung";
    public event EventHandler? RefreshRequested;

    private void OnChanged(object? sender, EventArgs e) => RefreshRequested?.Invoke(this, EventArgs.Empty);

    public Task<IReadOnlyList<DeviceReading>> PollAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var readings = new List<DeviceReading>();
        try
        {
            foreach (var node in _read())
            {
                if (!node.Connected) continue;

                var known = node.Percent is >= 0 and <= 100;
                var name = string.IsNullOrWhiteSpace(node.Name) ? "Galaxy Buds On" : node.Name;
                readings.Add(new DeviceReading("samsung:" + node.Container, Vendor, name, DeviceKind.Earbuds,
                    known ? DeviceStatus.Online : DeviceStatus.Asleep,
                    known ? [BatteryComponent.Single(node.Percent, ChargeState.Unknown)] : [],
                    DateTimeOffset.UtcNow, "GATT (Windows)",
                    Detail: known ? null : "Windows has no battery value for it yet"));
            }
        }
        catch (Exception e)
        {
            Log.Error("Samsung: listing paired Bluetooth LE devices failed", e);
        }
        return Task.FromResult<IReadOnlyList<DeviceReading>>(readings);
    }

    public void Dispose()
    {
        _watcher.Changed -= OnChanged;
        _watcher.Dispose();
    }
}
