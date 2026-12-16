using BatteryInfo.Core.Notifications;
using BatteryInfo.Core.Tests.Fakes;

namespace BatteryInfo.Core.Tests.Notifications;

public sealed class StatusPopupTests : IDisposable
{
    private readonly ManualTimeProvider _time = new();
    private readonly StatusPopup _popup;
    private readonly List<(PopupPhase Phase, string? Title)> _changes = [];

    public StatusPopupTests()
    {
        _popup = new StatusPopup(_time);
        _popup.Changed += (_, _) => _changes.Add((_popup.Phase, _popup.Message?.Title));
    }

    public void Dispose() => _popup.Dispose();

    private void Advance(double milliseconds) => _time.Advance(TimeSpan.FromMilliseconds(milliseconds));

    private static StatusMessage Caps(bool isOn) => new(StatusIcon.Keyboard, isOn ? "Caps Lock on" : "Caps Lock off");

    [Fact]
    public void Is_short_like_the_Windows_volume_flyout()
    {
        Assert.Equal(TimeSpan.FromSeconds(1.5), StatusPopup.VisibleTime);
        Assert.Equal(TimeSpan.FromMilliseconds(150), StatusPopup.FadeTime);
    }

    [Fact]
    public void Shows_the_message_for_its_time_then_fades_and_hides()
    {
        _popup.Show(Caps(true));
        Advance(1500);
        Assert.Equal(PopupPhase.Fading, _popup.Phase);
        Advance(150);

        Assert.Equal([(PopupPhase.Visible, "Caps Lock on"), (PopupPhase.Fading, "Caps Lock on"), (PopupPhase.Hidden, "Caps Lock on")],
            _changes);
    }

    [Fact]
    public void Rapid_presses_keep_the_last_message_until_1_5_s_after_the_last_press()
    {
        for (var i = 0; i < 10; i++)
        {
            _popup.Show(Caps(i % 2 == 0));
            Advance(100);
        }

        // Every press was drawn at once, in order, and the last one is on screen.
        Assert.Equal(10, _changes.Count);
        Assert.All(_changes, change => Assert.Equal(PopupPhase.Visible, change.Phase));
        Assert.Equal("Caps Lock off", _popup.Message?.Title);

        Advance(1399);
        Assert.Equal(PopupPhase.Visible, _popup.Phase);
        Advance(1);
        Assert.Equal(PopupPhase.Fading, _popup.Phase);
        Assert.Equal("Caps Lock off", _popup.Message?.Title);
    }

    [Fact]
    public void A_press_during_the_fade_shows_the_new_message_at_once_for_the_full_time()
    {
        _popup.Show(new StatusMessage(StatusIcon.Mouse, "1600 DPI", "PRO X2 SUPERSTRIKE"));
        Advance(1550);
        Assert.Equal(PopupPhase.Fading, _popup.Phase);

        _popup.Show(new StatusMessage(StatusIcon.Mouse, "800 DPI", "PRO X2 SUPERSTRIKE"));

        Assert.Equal((PopupPhase.Visible, "800 DPI"), _changes[^1]);
        Advance(1499);
        Assert.Equal(PopupPhase.Visible, _popup.Phase);
    }

    [Fact]
    public void Kinds_share_the_one_popup_and_the_newest_wins()
    {
        _popup.Show(Caps(true));
        Advance(200);
        _popup.Show(new StatusMessage(StatusIcon.Mouse, "1600 DPI", "PRO X2 SUPERSTRIKE"));

        Assert.Equal(new StatusMessage(StatusIcon.Mouse, "1600 DPI", "PRO X2 SUPERSTRIKE"), _popup.Message);
        Advance(1499);
        Assert.Equal(PopupPhase.Visible, _popup.Phase);
    }

    [Fact]
    public void Without_animations_it_hides_without_fading()
    {
        _popup.Animated = false;

        _popup.Show(Caps(true));
        Advance(1500);

        Assert.Equal(PopupPhase.Hidden, _popup.Phase);
        Assert.Equal(TimeSpan.Zero, _popup.FadeDuration);
    }
}
