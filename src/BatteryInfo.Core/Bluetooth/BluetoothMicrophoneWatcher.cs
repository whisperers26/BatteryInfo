using BatteryInfo.Core.Diagnostics;

namespace BatteryInfo.Core.Bluetooth;

/// <summary>Reports the first active capture session and the last one's release per Bluetooth headset.
/// A first sighting (including after reconnect) establishes a silent baseline.</summary>
public sealed class BluetoothMicrophoneWatcher : IDisposable
{
    internal static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(500);
    private readonly Func<IReadOnlyList<BluetoothMicrophone>> _read;
    private readonly ITimer _timer;
    private readonly object _gate = new();
    private Dictionary<Guid, BluetoothMicrophone> _last = [];
    private bool _started;
    private bool _failed;
    private volatile bool _disposed;

    public BluetoothMicrophoneWatcher(TimeProvider? time = null)
        : this(WindowsBluetoothMicrophones.Read, time ?? TimeProvider.System)
    {
    }

    internal BluetoothMicrophoneWatcher(Func<IReadOnlyList<BluetoothMicrophone>> read, TimeProvider time)
    {
        _read = read;
        _timer = time.CreateTimer(_ => Poll(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public event EventHandler<BluetoothMicrophone>? Changed;

    public void Start()
    {
        lock (_gate)
        {
            if (_started || _disposed) return;
            _started = true;
            _timer.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer.Dispose();
        }
    }

    private void Poll()
    {
        try
        {
            if (_disposed) return;
            var current = _read().GroupBy(m => m.Container)
                .ToDictionary(g => g.Key, g => g.FirstOrDefault(m => m.InUse) ?? g.First());
            var previous = _last;
            _last = current;
            foreach (var mic in current.Values)
            {
                if (_disposed) return;
                if (!previous.TryGetValue(mic.Container, out var prior))
                {
                    if (Log.TraceFrames) Log.Info($"Bluetooth mic: {mic.DeviceName}, in use: {mic.InUse}");
                }
                else if (prior.InUse != mic.InUse) Changed?.Invoke(this, mic);
            }
            _failed = false;
        }
        catch (Exception e)
        {
            if (!_failed) Log.Warn($"Cannot read Bluetooth microphone activity: {e.Message}");
            _failed = true;
        }
        finally
        {
            // Use a one-shot timer so a slow Core Audio query never overlaps the next one.
            lock (_gate)
            {
                if (!_disposed) _timer.Change(Interval, Timeout.InfiniteTimeSpan);
            }
        }
    }
}
