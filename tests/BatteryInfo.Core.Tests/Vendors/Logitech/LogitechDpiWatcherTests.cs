using System.Collections.Concurrent;
using BatteryInfo.Core.Diagnostics;
using BatteryInfo.Core.Hid;
using BatteryInfo.Core.Monitoring;
using BatteryInfo.Core.Tests.Fakes;
using BatteryInfo.Core.Vendors.Logitech;

namespace BatteryInfo.Core.Tests.Vendors.Logitech;

// The watcher reads on threads of its own, so these tests wait for what it raises (or for a later device's change,
// which is handled after every report queued before it).
public sealed class LogitechDpiWatcherTests : IDisposable
{
    private static readonly HidppTimings FastTimings = new(
        Register: TimeSpan.FromMilliseconds(200),
        Ping: TimeSpan.FromMilliseconds(200),
        Feature: TimeSpan.FromMilliseconds(200),
        Slice: TimeSpan.FromMilliseconds(1),
        BusyRetryDelay: TimeSpan.FromMilliseconds(1));

    private static readonly TimeSpan ListenSlice = TimeSpan.FromMilliseconds(5);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    // Captured live on the PRO X2 SUPERSTRIKE: each DPI button press sends the 0x8100 index event, then the 0x2202 one.
    private static readonly byte[] ProfileEvent = Long("11 01 0E 10 01");
    private static readonly byte[] Dpi1200 = Long("11 01 09 00 00 04 B0 04 B0 02");
    private static readonly byte[] Dpi1600 = Long("11 01 09 00 00 06 40 06 40 02");
    private static readonly byte[] Dpi800 = Long("11 01 09 00 00 03 20 03 20 02");
    private static readonly byte[] Slot2Dpi1600 = Long("11 02 09 00 00 06 40 06 40 02");

    // Receiver 0x41 notifications for slot 1: the link came up, or went down (bit 6 of byte 4) as the mouse slept.
    private static readonly byte[] SlotConnected = Convert.FromHexString("1001410C02BD40");
    private static readonly byte[] SlotLinkLost = Convert.FromHexString("1001410C42BD40");

    private readonly FakeHidBackend _backend = new();
    private readonly ManualTimeProvider _time = new();
    private readonly FakeChanges _changes = new();
    private readonly FakeHidppReceiver _receiver;
    private readonly FakeHidppDevice _mouse;
    private readonly BlockingCollection<DpiChange> _seen = [];
    private readonly List<LogitechDpiWatcher> _watchers = [];

    public LogitechDpiWatcherTests()
    {
        _receiver = Receiver(_backend);
        _mouse = Mouse(_receiver.Pair(1));
    }

    public void Dispose()
    {
        foreach (var watcher in _watchers) watcher.Dispose();
    }

    private static byte[] Long(string hex)
    {
        var report = new byte[HidppProtocol.LongLength];
        Convert.FromHexString(hex.Replace(" ", "")).CopyTo(report, 0);
        return report;
    }

    private static FakeHidppReceiver Receiver(FakeHidBackend backend, ushort productId = 0xC54D, bool wired = false)
    {
        var receiver = wired
            ? new FakeHidppReceiver(backend, productId, @"USB\VID_046D&PID_C0A8\5&1A2B3C4D&0&3", wired: true)
            : new FakeHidppReceiver(backend, productId);
        receiver.Short.WaitForInput = true;
        receiver.Long.WaitForInput = true;
        return receiver;
    }

    // The features the PRO X2 SUPERSTRIKE has at these indexes, besides the fake's defaults.
    private static FakeHidppDevice Mouse(FakeHidppDevice device)
    {
        device.Features[HidppFeature.ExtendedAdjustableDpi] = 0x09;
        device.Features[0x8100] = 0x0E;
        return device;
    }

    private LogitechDpiWatcher Start(FakeHidBackend? backend = null, byte softwareId = LogitechDpiWatcher.AppSoftwareId)
    {
        var watcher = new LogitechDpiWatcher(backend ?? _backend, _changes, _time, FastTimings, ListenSlice, softwareId);
        _watchers.Add(watcher);
        watcher.Changed += (_, change) => _seen.Add(change);
        watcher.Start();
        return watcher;
    }

    private DpiChange Next()
    {
        Assert.True(_seen.TryTake(out var change, Patience), "no DPI change was raised");
        return change;
    }

    private void AssertNoMoreChanges() => Assert.False(_seen.TryTake(out _, TimeSpan.FromMilliseconds(100)));

