using System.Runtime.InteropServices;

namespace BatteryInfo.App.Interop;

internal static partial class NativeMethods
{
    public const int GwlExStyle = -20;
    public const long WsExTransparent = 0x00000020;
    public const long WsExToolWindow = 0x00000080;
    public const long WsExAppWindow = 0x00040000;
    public const long WsExNoActivate = 0x08000000;
    public const uint SpiGetMessageDuration = 0x2016;
    public const uint SndAsync = 0x0001;
    public const uint SndNoDefault = 0x0002;
    public const uint SndAlias = 0x00010000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint param, out uint value, uint winIni);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PlaySound(string sound, IntPtr module, uint flags);

    /// <summary>Windows' notification time in seconds (SPI_GETMESSAGEDURATION), or null when it cannot be read.</summary>
    public static uint? MessageDurationSeconds() =>
        SystemParametersInfo(SpiGetMessageDuration, 0, out var seconds, 0) ? seconds : null;
}
