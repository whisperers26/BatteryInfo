namespace BatteryInfo.Core.Notifications;

/// <summary>How long an alert card stays: Windows' own notification time (Settings &gt; Accessibility &gt; Visual
/// effects &gt; "Dismiss notifications after this amount of time", SPI_GETMESSAGEDURATION), so the app's alerts last
/// as long as the toasts they replace did.</summary>
public static class AlertDuration
{
    /// <summary>Windows' default, used when the setting cannot be read.</summary>
    public static readonly TimeSpan Default = TimeSpan.FromSeconds(5);

    /// <summary>The shortest choice Settings offers.</summary>
    public static readonly TimeSpan Min = TimeSpan.FromSeconds(5);

    /// <summary>The longest choice Settings offers (5 minutes).</summary>
    public static readonly TimeSpan Max = TimeSpan.FromMinutes(5);

    /// <param name="seconds">SPI_GETMESSAGEDURATION's value; null when the call failed. A value set outside Settings'
    /// choices (by a tool or the registry) is kept within them, so a card neither flashes nor stays for hours.</param>
    public static TimeSpan FromSystemSeconds(uint? seconds)
    {
        if (seconds is not { } value || value == 0) return Default;
        var duration = TimeSpan.FromSeconds(Math.Min(value, (uint)Max.TotalSeconds));
        return duration < Min ? Min : duration;
    }
}
