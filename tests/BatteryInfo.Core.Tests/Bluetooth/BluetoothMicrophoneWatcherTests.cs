using BatteryInfo.Core.Bluetooth;
using BatteryInfo.Core.Tests.Fakes;

namespace BatteryInfo.Core.Tests.Bluetooth;

public class BluetoothMicrophoneWatcherTests
{
    private readonly ManualTimeProvider _time = new();
    private readonly BluetoothMicrophone _buds = new(Guid.NewGuid(), "Buds", false);
    private readonly List<BluetoothMicrophone> _seen = [];
    private BluetoothMicrophone[]? _devices = [];

    private BluetoothMicrophoneWatcher Start()
    {
        var watcher = new BluetoothMicrophoneWatcher(() => _devices ?? throw new IOException(), _time);
        watcher.Changed += (_, mic) => _seen.Add(mic);
        watcher.Start();
        _time.Advance(TimeSpan.Zero);
        return watcher;
    }

    private void Tick(params BluetoothMicrophone[] devices)
    {
        _devices = devices;
        _time.Advance(BluetoothMicrophoneWatcher.Interval);
    }

    [Fact]
    public void Only_changes_on_the_same_device_notify_even_when_names_match()
    {
        var other = _buds with { Container = Guid.NewGuid(), InUse = true };
        var busy = _buds with { InUse = true };
        _devices = [_buds, other];
        using var watcher = Start();
        Tick(other, busy);
        Tick(busy, other);
        Tick(_buds, other);
        Assert.Equal([busy, _buds], _seen);
    }

    [Fact]
    public void Startup_connect_disconnect_and_reconnect_are_silent()
    {
        _devices = [_buds with { InUse = true }];
        using var watcher = Start();
        Tick();
        Tick(_buds);
        Tick();
        Tick(_buds with { InUse = true });
        Assert.Empty(_seen);
    }

    [Fact]
    public void One_remaining_active_endpoint_keeps_the_pair_busy()
    {
        var busy = _buds with { InUse = true };
        using var watcher = Start();
        Tick(_buds);
        Tick(busy, _buds);
        Tick(_buds, busy);
        Tick(_buds, _buds);
        Assert.Equal([busy, _buds], _seen);
    }

    [Fact]
    public void A_failed_read_is_not_a_release_and_disposal_stops_reporting()
    {
        _devices = [_buds with { InUse = true }];
        using var watcher = Start();
        _devices = null;
        _time.Advance(BluetoothMicrophoneWatcher.Interval);
        Assert.Empty(_seen);
        Tick(_buds);
        watcher.Dispose();
        Tick(_buds with { InUse = true });
        Assert.Equal([_buds], _seen);
    }
}
