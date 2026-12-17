using BatteryInfo.Core.Diagnostics;
using BatteryInfo.Core.Hid;
using BatteryInfo.Core.Monitoring;
using BatteryInfo.Core.Safety;

namespace BatteryInfo.Core.Vendors.Logitech;

/// <summary>A Logitech mouse switched its DPI, usually with its DPI button.</summary>
/// <param name="DeviceName">The mouse's own name (DEVICE_NAME), else its model's name, else "Logitech mouse".</param>
/// <param name="DpiX">The new horizontal DPI.</param>
/// <param name="DpiY">The new vertical DPI; the same as <paramref name="DpiX"/> unless the mouse sets the axes apart.</param>
/// <param name="DeviceKey">The receiver (or wired mouse) and device index it came from, which tells two mice apart.</param>
public sealed record DpiChange(string DeviceName, int DpiX, int DpiY, string DeviceKey);

/// <summary>Raises <see cref="Changed"/> each time a Logitech mouse switches its DPI (docs/protocols/logitech.md §12).
/// The mouse announces it by itself with an EXTENDED_ADJUSTABLE_DPI (0x2202) event, so this only listens: it keeps
/// both HID++ collections of every receiver and wired mouse open (shared, never exclusive) and reads them on a thread
/// per receiver. The first event from a device looks up which feature index 0x2202 sits at and the device's name, with
/// the same allow-listed reads the battery provider uses (IRoot getFeature, FEATURE_SET getFeatureId, DEVICE_NAME);
/// nothing is ever sent to the DPI feature or to ONBOARD_PROFILES, and the allow-list does not allow it. The lookup is
/// forgotten when the receiver reports the device connecting or dropping (0x41) or the device reports a reconnect
/// (0x1D4B), since its firmware and feature indexes may have changed. A mouse waking from sleep also announces the DPI
/// it already has; that one event is not raised (<see cref="WakeAnnouncementWindow"/>).
/// <para>Receivers are looked for at <see cref="Start"/>, shortly after devices change, and every
/// <see cref="RescanInterval"/>. Device problems are logged, never thrown. Events are raised on the listening
/// threads.</para></summary>
public sealed class LogitechDpiWatcher : IDisposable
{
    /// <summary>The HID++ software id of the tray app's watcher. It runs in one process with the battery provider
    /// (0x0C), and every handle sees every reply, so the two must differ; 0x0E is used by none of the tools known to
    /// share the receiver (§3).</summary>
    public const byte AppSoftwareId = 0x0E;

    /// <summary>The software id of <c>batteryinfo watch</c>'s watcher. Every watcher sees the same DPI event and starts
    /// its lookup at the same moment, so a watch run beside the tray app with the app's id would take the app's replies
    /// as its own (and leave its own queued for the app), and both lookups would fail every time. 0x09 is used by none
    /// of the tools known to share the receiver (§3).</summary>
    public const byte CliSoftwareId = 0x09;

    /// <summary>How often receivers are looked for even when Windows reports no device change.</summary>
    public static readonly TimeSpan RescanInterval = TimeSpan.FromSeconds(60);

    /// <summary>Device changes come in bursts (several HID collections per receiver); one look follows the last.</summary>
    public static readonly TimeSpan ChangeDebounce = TimeSpan.FromSeconds(1);

    /// <summary>After a failed lookup, the device's events are ignored this long instead of each starting another.</summary>
    public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(30);

    /// <summary>A mouse waking from sleep announces the DPI it already has, about 100 ms after it reconnects (§12). The
    /// first DPI event this soon after a wake is shown only if its DPI differs from the one last seen.</summary>
    public static readonly TimeSpan WakeAnnouncementWindow = TimeSpan.FromSeconds(3);

    private const string GenericName = "Logitech mouse";
    private const byte FeatureSetIndex = 0x01;
    private const int MaxNameLength = 64;
    private const int MaxBusyRetries = 3;
    private const int MaxSlots = 6;

