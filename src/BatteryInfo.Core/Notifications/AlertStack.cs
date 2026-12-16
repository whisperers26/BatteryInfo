namespace BatteryInfo.Core.Notifications;

/// <summary>What an alert card says. <paramref name="OpensSettings"/> marks an alert whose action is in the flyout's
/// settings (the update one), so clicking it opens them too.</summary>
public sealed record AlertMessage(string Title, string Text, bool OpensSettings = false);

/// <summary>One alert card in an <see cref="AlertStack"/>, with its own countdown.</summary>
public sealed class Alert
{
    private readonly PopupTimer _timer;

    internal Alert(AlertMessage message, PopupTimer timer)
    {
        Message = message;
        _timer = timer;
        _timer.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    public AlertMessage Message { get; }

    public PopupPhase Phase => _timer.Phase;

    public TimeSpan FadeDuration => _timer.FadeDuration;

    /// <summary>Raised on every change of <see cref="Phase"/>.</summary>
    public event EventHandler? Changed;

    /// <summary>The pointer is over the card: it stays, and a fade in progress is undone.</summary>
    public void Pause() => _timer.Pause();

    /// <summary>The pointer left the card: its full time starts again.</summary>
    public void Resume() => _timer.Resume();

    /// <summary>Closed by the user (or by a newer alert): hides at once.</summary>
    public void Close() => _timer.Hide();
}

/// <summary>The alert cards shown in the notification-area corner (low battery, update ready, sandbox warning). Each
/// card counts down on its own; at most <see cref="MaxShown"/> are shown, and a newer one closes the oldest. Use it
/// from the UI thread; see <see cref="PopupTimer"/>.</summary>
public sealed class AlertStack : IDisposable
{
    public const int MaxShown = 3;

    public static readonly TimeSpan FadeTime = TimeSpan.FromMilliseconds(200);

    private readonly TimeProvider _time;
    private readonly SynchronizationContext? _context;
    private readonly List<(Alert Alert, PopupTimer Timer)> _shown = [];

    public AlertStack(TimeProvider time, SynchronizationContext? context = null)
    {
        _time = time;
        _context = context;
    }

    /// <summary>The cards on screen (fading ones included), newest first: the newest sits nearest the taskbar.</summary>
    public IReadOnlyList<Alert> Shown => _shown.Select(entry => entry.Alert).ToList();

    /// <summary>False when Windows animations are off: cards shown from then on hide without fading.</summary>
    public bool Animated { get; set; } = true;

    /// <summary>Raised when a card joins or leaves <see cref="Shown"/>.</summary>
    public event EventHandler? Changed;

    /// <summary>Shows a new card for <paramref name="visibleFor"/> (Windows' notification time) and returns it.</summary>
    public Alert Show(AlertMessage message, TimeSpan visibleFor)
    {
        while (_shown.Count >= MaxShown) _shown[^1].Alert.Close();
        var timer = new PopupTimer(_time, _context) { FadeDuration = Animated ? FadeTime : TimeSpan.Zero };
        var alert = new Alert(message, timer);
        alert.Changed += (_, _) =>
        {
            if (alert.Phase == PopupPhase.Hidden) Remove(alert);
        };
        _shown.Insert(0, (alert, timer));
        timer.Show(visibleFor);
        Changed?.Invoke(this, EventArgs.Empty);
        return alert;
    }

    public void Dispose()
    {
        foreach (var (_, timer) in _shown) timer.Dispose();
        _shown.Clear();
    }

    private void Remove(Alert alert)
    {
        var index = _shown.FindIndex(entry => entry.Alert == alert);
        if (index < 0) return;
        _shown[index].Timer.Dispose();
        _shown.RemoveAt(index);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
