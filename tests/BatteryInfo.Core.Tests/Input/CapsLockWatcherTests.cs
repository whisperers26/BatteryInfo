using BatteryInfo.Core.Diagnostics;
using BatteryInfo.Core.Input;
using BatteryInfo.Core.Tests.Fakes;

namespace BatteryInfo.Core.Tests.Input;

public sealed class CapsLockWatcherTests : IDisposable
{
    private readonly ManualTimeProvider _time = new();
    private readonly List<bool> _changes = [];
    private readonly List<CapsLockWatcher> _watchers = [];
    private bool _isOn;
    private Exception? _readError;
    private int _reads;

    public void Dispose()
    {
        foreach (var watcher in _watchers) watcher.Dispose();
    }

    private CapsLockWatcher Watcher()
    {
        var watcher = new CapsLockWatcher(() =>
        {
            _reads++;
            return _readError is null ? _isOn : throw _readError;
        }, _time);
        watcher.Changed += (_, isOn) => _changes.Add(isOn);
        _watchers.Add(watcher);
        return watcher;
    }

    private void Poll() => _time.Advance(CapsLockWatcher.PollInterval);

    [Fact]
    public void The_state_at_start_raises_nothing()
    {
        _isOn = true;
        Watcher().Start();

        Poll();
        Poll();

        Assert.Empty(_changes);
    }

    [Fact]
    public void Each_change_raises_once_with_the_new_state()
    {
        Watcher().Start();

        _isOn = true;
        Poll();
        Poll();
        _isOn = false;
        Poll();
        Poll();

        Assert.Equal([true, false], _changes);
    }

    [Fact]
    public void Nothing_is_read_before_start()
    {
        Watcher();

        _isOn = true;
        Poll();

        Assert.Equal(0, _reads);
        Assert.Empty(_changes);
    }

    [Fact]
    public void Starting_twice_keeps_one_timer()
    {
        var watcher = Watcher();
        watcher.Start();
        watcher.Start();

        _isOn = true;
        Poll();

        Assert.Equal([true], _changes);
    }

    [Fact]
    public void Nothing_is_raised_after_dispose()
    {
        var watcher = Watcher();
        watcher.Start();

        watcher.Dispose();
        _isOn = true;
        Poll();

        Assert.Empty(_changes);
    }

    [Fact]
    public void Start_after_dispose_does_nothing()
    {
        var watcher = Watcher();
        watcher.Dispose();

        watcher.Start();
        _isOn = true;
        Poll();

        Assert.Equal(0, _reads);
    }

    [Fact]
    public void A_failing_read_is_logged_once_and_polling_goes_on()
    {
        var lines = new List<string>();
        void OnLine(string line)
        {
            lock (lines) lines.Add(line);
        }
        Log.LineWritten += OnLine;
        try
        {
            Watcher().Start();

            _readError = new InvalidOperationException("input desktop gone");
            Poll();
            Poll();
            _readError = null;
            _isOn = true;
            Poll();

            // Other tests log on other threads meanwhile, so read a copy taken under the lock.
            string[] seen;
            lock (lines) seen = [.. lines];
            Assert.Single(seen, l => l.Contains("input desktop gone", StringComparison.Ordinal));
            Assert.Equal([true], _changes);
        }
        finally
        {
            Log.LineWritten -= OnLine;
        }
    }

    [Fact]
    public void A_failing_first_read_takes_the_next_good_read_as_the_start_state()
    {
        _readError = new InvalidOperationException("no desktop");
        Watcher().Start();

        _readError = null;
        _isOn = true;
        Poll();
        _isOn = false;
        Poll();

        Assert.Equal([false], _changes);
    }
}
