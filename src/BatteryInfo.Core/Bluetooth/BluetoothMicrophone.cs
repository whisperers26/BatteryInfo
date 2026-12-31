namespace BatteryInfo.Core.Bluetooth;

public sealed record BluetoothMicrophone(Guid Container, string DeviceName, bool InUse)
{
    internal static bool IsHeadset(string bus, uint form)
    {
        const uint headset = 5; // EndpointFormFactor.Headset (mmdeviceapi.h). A paired phone uses Microphone.
        return form == headset && bus.ToUpperInvariant() is "BTHLE" or "BTHHFENUM" or "BTHENUM";
    }

    internal static string DisplayName(string name)
    {
        const string suffix = " Hands-Free";
        if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) name = name[..^suffix.Length];
        return string.IsNullOrWhiteSpace(name) ? "Bluetooth headset" : name;
    }
}
