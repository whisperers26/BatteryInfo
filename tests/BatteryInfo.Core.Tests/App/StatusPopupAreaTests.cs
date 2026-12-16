using BatteryInfo.Core.Presentation;

namespace BatteryInfo.Core.Tests.App;

/// <summary>Where the status popup's bottom limit is, given the taskbar windows on screen. The rectangles are the ones
/// measured on the owner's PC: a 3840x2160 primary at 200 % whose auto-hiding taskbar is 96 px tall, and a 2560x1440
/// monitor left of it whose taskbar is 72 px tall.</summary>
public class StatusPopupAreaTests
{
    private static readonly PixelRect Primary = new(0, 0, 3840, 2160);
    private static readonly PixelRect Secondary = new(-2560, 0, 0, 1440);

    // Shell_TrayWnd slid out of sight: only 2 px stay on screen.
    private static readonly PixelRect PrimaryHidden = new(0, 2158, 3840, 2254);
    private static readonly PixelRect PrimaryShown = new(0, 2064, 3840, 2160);
    private static readonly PixelRect SecondaryHidden = new(-2560, 1438, 0, 1510);

    [Fact]
    public void A_hidden_auto_hide_taskbar_leaves_only_its_strip_to_keep_clear_of()
    {
        var area = PopupPlacement.ClearOfTaskbar(Primary, Primary, [PrimaryHidden]);

        Assert.Equal(Primary with { Bottom = 2158 }, area);
    }

    [Fact]
    public void A_shown_auto_hide_taskbar_pushes_the_popup_above_it()
    {
        var area = PopupPlacement.ClearOfTaskbar(Primary, Primary, [PrimaryShown]);

        Assert.Equal(Primary with { Bottom = 2064 }, area);
    }

    [Fact]
    public void A_sliding_taskbar_is_kept_clear_of_where_it_is_now()
    {
        var area = PopupPlacement.ClearOfTaskbar(Primary, Primary, [new PixelRect(0, 2110, 3840, 2206)]);

        Assert.Equal(2110, area.Bottom);
    }

    [Fact]
    public void A_normal_taskbar_leaves_the_work_area_as_it_is()
    {
        var work = Primary with { Bottom = 2064 };

        Assert.Equal(work, PopupPlacement.ClearOfTaskbar(Primary, work, [PrimaryShown]));
    }

    [Fact]
    public void The_limit_is_never_below_the_work_area()
    {
        var work = Primary with { Bottom = 2000 };

        Assert.Equal(work, PopupPlacement.ClearOfTaskbar(Primary, work, [PrimaryHidden]));
    }

    [Theory]
    [InlineData(0, -94, 3840, 2)]       // top, hidden
    [InlineData(0, 0, 3840, 96)]        // top, shown
    [InlineData(-94, 0, 2, 2160)]       // left, hidden
    [InlineData(0, 0, 96, 2160)]        // left, shown
    [InlineData(3838, 0, 3934, 2160)]   // right, hidden
    [InlineData(3744, 0, 3840, 2160)]   // right, shown
    public void A_taskbar_on_another_edge_leaves_the_work_area_as_it_is(int left, int top, int right, int bottom)
    {
        Assert.Equal(Primary, PopupPlacement.ClearOfTaskbar(Primary, Primary, [new PixelRect(left, top, right, bottom)]));
    }

    [Fact]
    public void Without_a_taskbar_window_the_work_area_is_used()
    {
        Assert.Equal(Primary, PopupPlacement.ClearOfTaskbar(Primary, Primary, []));
    }

    [Fact]
    public void A_monitor_left_of_the_primary_one_keeps_clear_of_its_own_taskbar()
    {
        var area = PopupPlacement.ClearOfTaskbar(Secondary, Secondary, [PrimaryShown, SecondaryHidden]);

        Assert.Equal(Secondary with { Bottom = 1438 }, area);
    }

    [Fact]
    public void Another_monitors_taskbar_is_ignored()
    {
        Assert.Equal(Primary, PopupPlacement.ClearOfTaskbar(Primary, Primary, [SecondaryHidden]));
        Assert.Equal(Secondary, PopupPlacement.ClearOfTaskbar(Secondary, Secondary, [PrimaryShown]));
    }

    [Fact]
    public void A_taskbar_of_a_side_by_side_monitor_of_the_same_height_is_ignored()
    {
        var left = new PixelRect(0, 0, 1920, 1080);
        var right = new PixelRect(1920, 0, 3840, 1080);
        var leftHidden = new PixelRect(0, 1078, 1920, 1126);
        var rightNormal = new PixelRect(1920, 1032, 3840, 1080);

        Assert.Equal(left with { Bottom = 1078 }, PopupPlacement.ClearOfTaskbar(left, left, [leftHidden, rightNormal]));
        Assert.Equal(right, PopupPlacement.ClearOfTaskbar(right, right, [leftHidden]));
    }

    [Fact]
    public void A_hidden_taskbar_reaching_into_the_monitor_below_is_ignored_there()
    {
        var below = new PixelRect(0, 2160, 3840, 4320);

        Assert.Equal(below, PopupPlacement.ClearOfTaskbar(below, below, [PrimaryHidden]));
    }

    [Fact]
    public void The_popup_sits_its_margin_above_a_hidden_taskbars_strip()
    {
        var area = PopupPlacement.ClearOfTaskbar(Primary, Primary, [PrimaryHidden]);

        var position = PopupPlacement.BottomCentre(area, 600, 150, 24);

        Assert.Equal(new PixelPoint((3840 - 600) / 2, 2158 - 24 - 150), position);
    }
}
