using BatteryInfo.Core.Presentation;

namespace BatteryInfo.Core.Tests.App;

public class PopupPlacementTests
{
    // A 1920x1080 screen at 150 % with a 72 px taskbar; cards 540 px (360 DIP) wide, 18 px margin, 12 px gap.
    private static readonly PixelRect Screen = new(0, 0, 1920, 1080);
    private const int Margin = 18;
    private const int Gap = 12;

    [Fact]
    public void The_status_popup_sits_centred_above_the_bottom_of_the_work_area()
    {
        var position = PopupPlacement.BottomCentre(new PixelRect(0, 0, 1920, 1008), 300, 90, 36);

        Assert.Equal(new PixelPoint((1920 - 300) / 2, 1008 - 90 - 36), position);
    }

    [Fact]
    public void The_status_popup_follows_a_monitor_left_of_the_primary_one()
    {
        var position = PopupPlacement.BottomCentre(new PixelRect(-2560, -200, 0, 1240), 300, 90, 36);

        Assert.Equal(new PixelPoint(-2560 + (2560 - 300) / 2, 1240 - 90 - 36), position);
    }

    [Fact]
    public void One_card_goes_where_the_flyout_would()
    {
        var taskbar = new PixelRect(0, 1008, 1920, 1080);
        var work = Screen with { Bottom = 1008 };

        var positions = PopupPlacement.Stack(TaskbarEdge.Bottom, taskbar, work, [(540, 200)], Margin, Gap);

        Assert.Equal([FlyoutPlacement.Place(TaskbarEdge.Bottom, taskbar, work, 540, 200, Margin)], positions);
    }

    [Fact]
    public void With_a_bottom_taskbar_older_cards_stack_upwards()
    {
        var taskbar = new PixelRect(0, 1008, 1920, 1080);
        var work = Screen with { Bottom = 1008 };

        var positions = PopupPlacement.Stack(TaskbarEdge.Bottom, taskbar, work, [(540, 200), (540, 150), (540, 180)], Margin, Gap);

        var x = 1920 - 540 - Margin;
        var newest = 1008 - Margin - 200;
        Assert.Equal([new PixelPoint(x, newest), new PixelPoint(x, newest - Gap - 150), new PixelPoint(x, newest - Gap - 150 - Gap - 180)],
            positions);
    }

    [Fact]
    public void With_a_top_taskbar_older_cards_stack_downwards()
    {
        var taskbar = new PixelRect(0, 0, 1920, 72);
        var work = Screen with { Top = 72 };

        var positions = PopupPlacement.Stack(TaskbarEdge.Top, taskbar, work, [(540, 200), (540, 150)], Margin, Gap);

        var x = 1920 - 540 - Margin;
        Assert.Equal([new PixelPoint(x, 72 + Margin), new PixelPoint(x, 72 + Margin + 200 + Gap)], positions);
    }

    [Fact]
    public void With_a_left_taskbar_cards_stack_upwards_from_the_bottom_left_corner()
    {
        var taskbar = new PixelRect(0, 0, 72, 1080);
        var work = Screen with { Left = 72 };

        var positions = PopupPlacement.Stack(TaskbarEdge.Left, taskbar, work, [(540, 200), (540, 150)], Margin, Gap);

        Assert.Equal([new PixelPoint(72 + Margin, 1080 - Margin - 200), new PixelPoint(72 + Margin, 1080 - Margin - 200 - Gap - 150)],
            positions);
    }

    [Fact]
    public void No_cards_have_no_positions()
    {
        Assert.Empty(PopupPlacement.Stack(TaskbarEdge.Bottom, new PixelRect(0, 1008, 1920, 1080), Screen, [], Margin, Gap));
    }
}
