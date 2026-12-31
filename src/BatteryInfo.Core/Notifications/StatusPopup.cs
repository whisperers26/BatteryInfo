namespace BatteryInfo.Core.Notifications;

/// <summary>The glyph a status popup shows.</summary>
public enum StatusIcon
{
    Keyboard,
    Mouse,
    Microphone,
}

/// <summary>What a status popup says: a title such as "Caps Lock on" or "1600 DPI", and an optional second line such
/// as the mouse's name.</summary>
public sealed record StatusMessage(StatusIcon Icon, string Title, string? Text = null);

/// <summary>The one short popup that every status kind (Caps Lock, microphone, DPI) shares, like the Windows 11 volume flyout. A
/// new message replaces the shown one at once and restarts its time, so the last key or button press is always what is
/// on screen, even mid-fade. Use it from the UI thread; see <see cref="PopupTimer"/>.</summary>
public sealed class StatusPopup : IDisposable
{
    /// <summary>Long enough to read a word or two, short enough not to linger after a quick switch.</summary>
    public static readonly TimeSpan VisibleTime = TimeSpan.FromSeconds(1.5);

    public static readonly TimeSpan FadeTime = TimeSpan.FromMilliseconds(150);

    private readonly PopupTimer _timer;

    public StatusPopup(TimeProvider time, SynchronizationContext? context = null)
    {
        _timer = new PopupTimer(time, context) { FadeDuration = FadeTime };
        _timer.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The newest message; it stays set after the popup hides.</summary>
    public StatusMessage? Message { get; private set; }

    public PopupPhase Phase => _timer.Phase;

    /// <summary>How long the fade lasts: <see cref="FadeTime"/>, or zero when <see cref="Animated"/> is off.</summary>
    public TimeSpan FadeDuration => _timer.FadeDuration;

    /// <summary>False when Windows animations are off: the popup then hides without fading.</summary>
    public bool Animated
    {
        get => _timer.FadeDuration > TimeSpan.Zero;
        set => _timer.FadeDuration = value ? FadeTime : TimeSpan.Zero;
    }

    /// <summary>Raised on every new message and every change of <see cref="Phase"/>.</summary>
    public event EventHandler? Changed;

    public void Show(StatusMessage message)
    {
        Message = message;
        _timer.Show(VisibleTime);
    }

    public void Dispose() => _timer.Dispose();
}
