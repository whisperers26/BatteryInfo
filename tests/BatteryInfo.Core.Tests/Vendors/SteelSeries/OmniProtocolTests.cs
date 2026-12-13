using BatteryInfo.Core.Model;
using BatteryInfo.Core.Vendors.SteelSeries;

namespace BatteryInfo.Core.Tests.Vendors.SteelSeries;

public class OmniProtocolTests
{
    [Theory]
    [InlineData(8, 8, true, ChargeState.Discharging)]
    [InlineData(8, 2, true, ChargeState.Charging)]
    [InlineData(8, 4, true, ChargeState.NotCharging)]
    [InlineData(4, 8, false, ChargeState.Discharging)]
    [InlineData(8, 1, false, ChargeState.Unknown)]
    public void Decodes_headset_from_status(byte link, byte power, bool connected, ChargeState charge)
    {
        byte[] reply = [1, 0xB0, 0, 0, 1, 0, 99, 29, 8, 0, 0, 0, 4, 0, link, power];
        Assert.True(OmniProtocol.TryParseStatus(reply, out var status));
        Assert.Equal(new SteelSeriesStatus(connected, 99, charge), status);
    }

    [Fact]
    public void Skips_short_foreign_and_invalid_reports()
    {
        byte[] reply = new byte[64];
        reply[1] = 0xB0;
        Assert.False(OmniProtocol.TryParseStatus(reply, out _));
        reply[0] = 1;
        Assert.False(OmniProtocol.TryParseStatus(reply[..15], out _));
        reply[14] = 8;
        reply[15] = 8;
        reply[6] = 255;
        Assert.False(OmniProtocol.TryParseStatus(reply, out _));
    }
}