    // Each read of the long collection waits this long, so a stop is seen within it while idle costs little.
    private static readonly TimeSpan DefaultListenSlice = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan StopWait = TimeSpan.FromSeconds(1);

    private readonly IHidBackend _hid;
    private readonly IDeviceChangeSource? _changes;
    private readonly TimeProvider _time;
    private readonly HidppTimings _timings;
    private readonly TimeSpan _listenSlice;
    private readonly byte _softwareId;
    private readonly LogitechCommandPolicy _policy = new();
    private readonly object _gate = new();
    private readonly Dictionary<string, Listener> _listeners = [];
    private readonly HashSet<string> _openFailed = [];
    private ITimer? _rescanTimer;
    private ITimer? _debounceTimer;
    private bool _started;
    private bool _disposed;

    /// <param name="hid">The HID backend; Windows' by default.</param>
    /// <param name="changes">Device arrivals and removals, to look for receivers soon after; owned (and disposed) by
    /// this watcher.</param>
    /// <param name="time">The clock behind the rescan timer and the retry delay; the system's by default.</param>
    /// <param name="softwareId">The software id of its requests (1-15, not the battery provider's): one per process
    /// that watches, <see cref="AppSoftwareId"/> or <see cref="CliSoftwareId"/>.</param>
    public LogitechDpiWatcher(IHidBackend? hid = null, IDeviceChangeSource? changes = null, TimeProvider? time = null,
        byte softwareId = AppSoftwareId)
        : this(hid ?? new WindowsHidBackend(), changes, time, HidppTimings.Default, DefaultListenSlice, softwareId)
    {
    }

    internal LogitechDpiWatcher(IHidBackend hid, IDeviceChangeSource? changes, TimeProvider? time, HidppTimings timings,
        TimeSpan listenSlice, byte softwareId = AppSoftwareId)
    {
        // 0 marks unsolicited reports, and the id is the low nibble of the address byte.
        ArgumentOutOfRangeException.ThrowIfZero(softwareId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(softwareId, (byte)0x0F);
        ArgumentOutOfRangeException.ThrowIfEqual(softwareId, LogitechBatteryProvider.SoftwareId);
        _softwareId = softwareId;
        _hid = hid;
        _changes = changes;
        _time = time ?? TimeProvider.System;
        _timings = timings;
        _listenSlice = listenSlice;
    }

    public event EventHandler<DpiChange>? Changed;

    /// <summary>Receivers and wired mice being listened to now.</summary>
    internal int ListenerCount
    {
        get
        {
            lock (_gate) return _listeners.Count;
        }
    }

    /// <summary>Looks for receivers now (on the calling thread) and starts listening. Later calls, and calls after
    /// Dispose, do nothing.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _started) return;
            _started = true;
            _rescanTimer = _time.CreateTimer(_ => Rescan(), null, RescanInterval, RescanInterval);
            _debounceTimer = _time.CreateTimer(_ => Rescan(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            if (_changes is not null) _changes.Changed += OnDevicesChanged;
        }
        Rescan();
    }

    /// <summary>Stops every listener and waits briefly for each to close its handles. No event is raised once this
    /// returns.</summary>
    public void Dispose()
    {
        List<Listener> listeners;
        ITimer? rescanTimer, debounceTimer;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            listeners = [.. _listeners.Values];
            _listeners.Clear();
            (rescanTimer, debounceTimer) = (_rescanTimer, _debounceTimer);
        }
        if (_changes is not null)
        {
            _changes.Changed -= OnDevicesChanged;
            _changes.Dispose();
        }
        rescanTimer?.Dispose();
        debounceTimer?.Dispose();
        foreach (var listener in listeners) listener.Stop();
        foreach (var listener in listeners) listener.Join(StopWait);
    }

    private void OnDevicesChanged(object? sender, EventArgs e)
    {
        lock (_gate)
        {
            if (!_disposed) _debounceTimer?.Change(ChangeDebounce, Timeout.InfiniteTimeSpan);
        }
    }

