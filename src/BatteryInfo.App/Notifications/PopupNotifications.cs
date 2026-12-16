using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using BatteryInfo.App.Interop;
using BatteryInfo.App.Screens;
using BatteryInfo.Core.Notifications;
using BatteryInfo.Core.Presentation;

namespace BatteryInfo.App.Notifications;

/// <summary>Every notification the app shows, in its own windows rather than Windows toasts. Toasts suited neither
/// kind: a status toast stayed up for seconds after a quick switch, and Windows dropped the new one when it replaced
/// a toast still on screen. Status messages (Caps Lock, DPI) share one short popup that always shows the newest;
/// alerts (low battery, update ready, sandbox warning) are cards in the notification-area corner that last Windows'
/// own notification time. The windows are created when first needed. Use it from the UI thread.</summary>
internal sealed class PopupNotifications : IDisposable
{
    /// <summary>The distance between a card and the screen edge or taskbar, in DIPs, like Windows' notifications.</summary>
    private const double CornerMarginDip = 12;

    /// <summary>The space between two stacked cards, in DIPs.</summary>
    private const double CardGapDip = 12;

    /// <summary>The transparent margin around each card that holds its shadow (the Border's Margin in the XAML).</summary>
    private const double ShadowDip = 12;

    /// <summary>The sound Windows plays for a notification (Settings &gt; System &gt; Sound &gt; Notification).</summary>
    private const string NotificationSound = "Notification.Default";

    private readonly StatusPopup _status;
    private readonly AlertStack _alerts;
    private readonly bool _playSound;
    private readonly Dictionary<Alert, AlertWindow> _alertWindows = [];
    private StatusPopupWindow? _statusWindow;

    /// <param name="dispatcher">The UI thread's dispatcher, where the popups' timers call back.</param>
    /// <param name="playSound">Whether alerts play Windows' notification sound; status popups are always silent.</param>
    public PopupNotifications(Dispatcher dispatcher, TimeProvider time, bool playSound)
    {
        var context = new DispatcherSynchronizationContext(dispatcher);
        _status = new StatusPopup(time, context);
        _alerts = new AlertStack(time, context);
        _alerts.Changed += (_, _) => SyncAlertWindows();
        _playSound = playSound;
    }

    /// <summary>An alert card was clicked (it has closed): the app opens the flyout.</summary>
    public event EventHandler<AlertMessage>? AlertClicked;

    /// <summary>Shows a status message such as "Caps Lock on" at once, replacing the one on screen.</summary>
    public void ShowStatus(StatusMessage message)
    {
        _statusWindow ??= new StatusPopupWindow(_status);
        // SPI_GETCLIENTAREAANIMATION: with Windows' animations off it hides without fading.
        _status.Animated = SystemParameters.ClientAreaAnimation;
        _status.Show(message);
    }

    /// <summary>Shows an alert card for Windows' notification time, with Windows' notification sound.</summary>
    public void ShowAlert(AlertMessage message)
    {
        _alerts.Animated = SystemParameters.ClientAreaAnimation;
        _alerts.Show(message, AlertDuration.FromSystemSeconds(NativeMethods.MessageDurationSeconds()));
        if (_playSound)
        {
            NativeMethods.PlaySound(NotificationSound, IntPtr.Zero,
                NativeMethods.SndAlias | NativeMethods.SndAsync | NativeMethods.SndNoDefault);
        }
    }

    public void Dispose()
    {
        _status.Dispose();
        _alerts.Dispose();
        _statusWindow?.Close();
        foreach (var window in _alertWindows.Values) window.CloseNow();
        _alertWindows.Clear();
    }

    // A card's window closes itself once its alert is hidden; here new alerts get a window and the stack is laid out
    // again, so the remaining cards close up.
    private void SyncAlertWindows()
    {
        var shown = _alerts.Shown;
        foreach (var gone in _alertWindows.Keys.Where(alert => !shown.Contains(alert)).ToList()) _alertWindows.Remove(gone);
        foreach (var alert in shown)
        {
            if (_alertWindows.ContainsKey(alert)) continue;
            var window = new AlertWindow(alert);
            window.Clicked += (_, _) =>
            {
                alert.Close();
                AlertClicked?.Invoke(this, alert.Message);
            };
            window.SizeChanged += (_, _) => PositionAlerts();
            new WindowInteropHelper(window).EnsureHandle();
            _alertWindows[alert] = window;
        }
        PositionAlerts();
        foreach (var alert in shown)
        {
            if (!_alertWindows[alert].IsVisible) _alertWindows[alert].Show();
        }
    }

    // Measured and placed in physical pixels on the taskbar's monitor, newest next to the taskbar.
    private void PositionAlerts()
    {
        var windows = _alerts.Shown.Where(_alertWindows.ContainsKey).Select(alert => _alertWindows[alert]).ToList();
        if (windows.Count == 0) return;
        var (edge, taskbar) = ScreenInfo.FindTaskbar();
        if (ScreenInfo.MonitorOf(taskbar) is not { } monitor) return;
        var sizes = windows.Select(window => PopupWindowStyle.MeasurePixels(window, monitor.Scale)).ToList();
        var positions = PopupPlacement.Stack(edge, taskbar, monitor.Work, sizes,
            Pixels(CornerMarginDip - ShadowDip, monitor.Scale), Pixels(CardGapDip - 2 * ShadowDip, monitor.Scale));
        for (var i = 0; i < windows.Count; i++) PopupWindowStyle.MoveTo(windows[i], positions[i]);
    }

    private static int Pixels(double dip, double scale) => (int)Math.Round(dip * scale);
}
