using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BatteryInfo.App.Demo;
using BatteryInfo.App.Flyout;
using BatteryInfo.App.Interop;
using BatteryInfo.App.Notifications;
using BatteryInfo.App.Services;
using BatteryInfo.App.Tray;
using BatteryInfo.App.ViewModels;
using BatteryInfo.Core;
using BatteryInfo.Core.Bluetooth;
using BatteryInfo.Core.Diagnostics;
using BatteryInfo.Core.History;
using BatteryInfo.Core.Input;
using BatteryInfo.Core.Monitoring;
using BatteryInfo.Core.Notifications;
using BatteryInfo.Core.Presentation;
using BatteryInfo.Core.Settings;
using BatteryInfo.Core.Updates;
using BatteryInfo.Core.Vendors.Logitech;
using Microsoft.Win32;

namespace BatteryInfo.App;

/// <summary>Composition root: one tray process that polls the providers, keeps history and shows the flyout.</summary>
public partial class App : Application, IFlyoutServices
{
    private const string InstanceName = "BatteryInfo";
    private static readonly TimeSpan RefreshOnOpenAfter = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan HistoryKeep = TimeSpan.FromDays(90);
    private static readonly TimeSpan ResumeRefreshDelay = TimeSpan.FromSeconds(5);
    private static readonly bool DpiAwarenessSet;

    private readonly TimeProvider _time = TimeProvider.System;
    private StartupOptions _options = new(false, false, false);
    private SingleInstance? _instance;
    private SettingsStore? _settingsStore;
    private AppSettings _settings = new();
    private HistoryStore? _history;
    private BatteryMonitor? _monitor;
    private TrayIconHost? _tray;
    private FlyoutViewModel? _flyoutViewModel;
    private FlyoutWindow? _flyout;
    private LowBatteryNotifier? _notifier;
    private PopupNotifications? _popups;
    private CapsLockWatcher? _capsLock;
    private BluetoothMicrophoneWatcher? _bluetoothMic;
    private LogitechDpiWatcher? _dpi;
    private Updater? _updater;
    private StartWithWindowsSwitch? _startWithWindows;
    private IReadOnlyList<DeviceState> _shown = [];

    // Before WPF or WinForms create any window, so both lay out per monitor. This constructor must not mention
    // other WPF types: compiling it would load WPF, which fixes the DPI awareness first.
    static App() => DpiAwarenessSet = NativeMethods.EnablePerMonitorDpiAwareness();

    protected override void OnStartup(StartupEventArgs e)
    {
        // Hardware-rendered WPF content stays blank on indirect (virtual) displays, such as the streaming display
        // this PC uses as its primary screen. The flyout is small, so software rendering costs nothing noticeable.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        base.OnStartup(e);
        _options = StartupOptions.Parse(e.Args);
        if (_options.Theme is { } theme) ThemeMode = theme == "light" ? ThemeMode.Light : ThemeMode.Dark;
        var instanceName = _options.Demo ? InstanceName + ".Demo" : InstanceName;
        _instance = SingleInstance.TryAcquire(instanceName);
        if (_instance is null)
        {
            if (!_options.Tray) SingleInstance.RequestShow(instanceName);
            Shutdown();
            return;
        }

        var root = DataRoot(_options.Demo);
        var logs = Path.Combine(root, "logs");
        Log.Configure(logs, traceFrames: false);
        try
        {
            Start(root, logs, e.Args);
        }
        catch (Exception ex)
        {
            // Without this the dispatcher handler would swallow it and leave an invisible process holding the mutex.
            Log.Error("Start-up failed", ex);
            Shutdown(1);
        }
    }

