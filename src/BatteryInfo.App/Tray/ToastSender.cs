using BatteryInfo.Core.Diagnostics;
using BatteryInfo.Core.Presentation;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace BatteryInfo.App.Tray;

/// <summary>Shows real Windows toasts, which stay in Notification Center until dismissed. A tray balloon is turned
/// into a toast too, but Windows deletes it from Notification Center as soon as its banner closes, so a missed banner
/// left nothing behind. Toasts need the app id of a Start menu shortcut (Setup.exe makes one); without it, or when
/// Windows refuses the toast, this falls back to the balloon: a warning one for alerts, an info one for status toasts.
/// Use from the UI thread.</summary>
internal sealed class ToastSender(string? appUserModelId, Action<string, string> showBalloon, Action<string, string> showInfoBalloon)
{
    /// <summary>The group every status toast shares; its tag tells the kinds apart.</summary>
    public const string StatusGroup = "status";

    /// <summary>How long a status toast stays in Notification Center: it says what just happened, so it is not worth
    /// keeping once its banner is gone.</summary>
    public static readonly TimeSpan StatusExpiry = TimeSpan.FromSeconds(15);

    private ToastNotifier? _notifier;
    private bool _unavailable = appUserModelId is null;

    /// <summary>An alert, such as low battery: it plays the default sound and stays until dismissed.</summary>
    public void Show(string title, string text)
    {
        if (!TryShow(ToastContent.Build(title, text), configure: null)) showBalloon(title, text);
    }

    /// <summary>A silent status toast, such as "Caps Lock on", that replaces the last one with the same
    /// <paramref name="tag"/> and leaves Notification Center after <see cref="StatusExpiry"/>.</summary>
    public void ShowStatus(string tag, string title, string? text = null)
    {
        var shown = TryShow(ToastContent.Build(title, text, silent: true), toast =>
        {
            toast.Tag = tag;
            toast.Group = StatusGroup;
            toast.ExpirationTime = DateTimeOffset.Now + StatusExpiry;
        });
        // A balloon needs a body, so a title-only status shows its title there.
        if (!shown) showInfoBalloon(text is null ? "" : title, text ?? title);
    }

    private bool TryShow(string content, Action<ToastNotification>? configure)
    {
        if (_unavailable || Notifier() is not { } notifier) return false;
        try
        {
            var xml = new XmlDocument();
            xml.LoadXml(content);
            var toast = new ToastNotification(xml);
            configure?.Invoke(toast);
            notifier.Show(toast);
            return true;
        }
        catch (Exception e)
        {
            Log.Warn($"Could not show a toast as {appUserModelId}, using a tray balloon from now on: {e.Message}");
            _unavailable = true;
            return false;
        }
    }

    private ToastNotifier? Notifier()
    {
        if (_notifier is not null) return _notifier;
        try
        {
            var notifier = ToastNotificationManager.CreateToastNotifier(appUserModelId);
            // Reading the setting throws for an app id no shortcut carries, where Show would drop the toast silently.
            Log.Info($"Toasts as {appUserModelId}: {notifier.Setting}");
            return _notifier = notifier;
        }
        catch (Exception e)
        {
            Log.Warn($"No toasts as {appUserModelId}, using tray balloons: {e.Message}");
            _unavailable = true;
            return null;
        }
    }
}