    private static void WaitUntil(Func<bool> condition) => Assert.True(SpinWait.SpinUntil(condition, Patience));

    private int LookupsOf(byte deviceIndex) => _receiver.CallsTo(deviceIndex, 0x00, 0);

    [Fact]
    public void The_first_press_looks_up_the_dpi_feature_and_is_shown()
    {
        Start();

        _receiver.Long.Enqueue(ProfileEvent);
        _receiver.Long.Enqueue(Dpi1200);

        var change = Next();
        Assert.Equal(("PRO X2 SUPERSTRIKE", 1200, 1200), (change.DeviceName, change.DpiX, change.DpiY));
        Assert.EndsWith("#01", change.DeviceKey, StringComparison.Ordinal);
        AssertNoMoreChanges();
    }

    [Fact]
    public void Later_presses_use_the_index_already_looked_up()
    {
        Start();
        _receiver.Long.Enqueue(ProfileEvent);
        _receiver.Long.Enqueue(Dpi1200);
        Next();
        var lookups = LookupsOf(1);

        foreach (var press in new[] { Dpi1600, Dpi800, Dpi1200 })
        {
            _receiver.Long.Enqueue(ProfileEvent);
            _receiver.Long.Enqueue(press);
        }

        Assert.Equal([1600, 800, 1200], new[] { Next(), Next(), Next() }.Select(c => c.DpiX));
        Assert.Equal(lookups, LookupsOf(1));
    }

    [Fact]
    public void A_mouse_without_the_dpi_feature_is_looked_up_once_and_ignored()
    {
        _mouse.Features.Remove(HidppFeature.ExtendedAdjustableDpi);
        Mouse(_receiver.Pair(2));
        Start();

        _receiver.Long.Enqueue(Dpi1200);
        _receiver.Long.Enqueue(Dpi1600);
        _receiver.Long.Enqueue(Slot2Dpi1600);

        Assert.EndsWith("#02", Next().DeviceKey, StringComparison.Ordinal);
        AssertNoMoreChanges();
        Assert.Equal(1, LookupsOf(1));
    }

    [Fact]
    public void A_connection_notification_drops_the_lookup()
    {
        Start();
        _receiver.Long.Enqueue(Dpi1200);
        Next();
        var lookups = LookupsOf(1);

        _receiver.Short.Enqueue(Convert.FromHexString("1001410C02BD40")); // slot 1 connected
        WaitUntil(() => _receiver.Short.Pending == 0);
        _receiver.Long.Enqueue(Dpi1600);

        Assert.Equal(1600, Next().DpiX);
        Assert.Equal(2 * lookups, LookupsOf(1));
    }

    [Fact]
    public void A_reconnect_event_drops_the_lookup()
    {
        Start();
        _receiver.Long.Enqueue(Dpi1200);
        Next();
        var lookups = LookupsOf(1);

        _receiver.Long.Enqueue(Long("11 01 04 00 01 01 01"));
        _receiver.Long.Enqueue(Dpi1600);

        Assert.Equal(1600, Next().DpiX);
        Assert.Equal(2 * lookups, LookupsOf(1));
    }

    // Seen live on the PRO X2 SUPERSTRIKE: each time it wakes from sleep it reconnects and, within about 100 ms,
    // sends a 0x2202 event with the DPI it already had, though no button was pressed.
    [Fact]
    public void The_dpi_a_mouse_announces_when_it_wakes_is_not_shown()
    {
        Start();
        _receiver.Long.Enqueue(Dpi1200);
        Next();

        _receiver.Short.Enqueue(SlotLinkLost);
        _receiver.Short.Enqueue(SlotConnected);
        WaitUntil(() => _receiver.Short.Pending == 0);
        _receiver.Long.Enqueue(Long("11 01 04 00 01 01 01"));
        _receiver.Long.Enqueue(Dpi1200);
        _receiver.Long.Enqueue(Dpi1600);

        Assert.Equal(1600, Next().DpiX);
        AssertNoMoreChanges();
    }

    [Fact]
    public void A_reconnect_event_alone_also_marks_a_wake()
    {
        Start();
        _receiver.Long.Enqueue(Dpi1200);
        Next();

        _receiver.Long.Enqueue(Long("11 01 04 00 01 01 01"));
        _receiver.Long.Enqueue(Dpi1200);
        _receiver.Long.Enqueue(Dpi1600);

        Assert.Equal(1600, Next().DpiX);
    }