    private void Start(string root, string logs, string[] args)
    {
        _settingsStore = new SettingsStore(Path.Combine(root, "settings.json"));
        _settings = _settingsStore.Load();
        if (_settings.TraceFrames) Log.Configure(logs, traceFrames: true);
        Log.Info($"BatteryInfo starting (args: {string.Join(' ', args)}; per-monitor DPI set: {DpiAwarenessSet})");
        HookUnhandledExceptions();

        var historyDirectory = Path.Combine(root, "history");
        if (_options.Demo) DemoHistory.Reset(historyDirectory);
        _history = new HistoryStore(historyDirectory, _time);
        if (_options.Demo)
        {
            var started = _time.GetTimestamp();
            DemoHistory.Write(_history, _time.GetLocalNow());
            Log.Info($"Wrote demo history in {_time.GetElapsedTime(started).TotalMilliseconds:0} ms");
        }
        _history.Prune(HistoryKeep);
        var store = new DeviceStore(_time);
        foreach (var reading in _history.LastKnownReadings()) store.Seed(reading);

        IReadOnlyList<IBatteryProvider> providers = _options.Demo ? [new DemoBatteryProvider(_time)] : ProviderFactory.CreateAll();
        IDeviceChangeSource? changes = _options.Demo ? null : new CmDeviceChangeWatcher();
        _monitor = new BatteryMonitor(providers, store, changes, _time,
            TimeSpan.FromSeconds(_settings.PollIntervalSeconds), ProviderTimeout);
        _monitor.SnapshotChanged += OnSnapshotChanged;

        // The demo shares the Run value with the installed app, so its switch must never touch it.
        var startWithWindows = new StartWithWindowsSwitch(sandboxed: _options.Demo, AutoStart.IsEnabled, AutoStart.SetEnabled);
        _startWithWindows = startWithWindows;
        _flyoutViewModel = new FlyoutViewModel(this, _settings);
        _tray = new TrayIconHost(Dispatcher);
        _tray.LeftClicked += (_, _) => ToggleFlyout();
        _tray.RefreshClicked += (_, _) => _ = _monitor.RefreshAsync();
        _tray.ExitClicked += (_, _) => Shutdown();
        _tray.IsStartWithWindows = () => startWithWindows.IsOn;
        _tray.StartWithWindowsClicked += (_, _) =>
        {
            startWithWindows.Toggle();
            _flyoutViewModel?.ReloadStartWithWindows();
        };
        // The demo never plays a sound: it is run by hand and from agent shells, which must stay muted.
        _popups = new PopupNotifications(Dispatcher, _time, playSound: !_options.Demo);
        _popups.AlertClicked += (_, message) => ShowFlyoutFor(message);
        var popups = _popups;
        // The demo keeps no alerts across runs: its mouse is always low, and a kept alert would hide the card the
        // demo is meant to show.
        var alertStore = _options.Demo ? null : new LowBatteryAlertStore(Path.Combine(root, "low-battery-alerts.json"));
        _notifier = new LowBatteryNotifier((title, text) => popups.ShowAlert(new AlertMessage(title, text)), alertStore)
        {
            Threshold = _settings.LowBatteryThreshold,
            Enabled = _settings.NotificationsEnabled,
        };
        WarnIfRedirected();
        StartUpdater();
        StartCapsLockWatcher();
        UpdateBluetoothMicWatcher();
        StartDpiWatcher();
        _instance?.ListenForShowRequests(() => Dispatcher.BeginInvoke(ShowFlyout));
        // publish.ps1 asks before it replaces this copy: shutting down here lets OnExit remove the tray icon.
        _instance?.ListenForExitRequests(() =>
        {
            Log.Info("Exit requested by another process");
            Dispatcher.BeginInvoke(() => Shutdown());
        });

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        ApplySnapshot(store.Snapshot());
        _ = _monitor.Start();
        if (_options.ShowFlyout) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, ShowFlyout);
    }

    // A copy installed or started from inside another app's container works, but Windows cannot see it. The demo is
    // only ever started by hand, so it says nothing.
    private void WarnIfRedirected()
    {
        if (_options.Demo || RedirectedInstall.Current() is not { } package) return;
        Log.Warn($"Running inside the {package} package's container: Windows cannot see this copy");
        _popups?.ShowAlert(new AlertMessage(RedirectedInstall.Title, RedirectedInstall.Message(package)));
    }

    // Also in the demo: it reads only the keyboard's Caps Lock state and touches no device.
    private void StartCapsLockWatcher()
    {
        var watcher = new CapsLockWatcher(_time);
        _capsLock = watcher;
        watcher.Changed += (_, isOn) => Dispatcher.BeginInvoke(() => ShowCapsLock(isOn));
        watcher.Start();
    }

    private void ShowCapsLock(bool isOn)
    {
        if (!_settings.CapsLockNotifications) return;
        _popups?.ShowStatus(new StatusMessage(StatusIcon.Keyboard, StatusPopupText.CapsLockTitle(isOn)));
    }

    private void UpdateBluetoothMicWatcher()
    {
        if (_options.Demo || !_settings.BluetoothMicNotifications)
        {
            _bluetoothMic?.Dispose();
            _bluetoothMic = null;
            return;
        }
        if (_bluetoothMic is not null) return;

        var watcher = new BluetoothMicrophoneWatcher(_time);
        _bluetoothMic = watcher;
        watcher.Changed += (_, mic) => Dispatcher.BeginInvoke(() =>
        {
            // A toggle or shutdown may have retired this watcher while the dispatcher was busy.
            if (_bluetoothMic != watcher) return;
            _popups?.ShowStatus(new StatusMessage(StatusIcon.Microphone,
                StatusPopupText.MicrophoneTitle(mic.InUse), mic.DeviceName));
        });
        watcher.Start();
    }

    // Not in the demo, which touches no device, and only while its switch is on, so turning it off also closes the
    // receivers' handles and stops the lookups. Looking for receivers enumerates every HID collection, so it runs off
    // the UI thread; the watcher only listens to the mouse and sends nothing but feature lookups.
    private void StartDpiWatcher()
    {
        if (_options.Demo || !_settings.DpiNotifications || _dpi is not null) return;
        var watcher = new LogitechDpiWatcher(changes: new CmDeviceChangeWatcher(), time: _time);
        _dpi = watcher;
        watcher.Changed += (_, change) => Dispatcher.BeginInvoke(() => ShowDpi(change));
        Task.Run(watcher.Start);
    }

    // Disposing waits up to a second per receiver for its listener to stop, so not on the UI thread.
    private void StopDpiWatcher()
    {
        if (_dpi is not { } watcher) return;
        _dpi = null;
        Task.Run(watcher.Dispose);
    }

    private void ShowDpi(DpiChange change)
    {
        if (!_settings.DpiNotifications) return;
        _popups?.ShowStatus(new StatusMessage(StatusIcon.Mouse, StatusPopupText.DpiTitle(change.DpiX, change.DpiY), change.DeviceName));
    }

    // Updates come from this repository's GitHub releases. A local build (not installed through Setup.exe) reports
    // updates as unavailable.
    private void StartUpdater()
    {
        var updater = new Updater(new VelopackUpdateBackend(), _time) { Automatic = _settings.AutoUpdate };
        _updater = updater;
        updater.StatusChanged += (_, status) => Dispatcher.BeginInvoke(() => ApplyUpdateStatus(status));
        updater.UpdateReady += (_, version) =>
            Dispatcher.BeginInvoke(() => _popups?.ShowAlert(new AlertMessage(UpdateText.ReadyTitle, UpdateText.ReadyMessage(version),
                OpensSettings: true)));
        // The installer waits for this process to exit: shut down cleanly so the tray icon goes away.
        updater.ExitRequested += (_, _) => Dispatcher.BeginInvoke(() => Shutdown());
        if (_tray is not null) _tray.UpdateClicked += (_, _) => RunUpdateAction();
        updater.Start();
        ApplyUpdateStatus(updater.Status);
    }

    private void ApplyUpdateStatus(UpdateStatus status)
    {
        _flyoutViewModel?.SetUpdateStatus(status);
        _tray?.SetUpdateItem(UpdateText.MenuLabel(status), UpdateText.Describe(status).ActionEnabled);
    }

    private void RunUpdateAction()
    {
        if (_updater is not { } updater) return;
        if (updater.Status.State == UpdateState.ReadyToRestart) updater.RestartToUpdate();
        else _ = updater.CheckNowAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _updater?.Dispose();
        // Stop the inputs first, so no late snapshot, key or DPI change reaches a closed popup or a disposed tray icon.
        _capsLock?.Dispose();
        _bluetoothMic?.Dispose();
        _bluetoothMic = null;
        _dpi?.Dispose();
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        if (_monitor is not null) _monitor.SnapshotChanged -= OnSnapshotChanged;
        _flyout?.CloseForExit();
        _popups?.Dispose();
        _popups = null;
        _tray?.Dispose();
        _tray = null;
        if (_monitor is { } monitor)
        {
            try
            {
                // Off the UI thread: the monitor's awaits must not need this dispatcher while it is blocked here.
                Task.Run(() => monitor.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(3));
            }
            catch (AggregateException ex)
            {
                Log.Error("Stopping the monitor failed", ex);
            }
        }
        _instance?.Dispose();
        if (_instance is not null) Log.Info("BatteryInfo stopped");
        base.OnExit(e);
    }

    private static string DataRoot(bool demo)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryInfo");
        return demo ? Path.Combine(root, "demo") : root;
    }

    private void HookUnhandledExceptions()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            args.Handled = true; // keep the tray icon alive
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Error("Unhandled exception", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };
    }

    // Raised on a pool thread after every poll: write history there, update the UI on the dispatcher. The app can run
    // for weeks, so old history months are also deleted here, once a UTC day.
    private void OnSnapshotChanged(object? sender, IReadOnlyList<DeviceState> snapshot)
    {
        _history?.Append(snapshot);
        _history?.PruneDaily(HistoryKeep);
        Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => ApplySnapshot(snapshot));
    }

    private void ApplySnapshot(IReadOnlyList<DeviceState> snapshot)
    {
        // Only connected devices are listed; history and alerts still see every device.
        var connected = DeviceOrder.Sort(ConnectedDevices.Filter(snapshot), _settings.DeviceOrder ?? []);
        _shown = connected;
        UpdateTray();
        _flyoutViewModel?.Update(connected, _monitor?.LastRefresh);
        _notifier?.Process(snapshot);
    }

    // The tooltip lists the shown devices in order, and the icon may show the first one's level, red at the alert level.
    private void UpdateTray()
    {
        _tray?.SetTooltip(TrayTooltip.Build(_shown));
        var level = _settings.TrayShowsLevel ? TrayLevel.First(_shown) : null;
        _tray?.SetLevel(level, level?.IsLow(_settings.LowBatteryThreshold) == true);
    }

    private void ToggleFlyout()
    {
        if (_flyout is { IsVisible: true })
        {
            _flyout.HideFlyout();
            return;
        }
        if (_flyout?.JustHidden == true) return;
        ShowFlyout();
    }

    private void ShowFlyout()
    {
        if (_flyoutViewModel is null || _monitor is null) return;
        _flyout ??= new FlyoutWindow(_flyoutViewModel);
        _flyoutViewModel.ReloadStartWithWindows();
        _flyoutViewModel.Rebuild();
        _flyout.ShowNearTray();
        if (_monitor.LastRefresh is not { } last || _time.GetUtcNow() - last > RefreshOnOpenAfter)
        {
            _flyoutViewModel.RefreshCommand.Execute(null);
        }
    }

    // A click on an alert card opens the flyout, with the settings unfolded when the alert's action is there.
    private void ShowFlyoutFor(AlertMessage alert)
    {
        ShowFlyout();
        if (alert.OpensSettings) _flyoutViewModel?.ShowSettings();
    }

    private void UpdateSettings(AppSettings settings)
    {
        _settings = settings;
        _settingsStore?.Save(settings);
        Log.Info($"Settings changed: {settings}");
    }

    DateTimeOffset IFlyoutServices.Now => _time.GetLocalNow();

    Task IFlyoutServices.RefreshAsync() => _monitor?.RefreshAsync() ?? Task.CompletedTask;

    // On a pool thread: HistoryStore is thread-safe, and _settings is an immutable record swapped whole.
    IReadOnlyList<HistorySeries> IFlyoutServices.LoadHistory(string deviceId, DateTimeOffset since)
    {
        if (_history is null) return [];
        // A gap longer than the heartbeat plus a few polls means the device was not read: break the line there.
        var maxGap = HistoryStore.Heartbeat + 3 * TimeSpan.FromSeconds(_settings.PollIntervalSeconds);
        return HistorySeries.Build(_history.Query(deviceId, since), maxGap);
    }

    bool IFlyoutServices.IsStartWithWindowsEnabled() => _startWithWindows?.IsOn ?? false;

    void IFlyoutServices.SetStartWithWindows(bool enabled) => _startWithWindows?.Set(enabled);

    void IFlyoutServices.SetLowBatteryThreshold(int percent)
    {
        if (_notifier is not null) _notifier.Threshold = percent;
        UpdateSettings(_settings with { LowBatteryThreshold = percent });
        UpdateTray();
    }

    void IFlyoutServices.SetAutoUpdate(bool enabled)
    {
        if (_updater is not null) _updater.Automatic = enabled;
        UpdateSettings(_settings with { AutoUpdate = enabled });
    }

    void IFlyoutServices.RunUpdateAction() => RunUpdateAction();

    void IFlyoutServices.SetDeviceOrder(IReadOnlyList<string> shown)
    {
        UpdateSettings(_settings with { DeviceOrder = DeviceOrder.Merge(_settings.DeviceOrder ?? [], shown) });
        _shown = DeviceOrder.Sort(_shown, _settings.DeviceOrder ?? []);
        UpdateTray();
    }

    void IFlyoutServices.SetTrayShowsLevel(bool enabled)
    {
        UpdateSettings(_settings with { TrayShowsLevel = enabled });
        UpdateTray();
    }

    void IFlyoutServices.SetNotificationsEnabled(bool enabled)
    {
        if (_notifier is not null) _notifier.Enabled = enabled;
        UpdateSettings(_settings with { NotificationsEnabled = enabled });
    }

    void IFlyoutServices.SetCapsLockNotifications(bool enabled) =>
        UpdateSettings(_settings with { CapsLockNotifications = enabled });

    void IFlyoutServices.SetBluetoothMicNotifications(bool enabled)
    {
        UpdateSettings(_settings with { BluetoothMicNotifications = enabled });
        UpdateBluetoothMicWatcher();
    }

    void IFlyoutServices.SetDpiNotifications(bool enabled)
    {
        UpdateSettings(_settings with { DpiNotifications = enabled });
        if (enabled) StartDpiWatcher();
        else StopDpiWatcher();
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume || _monitor is not { } monitor) return;
        Log.Info($"Resumed from sleep; refreshing in {ResumeRefreshDelay.TotalSeconds:0} s");
        _ = Task.Delay(ResumeRefreshDelay).ContinueWith(_ => monitor.RefreshAsync(), TaskScheduler.Default).Unwrap();
    }
}
