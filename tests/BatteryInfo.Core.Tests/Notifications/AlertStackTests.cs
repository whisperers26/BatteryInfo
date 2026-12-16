using BatteryInfo.Core.Notifications;
using BatteryInfo.Core.Tests.Fakes;

namespace BatteryInfo.Core.Tests.Notifications;

public sealed class AlertStackTests : IDisposable
{
    private static readonly TimeSpan Visible = TimeSpan.FromSeconds(5);

    private readonly ManualTimeProvider _time = new();
    private readonly AlertStack _stack;
    private int _changes;

    public AlertStackTests()
    {
        _stack = new AlertStack(_time);
        _stack.Changed += (_, _) => _changes++;
    }

    public void Dispose() => _stack.Dispose();

    private void Advance(double milliseconds) => _time.Advance(TimeSpan.FromMilliseconds(milliseconds));

    private List<string> Titles() => _stack.Shown.Select(a => a.Message.Title).ToList();

    private static AlertMessage Message(string title) => new(title, "text");

    [Fact]
    public void An_alert_shows_for_its_time_then_fades_and_leaves_the_stack()
    {
        var alert = _stack.Show(Message("Low battery"), Visible);
        Assert.Equal(PopupPhase.Visible, alert.Phase);

        Advance(5000);
        Assert.Equal(PopupPhase.Fading, alert.Phase);
        Assert.Equal(["Low battery"], Titles());

        Advance(AlertStack.FadeTime.TotalMilliseconds);
        Assert.Equal(PopupPhase.Hidden, alert.Phase);
        Assert.Empty(_stack.Shown);
    }

    [Fact]
    public void The_newest_comes_first()
    {
        _stack.Show(Message("one"), Visible);
        _stack.Show(Message("two"), Visible);
        _stack.Show(Message("three"), Visible);

        Assert.Equal(["three", "two", "one"], Titles());
    }

    [Fact]
    public void A_fourth_closes_the_oldest()
    {
        var oldest = _stack.Show(Message("one"), Visible);
        _stack.Show(Message("two"), Visible);
        _stack.Show(Message("three"), Visible);

        _stack.Show(Message("four"), Visible);

        Assert.Equal(AlertStack.MaxShown, _stack.Shown.Count);
        Assert.Equal(["four", "three", "two"], Titles());
        Assert.Equal(PopupPhase.Hidden, oldest.Phase);
    }

    [Fact]
    public void Each_alert_keeps_its_own_time()
    {
        _stack.Show(Message("first"), Visible);
        Advance(2000);
        var second = _stack.Show(Message("second"), Visible);

        Advance(3000 + AlertStack.FadeTime.TotalMilliseconds);

        Assert.Equal(["second"], Titles());
        Assert.Equal(PopupPhase.Visible, second.Phase);
    }

    [Fact]
    public void Hovering_keeps_an_alert_and_leaving_gives_it_its_full_time_again()
    {
        var alert = _stack.Show(Message("Low battery"), Visible);
        Advance(4000);

        alert.Pause();
        Advance(60_000);
        Assert.Equal(PopupPhase.Visible, alert.Phase);

        alert.Resume();
        Advance(4999);
        Assert.Equal(PopupPhase.Visible, alert.Phase);
        Advance(1);
        Assert.Equal(PopupPhase.Fading, alert.Phase);
    }

    [Fact]
    public void Closing_removes_it_at_once()
    {
        var alert = _stack.Show(Message("Low battery"), Visible);
        _changes = 0;

        alert.Close();

        Assert.Empty(_stack.Shown);
        Assert.Equal(PopupPhase.Hidden, alert.Phase);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void The_stack_reports_each_alert_added_and_removed()
    {
        _stack.Show(Message("Low battery"), Visible);
        Assert.Equal(1, _changes);

        Advance(5000);
        Assert.Equal(1, _changes);
        Advance(AlertStack.FadeTime.TotalMilliseconds);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void Without_animations_alerts_hide_without_fading()
    {
        _stack.Animated = false;
        var alert = _stack.Show(Message("Low battery"), Visible);

        Advance(5000);

        Assert.Equal(PopupPhase.Hidden, alert.Phase);
        Assert.Equal(TimeSpan.Zero, alert.FadeDuration);
        Assert.Empty(_stack.Shown);
    }
}