    // The app started while the mouse slept, so the reconnect itself is the event that looks the mouse up.
    [Fact]
    public void A_reconnect_event_that_starts_the_lookup_also_marks_a_wake()
    {
        Start();

        _receiver.Long.Enqueue(Long("11 01 04 00 01 01 01"));
        _receiver.Long.Enqueue(Dpi1200);
        _receiver.Long.Enqueue(Dpi1600);

        Assert.Equal(1600, Next().DpiX);
    }

    [Fact]
    public void The_first_event_after_a_lost_link_also_marks_a_wake()
    {
        Start();
        _receiver.Long.Enqueue(Dpi1200);
        Next();

        _receiver.Short.Enqueue(SlotLinkLost);
        WaitUntil(() => _receiver.Short.Pending == 0);
        _receiver.Long.Enqueue(Dpi1200);
        _receiver.Long.Enqueue(Dpi1600);

        Assert.Equal(1600, Next().DpiX);
    }

    [Fact]
    public void A_wake_before_any_press_is_not_shown_either()
    {
        Start();

        _receiver.Short.Enqueue(SlotConnected);
        WaitUntil(() => _receiver.Short.Pending == 0);
        _receiver.Long.Enqueue(Dpi1200);
        _receiver.Long.Enqueue(Dpi1600);

        Assert.Equal(1600, Next().DpiX);
    }

    [Fact]
    public void A_press_that_wakes_the_mouse_to_another_dpi_is_shown()
    {
        Start();
        _receiver.Long.Enqueue(Dpi1200);
        Next();

        _receiver.Short.Enqueue(SlotConnected);
        WaitUntil(() => _receiver.Short.Pending == 0);
        _receiver.Long.Enqueue(Dpi1600);

        Assert.Equal(1600, Next().DpiX);
    }

    [Fact]
    public void The_same_dpi_long_after_a_wake_is_a_press_and_is_shown()
    {
        Mouse(_receiver.Pair(2));
        Start();
        _receiver.Long.Enqueue(Dpi1200);
        Next();

        // The second mouse's press is handled after the wake, so the clock moves only once the wake has its time.
        _receiver.Short.Enqueue(SlotConnected);
        WaitUntil(() => _receiver.Short.Pending == 0);
        _receiver.Long.Enqueue(Slot2Dpi1600);
        Next();
        _time.Advance(LogitechDpiWatcher.WakeAnnouncementWindow);
        _receiver.Long.Enqueue(Dpi1200);

        Assert.Equal(1200, Next().DpiX);
    }

    [Fact]
    public void Only_one_announcement_is_skipped_per_wake()
    {
        Start();
        _receiver.Long.Enqueue(Dpi1200);
        Next();

        _receiver.Short.Enqueue(SlotConnected);
        WaitUntil(() => _receiver.Short.Pending == 0);
        _receiver.Long.Enqueue(Dpi1200);
        _receiver.Long.Enqueue(Dpi1200);

        Assert.Equal(1200, Next().DpiX);
        AssertNoMoreChanges();
    }

    [Fact]
    public void The_battery_providers_replies_are_not_taken_for_the_watchers()
    {
        // The provider asks with software id 0x0C; both see every reply. Its getFeature reply names another index.
        _receiver.Noise = frame => frame[2] == 0x00 && frame[3] >> 4 == 0
            ? [(true, Long("11 01 00 0C 05 00 00")), (true, Long("11 01 01 1C 00 01 00 00"))]
            : [];
        Start();

        _receiver.Long.Enqueue(Dpi1200);

        Assert.Equal(1200, Next().DpiX);
    }

    [Fact]
    public void A_cli_watcher_beside_the_app_takes_only_its_own_replies()
    {
        // The tray app's watcher looks the mouse up at the same moment, so every request is answered for it too
        // (twice here, as a stale copy would sit in the queue), with software id 0x0E and indexes that are wrong for us.
        _receiver.Noise = frame => frame[1] == 0x01
            ? Enumerable.Repeat((true, Long($"11 01 {frame[2]:X2} {frame[3] & 0xF0 | LogitechDpiWatcher.AppSoftwareId:X2} 05 00 01")), 2)
            : [];
        Start(softwareId: LogitechDpiWatcher.CliSoftwareId);

        _receiver.Long.Enqueue(Dpi1200);

        var change = Next();
        Assert.Equal(("PRO X2 SUPERSTRIKE", 1200), (change.DeviceName, change.DpiX));
        Assert.All(_receiver.Short.Written.Where(f => f[1] == 0x01), f => Assert.Equal(LogitechDpiWatcher.CliSoftwareId, f[3] & 0x0F));
    }

