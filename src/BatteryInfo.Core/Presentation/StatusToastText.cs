namespace BatteryInfo.Core.Presentation;

/// <summary>What the status toasts say. Each kind has its own tag, so a new toast replaces the last one of its kind
/// instead of piling up next to it.</summary>
public static class StatusToastText
{
    public const string CapsLockTag = "caps-lock";

    public static string CapsLockTitle(bool isOn) => isOn ? "Caps Lock on" : "Caps Lock off";
}
