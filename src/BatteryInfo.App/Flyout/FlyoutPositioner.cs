using System.Windows;
using System.Windows.Interop;
using BatteryInfo.App.Interop;
using BatteryInfo.App.Screens;
using BatteryInfo.Core.Presentation;

namespace BatteryInfo.App.Flyout;

/// <summary>Puts the flyout next to the notification area: finds the taskbar, its monitor's work area and DPI, and
/// moves the window there in physical pixels.</summary>
internal static class FlyoutPositioner
{
    private const double MarginDip = 12;

    public static void Position(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        var (edge, taskbar) = ScreenInfo.FindTaskbar();
        if (ScreenInfo.MonitorOf(taskbar) is not { } monitor) return;
        var (_, work, scale) = monitor;

        // WPF sizes are in DIPs of the monitor the window ends up on.
        window.MaxHeight = Math.Max(200, work.Height / scale - 2 * MarginDip);
        var heightDip = window.IsVisible ? window.ActualHeight : MeasureHeight(window);
        var position = FlyoutPlacement.Place(edge, taskbar, work,
            (int)Math.Ceiling(window.Width * scale), (int)Math.Ceiling(heightDip * scale), (int)Math.Round(MarginDip * scale));
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HwndTopmost, position.X, position.Y, 0, 0,
            NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder);
    }

    private static double MeasureHeight(Window window)
    {
        if (window.Content is not UIElement content) return window.MinHeight;
        content.Measure(new Size(window.Width, double.PositiveInfinity));
        return Math.Min(content.DesiredSize.Height, window.MaxHeight);
    }
}
