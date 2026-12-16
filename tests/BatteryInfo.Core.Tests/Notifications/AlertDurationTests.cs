using BatteryInfo.Core.Notifications;

namespace BatteryInfo.Core.Tests.Notifications;

public class AlertDurationTests
{
    [Theory]
    [InlineData(5u, 5)]
    [InlineData(7u, 7)]
    [InlineData(15u, 15)]
    [InlineData(30u, 30)]
    [InlineData(60u, 60)]
    [InlineData(300u, 300)]
    public void Follows_each_choice_Windows_offers(uint seconds, int expected)
    {
        Assert.Equal(TimeSpan.FromSeconds(expected), AlertDuration.FromSystemSeconds(seconds));
    }

    [Fact]
    public void Uses_the_Windows_default_when_the_setting_cannot_be_read()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), AlertDuration.FromSystemSeconds(null));
        Assert.Equal(TimeSpan.FromSeconds(5), AlertDuration.FromSystemSeconds(0));
    }

    [Theory]
    [InlineData(1u, 5)]
    [InlineData(4u, 5)]
    [InlineData(301u, 300)]
    [InlineData(uint.MaxValue, 300)]
    public void Clamps_values_outside_what_Windows_offers(uint seconds, int expected)
    {
        Assert.Equal(TimeSpan.FromSeconds(expected), AlertDuration.FromSystemSeconds(seconds));
    }
}
