using System.Globalization;

namespace BatteryInfo.Core.Presentation;

/// <summary>What the status toasts say. Each kind has its own tag, so a new toast replaces the last one of its kind
/// instead of piling up next to it.</summary>
public static class StatusToastText
{
    public const string CapsLockTag = "caps-lock";

    public static string CapsLockTitle(bool isOn) => isOn ? "Caps Lock on" : "Caps Lock off";

    public const string DpiTag = "dpi";

    /// <summary>The DPI a mouse switched to, such as "1600 DPI", or "1600 × 800 DPI" when its axes differ. The toast's
    /// body names the mouse.</summary>
    public static string DpiTitle(int dpiX, int dpiY) =>
        dpiX == dpiY
            ? string.Create(CultureInfo.InvariantCulture, $"{dpiX} DPI")
            : string.Create(CultureInfo.InvariantCulture, $"{dpiX} \u00D7 {dpiY} DPI");
}
