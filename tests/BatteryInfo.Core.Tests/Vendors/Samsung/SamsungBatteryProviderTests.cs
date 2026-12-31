using BatteryInfo.Core.Bluetooth;
using BatteryInfo.Core.Model;
using BatteryInfo.Core.Vendors.Samsung;

namespace BatteryInfo.Core.Tests.Vendors.Samsung;

public class SamsungBatteryProviderTests
{
    private static readonly LeBatteryNode Pair = new("C", "David's Buds On", 0x2C4D7982A739, true, 96, 0);

    [Fact]
    public void Four_battery_services_identify_one_pair_and_ignore_other_products()
    {
        const string prefix = @"BTHLEDEVICE\{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&010075_PID&A013_REV&0100_";
        var nodes = new[] { "0041", "0046", "004B", "0050" }
            .Select(handle => prefix + @"2C4D7982A739\C&192EA45&5&" + handle)
            .Append(prefix.Replace("A013", "B014") + @"112233445566\C&2")
            .Append(prefix.Replace("010075", "02054C") + @"112233445566\C&3");

        Assert.Equal([Pair.Address], WindowsLeBatteryNodes.Addresses(nodes, SamsungBatteryProvider.ServiceMarker));
    }

    [Fact]
    public async Task Shows_one_windows_level_under_the_paired_name_and_skips_disconnected_devices()
    {
        using var provider = new SamsungBatteryProvider(() => [Pair, Pair with { Container = "D", Connected = false }]);
        var reading = Assert.Single(await provider.PollAsync(default));
        Assert.Equal("samsung:C", reading.DeviceId);
        Assert.Equal("David's Buds On", reading.Name);
        Assert.Equal(DeviceKind.Earbuds, reading.Kind);
        Assert.Equal(DeviceStatus.Online, reading.Status);
        Assert.Equal(new BatteryComponent("", 96, ChargeState.Unknown), Assert.Single(reading.Components));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(255)]
    public async Task Missing_or_invalid_level_has_no_battery(int? level)
    {
        using var provider = new SamsungBatteryProvider(() => [Pair with { Percent = level }]);
        var reading = Assert.Single(await provider.PollAsync(default));
        Assert.Empty(reading.Components);
        Assert.NotNull(reading.Detail);
    }

    [Fact]
    public async Task A_windows_error_does_not_escape_the_poll()
    {
        using var provider = new SamsungBatteryProvider(() => throw new InvalidOperationException());
        Assert.Empty(await provider.PollAsync(default));
    }
}