    // Opens a listener for each receiver not listened to yet, and stops those whose receiver is gone. A receiver that
    // cannot be opened is tried again at every look, but logged only the first time.
    private void Rescan()
    {
        try
        {
            lock (_gate)
            {
                if (_disposed) return;
                var channels = HidppChannel.Pair(_hid.Enumerate(LogitechModels.IsHidppProduct));
                var present = channels.Select(c => c.Key).ToHashSet();
                foreach (var (key, listener) in _listeners.Where(l => !present.Contains(l.Key)).ToList())
                {
                    _listeners.Remove(key);
                    listener.Stop();
                    Log.Info($"Logitech DPI watcher: {listener.Label} is gone");
                }
                _openFailed.IntersectWith(present);
                foreach (var collections in channels.Where(c => !_listeners.ContainsKey(c.Key))) Listen(collections);
            }
        }
        catch (Exception e)
        {
            Log.Error("Logitech DPI watcher: looking for receivers failed", e);
        }
    }

    private void Listen(HidppCollections collections)
    {
        HidppChannel channel;
        try
        {
            channel = Open(collections);
        }
        catch (HidIoException e)
        {
            if (!e.DeviceGone && _openFailed.Add(collections.Key))
                Log.Warn($"Logitech DPI watcher cannot open {collections.Short.Label}, so its DPI changes are not shown: {e.Message}");
            return;
        }
        _openFailed.Remove(collections.Key);
        _policy.ForgetChannel(collections.Key);
        var listener = new Listener(this, collections, channel);
        _listeners[collections.Key] = listener;
        Log.Info($"Logitech DPI watcher: listening on {collections.Short.Label}");
        listener.Start();
    }

    private HidppChannel Open(HidppCollections collections)
    {
        var shortLink = new GuardedHidConnection(_hid.Open(collections.Short, HidAccess.ReadWrite), _policy);
        try
        {
            var longLink = new GuardedHidConnection(_hid.Open(collections.Long, HidAccess.ReadWrite), _policy);
            return new HidppChannel(shortLink, longLink, _timings.Slice);
        }
        catch
        {
            shortLink.Dispose();
            throw;
        }
    }

    // A listener that stopped by itself (its receiver went away or failed) is dropped, so the next look opens it again
    // if it is still there.
    private void Ended(Listener listener)
    {
        lock (_gate)
        {
            if (_listeners.TryGetValue(listener.Key, out var current) && current == listener) _listeners.Remove(listener.Key);
        }
    }

    private void Raise(Listener listener, DpiChange change)
    {
        if (listener.Stopping) return;
        Log.Info($"Logitech DPI watcher: {change.DeviceName} ({change.DeviceKey}) switched to {change.DpiX} x {change.DpiY} DPI");
        try
        {
            Changed?.Invoke(this, change);
        }
        catch (Exception e)
        {
            Log.Error("Logitech DPI watcher: a DPI change handler failed", e);
        }
    }

    /// <summary>Listens to one receiver (or wired mouse) on a thread of its own, which also makes every request, so
    /// the HID++ channel is only ever used from that thread.</summary>
    private sealed class Listener
    {
        private readonly LogitechDpiWatcher _owner;
        private readonly HidppCollections _collections;
        private readonly HidppChannel _channel;
        private readonly Thread _thread;
        private readonly bool _wired;
        private readonly Dictionary<byte, Device> _devices = [];
        private readonly Dictionary<byte, HidppDpi> _lastDpi = [];
        private readonly Dictionary<byte, DateTimeOffset> _wokeAt = [];
        private readonly HashSet<byte> _asleep = [];
        private readonly Queue<byte[]> _pending = new();
        private bool _handling;
        private volatile bool _stopping;

