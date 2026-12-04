using BatteryInfo.Core.Model;
using BatteryInfo.Core.Vendors.Sony;

namespace BatteryInfo.Core.Tests.Vendors.Sony;

public class SonyBatteryLayoutTests
{
    // The owner's WF-1000XM6 (docs/protocols/sony.md §5): the left bud carries side rank 1, the right one 0.
    internal const ulong RightAddress = 0x581862BA4966;
    internal const ulong LeftAddress = 0xC8FC2DE12A72;

    internal static SonyBud Right(int? percent, bool connected = true) => new(RightAddress, connected, percent, 0);

    internal static SonyBud Left(int? percent, bool connected = true) => new(LeftAddress, connected, percent, 1);

    [Fact]
    public void Two_ranked_buds_become_left_then_right()
    {
        var components = SonyBatteryLayout.Components([Right(96), Left(100)]);

        Assert.Equal(
            [new BatteryComponent("Left", 100, ChargeState.Unknown), new BatteryComponent("Right", 96, ChargeState.Unknown)],
            components);
    }

    [Fact]
    public void A_bud_that_is_not_connected_shows_no_value()
    {
        // In its closed case the bud disconnects and Windows keeps its last value (100), which is stale.
        var components = SonyBatteryLayout.Components([Right(96), Left(100, connected: false)]);

        Assert.Equal([null, 96], components.Select(c => c.Percent));
        Assert.Equal(["Left", "Right"], components.Select(c => c.Name));
    }

    [Fact]
    public void One_bud_is_a_single_battery()
    {
        var component = Assert.Single(SonyBatteryLayout.Components([new SonyBud(RightAddress, true, 70, null)]));

        Assert.Equal(BatteryComponent.Single(70, ChargeState.Unknown), component);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(0, 2)]
    public void Buds_without_a_left_and_right_rank_show_the_lower_connected_value(int? rankA, int? rankB)
    {
        SonyBud[] buds = [new(RightAddress, true, 96, rankA), new(LeftAddress, true, 80, rankB)];

        var component = Assert.Single(SonyBatteryLayout.Components(buds));

        Assert.Equal(BatteryComponent.Single(80, ChargeState.Unknown), component);
    }

    [Fact]
    public void Unranked_buds_ignore_a_disconnected_bud()
    {
        SonyBud[] buds = [new(RightAddress, true, 96, null), new(LeftAddress, false, 50, null)];

        Assert.Equal(96, Assert.Single(SonyBatteryLayout.Components(buds)).Percent);
    }

    [Theory]
    [InlineData(101)]
    [InlineData(255)]
    [InlineData(-1)]
    public void Values_outside_0_to_100_are_unknown(int percent)
    {
        var components = SonyBatteryLayout.Components([Right(percent), Left(90)]);

        Assert.Equal([90, null], components.Select(c => c.Percent));
    }
}
