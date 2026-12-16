namespace BatteryInfo.Core.Notifications;

/// <summary>Where a popup is in its life.</summary>
public enum PopupPhase
{
    Hidden,
    Visible,
    Fading,
}

/// <summary>Decides when one popup is visible, fading and hidden, so the window that draws it holds no timing of its
/// own. Every <see cref="Show"/> restarts the visible time and cancels a fade, so the newest content always gets its
/// full time on screen, however fast shows come. Use it from one thread (the UI thread); timer callbacks come back
/// through the context given, and a callback for a countdown that a later call replaced does nothing.</summary>
public sealed class PopupTimer : IDisposable
{
    private readonly TimeProvider _time;
    private readonly SynchronizationContext? _context;
    private ITimer? _timer;
    private TimeSpan _visibleFor;
    private int _generation;
    private bool _disposed;

    /// <param name="time">The clock whose timers count down.</param>
    /// <param name="context">Where timer callbacks run, such as the UI thread's; null runs them on the timer's own
    /// thread, which only suits a clock that fires on the caller's thread (tests).</param>
    public PopupTimer(TimeProvider time, SynchronizationContext? context = null)
    {
        _time = time;
        _context = context;
    }

    public PopupPhase Phase { get; private set; }

    /// <summary>True while the pointer is over the popup: it stays visible until <see cref="Resume"/>.</summary>
    public bool IsPaused { get; private set; }

    /// <summary>How long it fades before it hides; zero (Windows animations off) hides it at once.</summary>
    public TimeSpan FadeDuration { get; set; }

    /// <summary>Raised on every <see cref="Show"/> and every change of <see cref="Phase"/>.</summary>
    public event EventHandler? Changed;

    /// <summary>Makes it visible (again) for <paramref name="visibleFor"/> from now, cancelling any fade. While paused
    /// it stays visible and the time starts when it resumes.</summary>
    public void Show(TimeSpan visibleFor)
    {
        if (_disposed) return;
        _visibleFor = visibleFor;
        Phase = PopupPhase.Visible;
        if (IsPaused) StopCountdown();
        else Countdown(visibleFor, OnVisibleTimeOver);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stops the countdown (the pointer moved onto it); a fading popup becomes fully visible again.</summary>
    public void Pause()
    {
        if (_disposed || Phase == PopupPhase.Hidden) return;
        IsPaused = true;
        StopCountdown();
        SetPhase(PopupPhase.Visible);
    }

    /// <summary>Starts the full visible time again (the pointer left it).</summary>
    public void Resume()
    {
        if (_disposed || !IsPaused) return;
        IsPaused = false;
        if (Phase == PopupPhase.Visible) Countdown(_visibleFor, OnVisibleTimeOver);
    }

    /// <summary>Hides it now, without a fade (closed by the user, or replaced).</summary>
    public void Hide()
    {
        if (_disposed) return;
        IsPaused = false;
        StopCountdown();
        SetPhase(PopupPhase.Hidden);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopCountdown();
    }

    private void OnVisibleTimeOver()
    {
        if (FadeDuration <= TimeSpan.Zero)
        {
            StopCountdown();
            SetPhase(PopupPhase.Hidden);
            return;
        }
        Countdown(FadeDuration, OnFadeOver);
        SetPhase(PopupPhase.Fading);
    }

    private void OnFadeOver()
    {
        StopCountdown();
        SetPhase(PopupPhase.Hidden);
    }

    private void SetPhase(PopupPhase phase)
    {
        if (Phase == phase) return;
        Phase = phase;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // Each countdown carries its generation: one replaced while its callback was already queued finds a newer
    // generation and does nothing.
    private void Countdown(TimeSpan due, Action then)
    {
        StopCountdown();
        var generation = _generation;
        _timer = _time.CreateTimer(_ => Post(() =>
        {
            if (!_disposed && generation == _generation) then();
        }), null, due, Timeout.InfiniteTimeSpan);
    }

    private void StopCountdown()
    {
        _generation++;
        _timer?.Dispose();
        _timer = null;
    }

    private void Post(Action action)
    {
        if (_context is null) action();
        else _context.Post(_ => action(), null);
    }
}