        public Listener(LogitechDpiWatcher owner, HidppCollections collections, HidppChannel channel)
        {
            _owner = owner;
            _collections = collections;
            _channel = channel;
            _wired = LogitechModels.IsWired(collections.Short.ProductId);
            _channel.Unsolicited += OnReport;
            _thread = new Thread(Run) { IsBackground = true, Name = "Logitech DPI watcher" };
        }

        public string Key => _collections.Key;

        public string Label => _collections.Short.Label;

        public bool Stopping => _stopping;

        public void Start() => _thread.Start();

        public void Stop() => _stopping = true;

        public void Join(TimeSpan timeout)
        {
            if (!_thread.Join(timeout))
                Log.Warn($"Logitech DPI watcher: {Label} is still busy; it closes its handles when its request ends");
        }

        private void Run()
        {
            try
            {
                while (!_stopping) _channel.Listen(_owner._listenSlice, _owner._listenSlice);
            }
            catch (HidIoException e) when (e.DeviceGone)
            {
                Log.Info($"Logitech DPI watcher: {Label} went away: {e.Message}");
            }
            catch (Exception e)
            {
                Log.Error($"Logitech DPI watcher: listening on {Label} failed", e);
            }
            finally
            {
                _channel.Dispose();
                _owner.Ended(this);
            }
        }

        // Runs on this thread, from Listen or from a request made while handling an earlier report (Send raises the
        // reports it skips). Those wait in the queue until the report being handled is done, so a lookup never starts
        // inside another and the events stay in order.
        private void OnReport(byte[] report)
        {
            _pending.Enqueue(report);
            if (_handling) return;
            _handling = true;
            try
            {
                while (!_stopping && _pending.TryDequeue(out var next)) Handle(next);
            }
            finally
            {
                _handling = false;
            }
        }

        private void Handle(byte[] report)
        {
            if (HidppProtocol.TryParseConnectionNotification(report, out var index, out var linkEstablished))
            {
                if (linkEstablished) Woke(index);
                else _asleep.Add(index);
                Forget(index, linkEstablished ? "connected" : "lost its link");
                return;
            }
            if (!HidppProtocol.TryParseFeatureEvent(report, out index, out _, out _) || !IsDeviceIndex(index)) return;
            if (_asleep.Contains(index)) Woke(index);

            _devices.TryGetValue(index, out var device);
            if (device?.WirelessIndex is { } wirelessIndex && HidppProtocol.IsReconnectEvent(report, wirelessIndex))
            {
                Woke(index);
                Forget(index, "reconnected");
                return;
            }
            if (device?.DpiIndex is null)
            {
                if (device?.RetryAt is { } retryAt && _owner._time.GetUtcNow() < retryAt) return;
                device = Resolve(index);
                // The event that started the lookup may itself be the reconnect (the mouse woke before any other).
                if (device.WirelessIndex is { } resolvedIndex && HidppProtocol.IsReconnectEvent(report, resolvedIndex))
                {
                    Woke(index);
                    return;
                }
            }
            if (device.DpiIndex is not { } dpiIndex || !HidppProtocol.TryParseDpiEvent(report, dpiIndex, out var dpi)) return;
            if (IsWakeAnnouncement(index, dpi))
            {
                Log.Info($"Logitech DPI watcher: device {index} woke at {dpi.DpiX} x {dpi.DpiY} DPI, which is not shown");
                return;
            }
            _owner.Raise(this, new DpiChange(device.Name, dpi.DpiX, dpi.DpiY, $"{Key}#{index:X2}"));
        }

        // The device woke (or its link came back): its next DPI event may only announce the DPI it already has. The
        // first event after a lost link counts too, in case the link-up notification was missed.
        private void Woke(byte index)
        {
            _asleep.Remove(index);
            _wokeAt[index] = _owner._time.GetUtcNow();
        }

