using BatteryInfo.Core.Diagnostics;
using BatteryInfo.Core.Interop;

namespace BatteryInfo.Core.Input;

/// <summary>Raises <see cref="Changed"/> each time Caps Lock is switched on or off, by reading its toggle state every
/// <see cref="PollInterval"/>. Polling one key's state never sees what else is typed, which a keyboard hook or raw
/// input would, and it works from a background thread without focus or a message loop. The state at
/// <see cref="Start"/> is only remembered, not raised. Events are raised on thread-pool threads.</summary>
public sealed class CapsLockWatcher : IDisposable
{
    /// <summary>Short enough that the popup follows the key press at once; one GetKeyState call costs microseconds.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    private readonly Func<bool> _readState;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly object _pollGate = new();
    private ITimer? _timer;
    private bool? _last;
    private bool _readFailing;
    private bool _disposed;

    /// <summary>Watches this desktop's Caps Lock.</summary>
    public CapsLockWatcher(TimeProvider? time = null)
        : this(User32.IsCapsLockOn, time)
    {
    }

    /// <param name="readState">Whether Caps Lock is on now; tests pass a fake.</param>
    /// <param name="time">The clock whose timer drives the polling; the system's by default.</param>
    public CapsLockWatcher(Func<bool> readState, TimeProvider? time = null)
    {
        _readState = readState;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The new state: true when Caps Lock was switched on.</summary>
    public event EventHandler<bool>? Changed;

    /// <summary>Reads the current state and starts polling. Later calls, and calls after Dispose, do nothing.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _timer is not null) return;
            _last = Read();
            _timer = _time.CreateTimer(_ => Poll(), null, PollInterval, PollInterval);
        }
    }

    public void Dispose()
    {
        ITimer? timer;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            timer = _timer;
            _timer = null;
        }
        timer?.Dispose();
    }

    // A system timer can start a tick while the last one still runs; the poll lock keeps ticks in order, so the events
    // follow the key presses. Handlers run outside the state lock, so Dispose never waits for one.
    private void Poll()
    {
        lock (_pollGate)
        {
            bool isOn;
            lock (_gate)
            {
                if (_disposed || Read() is not { } state) return;
                var previous = _last;
                _last = state;
                if (previous is null || previous == state) return;
                isOn = state;
            }
            Changed?.Invoke(this, isOn);
        }
    }

    // A failing read is logged once per run of failures, not ten times a second; polling goes on, and the next good
    // read is compared with the last good one.
    private bool? Read()
    {
        try
        {
            var isOn = _readState();
            if (_readFailing) Log.Info("Caps Lock can be read again");
            _readFailing = false;
            return isOn;
        }
        catch (Exception e)
        {
            if (!_readFailing) Log.Warn($"Cannot read Caps Lock: {e.Message}");
            _readFailing = true;
            return null;
        }
    }
}
