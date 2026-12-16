using System.Runtime.InteropServices;

namespace BatteryInfo.Core.Interop;

internal static class User32
{
    public const int VkCapital = 0x14;

    /// <summary>The low bit is the key's toggle state (Caps Lock on), the high bit whether it is held down. It reads
    /// one key only, so polling it never sees what else is typed, unlike a keyboard hook or raw input.</summary>
    [DllImport("user32.dll")]
    public static extern short GetKeyState(int virtualKey);

    public static bool IsCapsLockOn() => (GetKeyState(VkCapital) & 1) != 0;
}