        // The first DPI event soon after a wake, at the DPI last seen (or any DPI when none was seen yet), is the
        // device announcing its setting rather than a press. Every DPI event becomes the one last seen.
        private bool IsWakeAnnouncement(byte index, HidppDpi dpi)
        {
            var soonAfterWake = _wokeAt.Remove(index, out var wokeAt)
                && _owner._time.GetUtcNow() - wokeAt < WakeAnnouncementWindow;
            var known = _lastDpi.TryGetValue(index, out var last);
            _lastDpi[index] = dpi;
            return soonAfterWake && (!known || last == dpi);
        }

        // Receiver slots 1-6, or 0xFF for a mouse on its own cable: the indexes the allow-list lets requests go to.
        private bool IsDeviceIndex(byte index) => _wired ? index == HidppProtocol.ReceiverIndex : index is >= 1 and <= MaxSlots;

        private void Forget(byte index, string why)
        {
            _owner._policy.ForgetDevice(Key, index);
            if (_devices.Remove(index)) Log.Info($"Logitech DPI watcher: device {index} {why}; its DPI feature is looked up again");
        }

        // Where 0x2202 is (confirmed with FEATURE_SET, since a getFeature reply does not name its feature), where 0x1D4B
        // is (for reconnects), and the name. Any failure is remembered with a time to try again after.
        private Device Resolve(byte index)
        {
            _owner._policy.ForgetDevice(Key, index);
            try
            {
                var dpiIndex = FeatureIndex(index, HidppFeature.ExtendedAdjustableDpi);
                if (dpiIndex == 0)
                {
                    Log.Info($"Logitech DPI watcher: device {index} has no EXTENDED_ADJUSTABLE_DPI (0x2202); its DPI changes are not shown");
                    return _devices[index] = new Device(0, null, GenericName);
                }
                if (FeatureIndex(index, HidppFeature.FeatureSet) != FeatureSetIndex)
                    throw new LookupFailure($"FEATURE_SET is not at index 0x{FeatureSetIndex:X2}");
                _owner._policy.RegisterFeature(_collections.Short, index, FeatureSetIndex, HidppFeature.FeatureSet);
                Confirm(index, FeatureSetIndex, HidppFeature.FeatureSet);
                Confirm(index, dpiIndex, HidppFeature.ExtendedAdjustableDpi);
                var wirelessIndex = FeatureIndex(index, HidppFeature.WirelessDeviceStatus);
                var name = ReadName(index) ?? ModelName(index) ?? GenericName;
                Log.Info($"Logitech DPI watcher: device {index} ({name}) has 0x2202 at 0x{dpiIndex:X2}");
                return _devices[index] = new Device(dpiIndex, wirelessIndex == 0 ? null : wirelessIndex, name);
            }
            catch (Exception e) when (e is LookupFailure or UnsafeCommandException || e is HidIoException { DeviceGone: false })
            {
                _owner._policy.ForgetDevice(Key, index);
                Log.Warn($"Logitech DPI watcher: cannot look up device {index}'s DPI feature ({e.Message}); trying again in "
                    + $"{RetryAfterFailure.TotalSeconds:0} s");
                return _devices[index] = new Device(null, null, GenericName, _owner._time.GetUtcNow() + RetryAfterFailure);
            }
        }

        // IRoot getFeature: the index of the feature, 0 when the device does not have it.
        private byte FeatureIndex(byte index, ushort featureId)
        {
            var featureIndex = Optional(HidppProtocol.GetFeature(index, featureId, _owner._softwareId)) is { } reply
                ? HidppProtocol.ParseFeatureInfo(reply).Index
                : (byte)0;
            if (featureIndex >= 0x80) throw new LookupFailure($"feature 0x{featureId:X4} reported at invalid index 0x{featureIndex:X2}");
            return featureIndex;
        }

        // FEATURE_SET getFeatureId(index) must name the feature getFeature gave that index.
        private void Confirm(byte index, byte featureIndex, ushort featureId)
        {
            var reply = Optional(HidppProtocol.GetFeatureId(index, FeatureSetIndex, featureIndex, _owner._softwareId));
            if (reply is null || HidppProtocol.ParseFeatureId(reply) != featureId)
                throw new LookupFailure($"getFeatureId(0x{featureIndex:X2}) does not confirm feature 0x{featureId:X4}");
        }

