using System.Runtime.InteropServices;
using BatteryInfo.App.Interop;
using BatteryInfo.Core.Presentation;

namespace BatteryInfo.App.Screens;

/// <summary>A monitor's whole area and work area in physical pixels and its scale (effective DPI / 96).</summary>
internal readonly record struct MonitorArea(PixelRect Bounds, PixelRect Work, double Scale);

/// <summary>Finds the taskbar and the monitors the app's windows go on, for the flyout and the popups alike.</summary>
internal static class ScreenInfo
{
    /// <summary>The taskbar's edge and rectangle (SHAppBarMessage). Without a taskbar (Explorer restarting) it assumes
    /// a bottom taskbar on the monitor under the cursor.</summary>
    public static (TaskbarEdge Edge, PixelRect Bounds) FindTaskbar()
    {
        var data = new NativeMethods.AppBarData { Size = (uint)Marshal.SizeOf<NativeMethods.AppBarData>() };
        if (NativeMethods.SHAppBarMessage(NativeMethods.AbmGetTaskbarPos, ref data) != UIntPtr.Zero && data.Edge <= 3)
        {
            return ((TaskbarEdge)data.Edge, FromNative(data.Bounds));
        }

        NativeMethods.GetCursorPos(out var cursor);
        var monitor = NativeMethods.MonitorFromPoint(cursor, NativeMethods.MonitorDefaultToNearest);
        var info = new NativeMethods.MonitorInfo { Size = (uint)Marshal.SizeOf<NativeMethods.MonitorInfo>() };
        NativeMethods.GetMonitorInfo(monitor, ref info);
        var work = FromNative(info.Work);
        return (TaskbarEdge.Bottom, work with { Top = work.Bottom });
    }

    /// <summary>Where every visible taskbar window is now: the primary monitor's (Shell_TrayWnd) and the other
    /// monitors' (Shell_SecondaryTrayWnd). Unlike SHAppBarMessage's docked rectangle, this follows an auto-hiding
    /// taskbar as it slides in and out: hidden, it is pushed off its monitor but for a strip of a few pixels.</summary>
    public static IReadOnlyList<PixelRect> TaskbarWindows()
    {
        var windows = new List<PixelRect>();
        foreach (var className in (string[])["Shell_TrayWnd", "Shell_SecondaryTrayWnd"])
        {
            var hwnd = IntPtr.Zero;
            while ((hwnd = NativeMethods.FindWindowEx(IntPtr.Zero, hwnd, className, null)) != IntPtr.Zero)
            {
                if (NativeMethods.IsWindowVisible(hwnd) && NativeMethods.GetWindowRect(hwnd, out var rect))
                {
                    windows.Add(FromNative(rect));
                }
            }
        }
        return windows;
    }

    /// <summary>The monitor <paramref name="bounds"/> lies on (the primary one when it lies on none), or null when
    /// Windows cannot describe it.</summary>
    public static MonitorArea? MonitorOf(PixelRect bounds)
    {
        var rect = ToNative(bounds);
        return Describe(NativeMethods.MonitorFromRect(ref rect, NativeMethods.MonitorDefaultToPrimary));
    }

    /// <summary>The monitor under the pointer: the screen the user is looking at.</summary>
    public static MonitorArea? MonitorUnderCursor()
    {
        if (!NativeMethods.GetCursorPos(out var cursor)) return null;
        return Describe(NativeMethods.MonitorFromPoint(cursor, NativeMethods.MonitorDefaultToNearest));
    }

    private static MonitorArea? Describe(IntPtr monitor)
    {
        var info = new NativeMethods.MonitorInfo { Size = (uint)Marshal.SizeOf<NativeMethods.MonitorInfo>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info)) return null;
        var scale = NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MdtEffectiveDpi, out var dpi, out _) == 0 ? dpi / 96.0 : 1.0;
        return new MonitorArea(FromNative(info.Monitor), FromNative(info.Work), scale);
    }

    private static PixelRect FromNative(NativeMethods.Rect r) => new(r.Left, r.Top, r.Right, r.Bottom);

    private static NativeMethods.Rect ToNative(PixelRect r) => new() { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
}
