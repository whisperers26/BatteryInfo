using BatteryInfo.Core.Bluetooth;
using BatteryInfo.Core.Model;
using BatteryInfo.Core.Vendors.Sony;
using static BatteryInfo.Core.Tests.Vendors.Sony.SonyBatteryLayoutTests;

namespace BatteryInfo.Core.Tests.Vendors.Sony;

public class WindowsSonyBluetoothTests
{
    // Service node ids seen on the owner's PC (docs/protocols/sony.md §1).
    private static readonly string[] ServiceNodes =
    [
        @"BTHLEDEVICE\{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&02054C_PID&0F86_REV&0205_C8FC2DE12A72\C&3B7709F4&0&0031",
        @"BTHLEDEVICE\{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&02054C_PID&0F86_REV&0205_581862BA4966\C&80B37D2&0&0031",
        @"BTHLEDEVICE\{00001850-0000-1000-8000-00805F9B34FB}_DEV_VID&02054C_PID&0F86_REV&0205_581862BA4966\C&80B37D2&0&1200",
        @"BTHLEDevice\{0000180a-0000-1000-8000-00805f9b34fb}_Dev_VID&02054c_PID&0f86_REV&0205_c8fc2de12a72\c&3b7709f4&0&0080",
        // Another vendor (Logitech, source 2) and a malformed id.
        @"BTHLEDEVICE\{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&02046D_PID&B023_REV&0013_D1E2F3A4B5C6\C&1&0031",
        @"BTHLEDEVICE\{0000180F-0000-1000-8000-00805F9B34FB}_DEV_VID&02054C_PID&0F86_REV&0205_XYZ\C&1&0031",
    ];

    [Fact]
    public void Sony_addresses_come_from_service_nodes_once_each()
    {
        Assert.Equal([RightAddress, LeftAddress], WindowsLeBatteryNodes.Addresses(ServiceNodes, WindowsSonyBluetooth.SonyVendorMarker));
    }

    [Fact]
    public void A_bud_node_is_found_by_its_address()
    {
        string[] nodes =
        [
            @"BTHLE\DEV_D1E2F3A4B5C6\B&44EB812&0&D1E2F3A4B5C6",
            @"BTHLE\DEV_C8FC2DE12A72\B&44EB812&0&C8FC2DE12A72",
        ];

        Assert.Equal(nodes[1], WindowsLeBatteryNodes.DeviceNode(nodes, LeftAddress));
        Assert.Null(WindowsLeBatteryNodes.DeviceNode(nodes, RightAddress));
    }

    [Fact]
    public void Two_buds_are_earbuds_named_from_the_first_non_empty_name()
    {
        var device = WindowsSonyBluetooth.Device("C", ["", "WF-1000XM6"], [Right(96), Left(99)]);

        Assert.Equal("WF-1000XM6", device.Name);
        Assert.Equal(DeviceKind.Earbuds, device.Kind);
    }

    [Fact]
    public void One_node_is_a_headset_with_a_fallback_name()
    {
        var device = WindowsSonyBluetooth.Device("C", [""], [Right(50)]);

        Assert.Equal("Sony earbuds", device.Name);
        Assert.Equal(DeviceKind.Headset, device.Kind);
    }
}
