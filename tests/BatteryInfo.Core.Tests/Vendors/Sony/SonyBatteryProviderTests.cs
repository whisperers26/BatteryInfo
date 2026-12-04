using BatteryInfo.Core.Model;
using BatteryInfo.Core.Tests.Fakes;
using BatteryInfo.Core.Vendors.Sony;
using static BatteryInfo.Core.Tests.Vendors.Sony.SonyBatteryLayoutTests;

namespace BatteryInfo.Core.Tests.Vendors.Sony;

public class SonyBatteryProviderTests
{
    private const string Container = "AC002F4A-5DF2-5F20-9384-7BB97011E93D";

    private readonly ManualTimeProvider _time = new();
    private readonly FakeSonyBluetooth _bluetooth = new();

    private SonyBatteryProvider CreateProvider() => new(_bluetooth, _time);

    private void Pair(params SonyBud[] buds) =>
        _bluetooth.Devices.Add(new SonyDevice(Container, "WF-1000XM6", DeviceKind.Earbuds, buds));

    private async Task<IReadOnlyList<DeviceReading>> Poll()
    {
        using var provider = CreateProvider();
        return await provider.PollAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Connected_buds_report_left_and_right_from_windows()
    {
        Pair(Right(96), Left(100));

        var reading = Assert.Single(await Poll());

        Assert.Equal("sony:" + Container, reading.DeviceId);
        Assert.Equal("Sony", reading.Vendor);
        Assert.Equal("WF-1000XM6", reading.Name);
        Assert.Equal(DeviceKind.Earbuds, reading.Kind);
        Assert.Equal(DeviceStatus.Online, reading.Status);
        Assert.Equal(SonyBatteryProvider.GattSource, reading.Source);
        Assert.False(reading.Approximate);
        Assert.Equal(_time.GetUtcNow(), reading.Timestamp);
        Assert.Equal([("Left", 100), ("Right", 96)], reading.Components.Select(c => (c.Name, c.Percent ?? -1)));
    }

    [Fact]
    public async Task Buds_with_no_bud_connected_give_no_reading()
    {
        // Both in the case: the store shows them as not connected with their last real value.
        Pair(Right(96, connected: false), Left(100, connected: false));

        Assert.Empty(await Poll());
    }

    [Fact]
    public async Task One_bud_in_the_case_still_reports_the_other()
    {
        Pair(Right(96), Left(100, connected: false));

        var reading = Assert.Single(await Poll());

        Assert.Equal(DeviceStatus.Online, reading.Status);
        Assert.Equal([null, 96], reading.Components.Select(c => c.Percent));
    }

    [Fact]
    public async Task Connected_buds_without_any_value_are_shown_waiting()
    {
        Pair(Right(null), Left(null));

        var reading = Assert.Single(await Poll());

        Assert.Equal(DeviceStatus.Asleep, reading.Status);
        Assert.False(reading.HasBattery);
        Assert.Equal("Windows has no battery value for it yet", reading.Detail);
    }

    [Fact]
    public async Task A_failed_listing_gives_no_readings()
    {
        _bluetooth.FindError = new InvalidOperationException("cfgmgr32 failed");

        Assert.Empty(await Poll());
    }

    [Fact]
    public async Task A_connection_change_asks_for_an_early_poll()
    {
        using var provider = CreateProvider();
        var raised = 0;
        provider.RefreshRequested += (_, _) => raised++;

        _bluetooth.RaiseConnectionChanged();

        Assert.Equal(1, raised);
    }

    [Fact]
    public void Dispose_unsubscribes_and_disposes_the_bluetooth_side()
    {
        var provider = CreateProvider();

        provider.Dispose();

        Assert.False(_bluetooth.HasConnectionListeners);
        Assert.True(_bluetooth.Disposed);
    }

    [Fact]
    public async Task Poll_honours_cancellation()
    {
        Pair(Right(96), Left(100));
        using var provider = CreateProvider();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.PollAsync(new CancellationToken(true)));
    }
}

/// <summary>A fake Bluetooth side: the Sony devices Windows knows, as the provider would read them.</summary>
internal sealed class FakeSonyBluetooth : ISonyBluetooth
{
    public List<SonyDevice> Devices { get; } = [];

    public Exception? FindError { get; set; }

    public bool Disposed { get; private set; }

    public bool HasConnectionListeners => ConnectionChanged is not null;

    public event EventHandler? ConnectionChanged;

    public void RaiseConnectionChanged() => ConnectionChanged?.Invoke(this, EventArgs.Empty);

    public IReadOnlyList<SonyDevice> FindPaired() => FindError is null ? Devices.ToList() : throw FindError;

    public void Dispose() => Disposed = true;
}
