using System.Windows;
using System.Windows.Interop;
using BatteryInfo.App.Interop;
using BatteryInfo.Core.Presentation;

namespace BatteryInfo.App.Notifications;

/// <summary>What the app's popup windows share: they never take focus, stay out of the taskbar and Alt+Tab, and are
/// moved in physical pixels.</summary>
internal static class PopupWindowStyle
{
    /// <summary>Makes the window a no-activate tool window (WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW): showing or clicking
    /// it never takes focus from the app the user is typing in. A click-through window (WS_EX_TRANSPARENT) also lets
    /// every click fall through to what is under it; it must be layered (AllowsTransparency) for that.</summary>
    public static void Apply(Window window, bool clickThrough)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GwlExStyle).ToInt64();
        style |= NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow;
        style &= ~NativeMethods.WsExAppWindow;
        if (clickThrough) style |= NativeMethods.WsExTransparent;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GwlExStyle, new IntPtr(style));
    }

    /// <summary>The window's size in physical pixels on a monitor of <paramref name="scale"/>, measured from its
    /// content so it is right before the window is first shown or after its text changed.</summary>
    public static (int Width, int Height) MeasurePixels(Window window, double scale)
    {
        if (window.Content is not UIElement content) return (0, 0);
        // WPF fills Width with the last shown size even for a SizeToContent window. Constraining
        // the next measure to it clips a longer message that replaces the visible one.
        var autoWidth = double.IsNaN(window.Width) || window.SizeToContent is SizeToContent.Width or SizeToContent.WidthAndHeight;
        var width = autoWidth ? double.PositiveInfinity : window.Width;
        content.Measure(new Size(width, double.PositiveInfinity));
        var size = content.DesiredSize;
        var widthDip = autoWidth ? size.Width : window.Width;
        return ((int)Math.Ceiling(widthDip * scale), (int)Math.Ceiling(size.Height * scale));
    }

    /// <summary>Moves the window's top-left corner to <paramref name="position"/>, on top of other windows, without
    /// activating it.</summary>
    public static void MoveTo(Window window, PixelPoint position)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        NativeMethods.SetWindowPos(hwnd, NativeMethods.HwndTopmost, position.X, position.Y, 0, 0,
            NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder);
    }
}