        // DEVICE_NAME, registered with the policy only once FEATURE_SET confirmed its index. A device error leaves the
        // name to the model table.
        private string? ReadName(byte index)
        {
            var nameIndex = FeatureIndex(index, HidppFeature.DeviceName);
            if (nameIndex == 0) return null;
            Confirm(index, nameIndex, HidppFeature.DeviceName);
            _owner._policy.RegisterFeature(_collections.Short, index, nameIndex, HidppFeature.DeviceName);
            if (Optional(Request(index, nameIndex, 0)) is not { } lengthReply) return null;
            var length = Math.Min(HidppProtocol.ParseNameLength(lengthReply), MaxNameLength);
            var bytes = new List<byte>(length);
            while (bytes.Count < length)
            {
                if (Optional(Request(index, nameIndex, 1, (byte)bytes.Count)) is not { } chunkReply) return null;
                var chunk = HidppProtocol.NameChunk(chunkReply, length - bytes.Count);
                if (chunk.IsEmpty) break;
                bytes.AddRange(chunk);
            }
            var name = HidppProtocol.DecodeName(bytes.ToArray());
            return name.Length > 0 ? name : null;
        }

        // The model table, by the wireless product id the receiver lists for the slot (B5/2n), or by the wired mouse's
        // own product id.
        private string? ModelName(byte index)
        {
            if (_wired) return LogitechModels.Find(null, _collections.Short.ProductId)?.Name;
            var pairing = _channel.Send(HidppProtocol.ReadReceiverInfo((byte)(0x20 + index - 1)), _owner._timings.Register);
            return pairing.Kind == HidppMatchKind.Reply
                ? LogitechModels.Find(HidppProtocol.ParsePairingInfo(pairing.Report).Wpid, null)?.Name
                : null;
        }

        // A HID++ 2.0 call: the reply, or null for an error the device itself answered with. No reply, a receiver
        // error or BUSY too often fails the lookup. A stop ends the lookup before the next request.
        private byte[]? Optional(byte[] request)
        {
            for (var attempt = 0; ; attempt++)
            {
                if (_stopping) throw new LookupFailure("stopping");
                var result = _channel.Send(request, _owner._timings.Feature);
                switch (result.Kind)
                {
                    case HidppMatchKind.Reply:
                        return result.Report;
                    case HidppMatchKind.None:
                        throw new LookupFailure("no reply");
                    case HidppMatchKind.Hidpp10Error:
                        throw new LookupFailure($"receiver error 0x{result.ErrorCode:X2}");
                    case HidppMatchKind.Hidpp20Error when result.ErrorCode == HidppProtocol.ErrorBusy && attempt < MaxBusyRetries:
                        Thread.Sleep(_owner._timings.BusyRetryDelay);
                        continue;
                    case HidppMatchKind.Hidpp20Error when result.ErrorCode == HidppProtocol.ErrorBusy:
                        throw new LookupFailure("busy");
                    default:
                        return null;
                }
            }
        }

        private byte[] Request(byte index, byte featureIndex, int function, byte p0 = 0) =>
            HidppProtocol.FeatureRequest(index, featureIndex, function, _owner._softwareId, p0);
    }

    /// <param name="DpiIndex">Where 0x2202 is; 0 when the device has none, null until a lookup succeeds.</param>
    /// <param name="WirelessIndex">Where 0x1D4B is, whose reconnect event drops the lookup.</param>
    /// <param name="RetryAt">After a failed lookup: when the next event may start another.</param>
    private sealed record Device(byte? DpiIndex, byte? WirelessIndex, string Name, DateTimeOffset? RetryAt = null);

    private sealed class LookupFailure(string message) : Exception(message);
}
