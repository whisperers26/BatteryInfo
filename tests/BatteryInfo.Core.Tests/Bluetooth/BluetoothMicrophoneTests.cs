using BatteryInfo.Core.Bluetooth;

namespace BatteryInfo.Core.Tests.Bluetooth;

public class BluetoothMicrophoneTests
{
    [Theory]
    [InlineData("BTHLE", 5, true)]
    [InlineData("bthhfenum", 5, true)]
    [InlineData("BTHENUM", 5, true)]
    [InlineData("BTHHFENUM", 4, false)] // paired phone
    [InlineData("BTHENUM", 4, false)]
    [InlineData("USB", 5, false)]
    [InlineData("HDAUDIO", 4, false)]
    public void Only_Bluetooth_headset_capture_endpoints_qualify(string bus, uint form, bool expected)
    {
        Assert.Equal(expected, BluetoothMicrophone.IsHeadset(bus, form));
    }

    [Theory]
    [InlineData("David's Buds On", "David's Buds On")]
    [InlineData("HUAWEI FreeClip 2 Hands-Free", "HUAWEI FreeClip 2")]
    [InlineData("Hands-Free Buds", "Hands-Free Buds")]
    [InlineData("", "Bluetooth headset")]
    public void Uses_the_device_name_without_a_Windows_profile_suffix(string name, string expected)
    {
        Assert.Equal(expected, BluetoothMicrophone.DisplayName(name));
    }

    [Theory]
    [InlineData(new int[] { }, false)]
    [InlineData(new[] { 0, 2 }, false)]
    [InlineData(new[] { 0, 1, 2 }, true)]
    [InlineData(new[] { 1, 1 }, true)]
    public void Only_a_running_capture_session_counts_as_mic_use(int[] states, bool expected)
    {
        Assert.Equal(expected, WindowsBluetoothMicrophones.InUse(states));
    }
}