    [Theory]
    [InlineData((byte)0x00)]
    [InlineData((byte)0x10)]
    [InlineData(LogitechBatteryProvider.SoftwareId)]
    public void A_software_id_the_watcher_cannot_use_is_refused(byte softwareId) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new LogitechDpiWatcher(_backend, softwareId: softwareId));

    [Fact]
    public void Only_lookups_are_sent_and_nothing_to_the_dpi_or_profile_features()
    {
        Start();
        _receiver.Long.Enqueue(ProfileEvent);
        _receiver.Long.Enqueue(Dpi1200);
        Next();
        _watchers[0].Dispose();

        Assert.Empty(_receiver.Long.Written);
        Assert.All(_receiver.Short.Written, frame =>
        {
            Assert.Equal(LogitechDpiWatcher.AppSoftwareId, frame[3] & 0x0F);
            var function = frame[3] >> 4;
            var allowed = (frame[2], function) is (0x00, 0) // IRoot getFeature
                or (0x01, 1)                                 // FEATURE_SET getFeatureId
                or (0x03, 0) or (0x03, 1);                   // DEVICE_NAME length and name
            Assert.True(allowed, $"unexpected frame {Log.Hex(frame)}");
        });
    }

    [Fact]
    public void A_failed_lookup_waits_before_trying_again()
    {
        _mouse.Link = FakeLink.Silent;
        Mouse(_receiver.Pair(2));
        Start();

        _receiver.Long.Enqueue(ProfileEvent);
        _receiver.Long.Enqueue(Dpi1200);
        _receiver.Long.Enqueue(Slot2Dpi1600);
        Next();
        Assert.Equal(1, LookupsOf(1));

        _mouse.Link = FakeLink.Online;
        _receiver.Long.Enqueue(Dpi1600);
        _receiver.Long.Enqueue(Slot2Dpi1600);
        Next();
        Assert.Equal(1, LookupsOf(1));

        _time.Advance(LogitechDpiWatcher.RetryAfterFailure);
        _receiver.Long.Enqueue(Dpi800);

        var change = Next();
        Assert.Equal(("PRO X2 SUPERSTRIKE", 800), (change.DeviceName, change.DpiX));
    }

    [Theory]
    [InlineData((ushort)0x40BD, "PRO X2 SUPERSTRIKE")]
    [InlineData((ushort)0x4099, "Logitech mouse")]
    public void Without_a_name_feature_the_model_table_names_the_mouse(ushort wpid, string name)
    {
        _mouse.Features.Remove(HidppFeature.DeviceName);
        _mouse.Wpid = wpid;
        Start();

        _receiver.Long.Enqueue(Dpi1200);

        Assert.Equal(name, Next().DeviceName);
    }

    [Fact]
    public void A_mouse_on_its_cable_is_watched_at_index_0xFF()
    {
        var backend = new FakeHidBackend();
        var wired = Receiver(backend, productId: 0xC0A8, wired: true);
        Mouse(wired.Pair(0xFF));
        Start(backend);

        wired.Long.Enqueue(Long("11 FF 09 00 00 06 40 06 40 02"));

        var change = Next();
        Assert.Equal(("PRO X2 SUPERSTRIKE", 1600), (change.DeviceName, change.DpiX));
        Assert.EndsWith("#FF", change.DeviceKey, StringComparison.Ordinal);
    }

    [Fact]
    public void Collections_are_opened_shared_for_reading_and_writing()
    {
        var watcher = Start();

        Assert.Equal(1, watcher.ListenerCount);
        Assert.Equal([HidAccess.ReadWrite], _receiver.Short.Opens);
        Assert.Equal([HidAccess.ReadWrite], _receiver.Long.Opens);
    }

    [Fact]
    public void Disposing_stops_reading()
    {
        var watcher = Start();

        watcher.Dispose();
        _receiver.Long.Enqueue(Dpi1200);
        Thread.Sleep(50);

        Assert.Equal(0, watcher.ListenerCount);
        Assert.Equal(1, _receiver.Long.Pending);
        Assert.Empty(_seen);
    }

    [Fact]
    public void Disposing_lets_go_of_the_device_change_source_it_owns()
    {
        var watcher = Start();
        Assert.True(_changes.HasHandlers);

        watcher.Dispose();

        Assert.False(_changes.HasHandlers);
        Assert.True(_changes.Disposed);
    }

    [Fact]
    public void A_receiver_that_goes_away_is_dropped_and_opened_again_once_back()
    {
        var watcher = Start();

        _receiver.Long.ReadError = new HidIoException("ReadFile", 1167);
        WaitUntil(() => watcher.ListenerCount == 0);
        _receiver.Long.ReadError = null;
        _changes.Raise();
        _time.Advance(LogitechDpiWatcher.ChangeDebounce);

        Assert.Equal(1, watcher.ListenerCount);
        Assert.Equal(2, _receiver.Long.Opens.Count);
        _receiver.Long.Enqueue(Dpi1200);
        Assert.Equal(1200, Next().DpiX);
    }

    [Fact]
    public void A_receiver_no_longer_listed_is_stopped_at_the_next_look()
    {
        var watcher = Start();

        _backend.Devices.Remove(_receiver.Short);
        _backend.Devices.Remove(_receiver.Long);
        _time.Advance(LogitechDpiWatcher.RescanInterval);
        _receiver.Long.Enqueue(Dpi1200);

        Assert.Equal(0, watcher.ListenerCount);
        AssertNoMoreChanges();
    }

    [Fact]
    public void A_receiver_plugged_in_later_is_found_after_a_device_change()
    {
        var backend = new FakeHidBackend();
        var watcher = Start(backend);
        Assert.Equal(0, watcher.ListenerCount);

        var receiver = Receiver(backend);
        Mouse(receiver.Pair(1));
        _changes.Raise();
        _time.Advance(LogitechDpiWatcher.ChangeDebounce);

        Assert.Equal(1, watcher.ListenerCount);
        receiver.Long.Enqueue(Dpi1600);
        Assert.Equal(1600, Next().DpiX);
    }

    [Fact]
    public void A_burst_of_device_changes_is_looked_at_once_after_the_last()
    {
        var backend = new FakeHidBackend();
        var watcher = Start(backend);
        Receiver(backend);
        var halfDebounce = LogitechDpiWatcher.ChangeDebounce / 2;

        foreach (var _ in Enumerable.Range(0, 3))
        {
            _changes.Raise();
            _time.Advance(halfDebounce);
        }
        Assert.Equal(0, watcher.ListenerCount);

        _time.Advance(LogitechDpiWatcher.ChangeDebounce - halfDebounce);

        Assert.Equal(1, watcher.ListenerCount);
    }

    [Fact]
    public void Receivers_are_also_looked_for_on_a_timer()
    {
        var backend = new FakeHidBackend();
        var watcher = Start(backend);

        Receiver(backend);
        _time.Advance(LogitechDpiWatcher.RescanInterval);

        Assert.Equal(1, watcher.ListenerCount);
    }

    [Fact]
    public void A_receiver_that_cannot_be_opened_is_logged_once_and_tried_again()
    {
        var lines = new List<string>();
        void OnLine(string line)
        {
            lock (lines) lines.Add(line);
        }
        Log.LineWritten += OnLine;
        try
        {
            _receiver.Short.OpenError = new HidIoException("Cannot open", HidIoException.AccessDenied);
            var watcher = Start();
            _time.Advance(LogitechDpiWatcher.RescanInterval);
            _time.Advance(LogitechDpiWatcher.RescanInterval);

            Assert.Equal(0, watcher.ListenerCount);
            string[] seen;
            lock (lines) seen = [.. lines];
            Assert.Single(seen, l => l.Contains("DPI watcher cannot open", StringComparison.Ordinal)
                && l.Contains(_receiver.Short.Info.Label, StringComparison.Ordinal));

            _receiver.Short.OpenError = null;
            _time.Advance(LogitechDpiWatcher.RescanInterval);
            Assert.Equal(1, watcher.ListenerCount);
        }
        finally
        {
            Log.LineWritten -= OnLine;
        }
    }

    [Fact]
    public void A_failing_handler_does_not_stop_the_watcher()
    {
        var watcher = Start();
        watcher.Changed += (_, _) => throw new InvalidOperationException("handler bug");

        _receiver.Long.Enqueue(Dpi1200);
        _receiver.Long.Enqueue(Dpi1600);

        Assert.Equal([1200, 1600], new[] { Next(), Next() }.Select(c => c.DpiX));
        Assert.Equal(1, watcher.ListenerCount);
    }

    private sealed class FakeChanges : IDeviceChangeSource
    {
        public event EventHandler? Changed;

        public bool Disposed { get; private set; }

        public bool HasHandlers => Changed is not null;

        public void Raise() => Changed?.Invoke(this, EventArgs.Empty);

        public void Dispose() => Disposed = true;
    }
}
