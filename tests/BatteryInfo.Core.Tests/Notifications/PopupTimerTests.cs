using BatteryInfo.Core.Notifications;
using BatteryInfo.Core.Tests.Fakes;

namespace BatteryInfo.Core.Tests.Notifications;

public sealed class PopupTimerTests : IDisposable
{
    private static readonly TimeSpan Visible = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(150);

    private readonly ManualTimeProvider _time = new();
    private readonly PopupTimer _timer;
    private readonly List<PopupPhase> _phases = [];

    public PopupTimerTests()
    {
        _timer = new PopupTimer(_time) { FadeDuration = Fade };
        _timer.Changed += (_, _) => _phases.Add(_timer.Phase);
    }

    public void Dispose() => _timer.Dispose();

    private void Advance(double milliseconds) => _time.Advance(TimeSpan.FromMilliseconds(milliseconds));

    [Fact]
    public void Starts_hidden()
    {
        Assert.Equal(PopupPhase.Hidden, _timer.Phase);
    }

    [Fact]
    public void Shows_for_its_time_then_fades_then_hides()
    {
        _timer.Show(Visible);
        Advance(1499);
        Assert.Equal(PopupPhase.Visible, _timer.Phase);

        Advance(1);
        Assert.Equal(PopupPhase.Fading, _timer.Phase);

        Advance(149);
        Assert.Equal(PopupPhase.Fading, _timer.Phase);
        Advance(1);
        Assert.Equal(PopupPhase.Hidden, _timer.Phase);
        Assert.Equal([PopupPhase.Visible, PopupPhase.Fading, PopupPhase.Hidden], _phases);
    }

    [Fact]
    public void Without_a_fade_it_hides_straight_away()
    {
        _timer.FadeDuration = TimeSpan.Zero;

        _timer.Show(Visible);
        Advance(1500);

        Assert.Equal(PopupPhase.Hidden, _timer.Phase);
        Assert.Equal([PopupPhase.Visible, PopupPhase.Hidden], _phases);
    }

    [Fact]
    public void Each_show_restarts_the_visible_time()
    {
        for (var i = 0; i < 10; i++)
        {
            _timer.Show(Visible);
            Advance(100);
        }

        // The last show was 100 ms ago: it stays for 1.5 s from then, however many came before.
        Advance(1399);
        Assert.Equal(PopupPhase.Visible, _timer.Phase);
        Advance(1);
        Assert.Equal(PopupPhase.Fading, _timer.Phase);
    }

    [Fact]
    public void Every_show_is_reported_even_when_already_visible()
    {
        _timer.Show(Visible);
        _timer.Show(Visible);

        Assert.Equal([PopupPhase.Visible, PopupPhase.Visible], _phases);
    }

    [Fact]
    public void A_show_during_the_fade_cancels_it_and_shows_again_for_the_full_time()
    {
        _timer.Show(Visible);
        Advance(1500 + 100);
        Assert.Equal(PopupPhase.Fading, _timer.Phase);

        _timer.Show(Visible);
        Assert.Equal(PopupPhase.Visible, _timer.Phase);

        // The old fade would have ended 50 ms later: it must not hide the new show.
        Advance(1499);
        Assert.Equal(PopupPhase.Visible, _timer.Phase);
        Advance(1);
        Assert.Equal(PopupPhase.Fading, _timer.Phase);
    }

    [Fact]
    public void A_show_after_it_hid_shows_it_again()
    {
        _timer.Show(Visible);
        Advance(1650);

        _timer.Show(Visible);

        Assert.Equal(PopupPhase.Visible, _timer.Phase);
    }

    [Fact]
    public void Paused_it_stays_until_resumed_and_then_gets_its_full_time_again()
    {
        _timer.Show(Visible);
        Advance(1000);

        _timer.Pause();
        Advance(60_000);
        Assert.Equal(PopupPhase.Visible, _timer.Phase);

        _timer.Resume();
        Advance(1499);
        Assert.Equal(PopupPhase.Visible, _timer.Phase);
        Advance(1);
        Assert.Equal(PopupPhase.Fading, _timer.Phase);
    }

    [Fact]
    public void Pausing_while_it_fades_brings_it_back()
    {
        _timer.Show(Visible);
        Advance(1550);

        _timer.Pause();
        Advance(1000);

        Assert.Equal(PopupPhase.Visible, _timer.Phase);
        Assert.Equal([PopupPhase.Visible, PopupPhase.Fading, PopupPhase.Visible], _phases);
    }

    [Fact]
    public void Pausing_or_resuming_a_hidden_popup_does_nothing()
    {
        _timer.Pause();
        _timer.Resume();
        Advance(5000);

        Assert.Equal(PopupPhase.Hidden, _timer.Phase);
        Assert.Empty(_phases);
    }

    [Fact]
    public void Resuming_without_a_pause_does_not_restart_the_time()
    {
        _timer.Show(Visible);
        Advance(1000);

        _timer.Resume();
        Advance(500);

        Assert.Equal(PopupPhase.Fading, _timer.Phase);
    }

    [Fact]
    public void Hide_hides_at_once_and_stops_the_countdown()
    {
        _timer.Show(Visible);
        _timer.Hide();
        Advance(5000);

        Assert.Equal(PopupPhase.Hidden, _timer.Phase);
        Assert.Equal([PopupPhase.Visible, PopupPhase.Hidden], _phases);
    }

    [Fact]
    public void Disposed_it_reports_nothing_more()
    {
        _timer.Show(Visible);
        _timer.Dispose();
        Advance(5000);

        Assert.Equal([PopupPhase.Visible], _phases);
    }

    [Fact]
    public void Timer_callbacks_come_back_through_the_given_context()
    {
        var context = new QueueContext();
        using var timer = new PopupTimer(_time, context) { FadeDuration = Fade };
        timer.Show(Visible);

        Advance(1500);
        Assert.Equal(PopupPhase.Visible, timer.Phase);
        Assert.Single(context.Queue);

        // A show that runs before the queued callback wins: the stale callback must not start the fade.
        timer.Show(Visible);
        context.RunAll();
        Assert.Equal(PopupPhase.Visible, timer.Phase);

        Advance(1500);
        context.RunAll();
        Assert.Equal(PopupPhase.Fading, timer.Phase);
    }

    /// <summary>Holds posted callbacks until the test runs them, like a busy UI thread.</summary>
    private sealed class QueueContext : SynchronizationContext
    {
        public List<(SendOrPostCallback Callback, object? State)> Queue { get; } = [];

        public override void Post(SendOrPostCallback d, object? state) => Queue.Add((d, state));

        public void RunAll()
        {
            var queued = Queue.ToList();
            Queue.Clear();
            foreach (var (callback, state) in queued) callback(state);
        }
    }
}
