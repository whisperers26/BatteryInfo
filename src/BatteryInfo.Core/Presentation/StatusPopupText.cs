using System.Globalization;

namespace BatteryInfo.Core.Presentation;

/// <summary>What the status popups say.</summary>
public static class StatusPopupText
{
    public static string MicrophoneTitle(bool inUse) =>
        inUse ? "Earbuds mic in use" : "Earbuds mic no longer in use";

    public static string CapsLockTitle(bool isOn) => isOn ? "Caps Lock on" : "Caps Lock off";

    /// <summary>The DPI a mouse switched to, such as "1600 DPI", or "1600 × 800 DPI" when its axes differ. The popup's
    /// second line names the mouse.</summary>
    public static string DpiTitle(int dpiX, int dpiY) =>
        dpiX == dpiY
            ? string.Create(CultureInfo.InvariantCulture, $"{dpiX} DPI")
            : string.Create(CultureInfo.InvariantCulture, $"{dpiX} \u00D7 {dpiY} DPI");
}
