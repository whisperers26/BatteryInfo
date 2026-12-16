namespace BatteryInfo.Core.Presentation;

/// <summary>Where the app's own popups go, in physical pixels: the status popup centred near the bottom of a
/// monitor, like the Windows 11 volume flyout, and the alert cards stacked in the notification-area corner, like
/// Windows' own notifications.</summary>
public static class PopupPlacement
{
    /// <param name="workArea">The work area of the monitor the popup goes on (the one under the pointer).</param>
    /// <returns>The popup's top-left corner, <paramref name="margin"/> above the work area's bottom.</returns>
    public static PixelPoint BottomCentre(PixelRect workArea, int width, int height, int margin) =>
        new(workArea.Left + (workArea.Width - width) / 2, Math.Max(workArea.Top, workArea.Bottom - height - margin));

    /// <summary>The part of a monitor's work area the status popup may use: the work area, with its bottom raised to
    /// the top of the part of a bottom taskbar that is on screen now. An auto-hiding taskbar is in the work area, so this
    /// keeps the popup clear of it whether it is hidden (a strip of a few pixels), shown, or sliding in between.</summary>
    /// <param name="monitor">The whole monitor.</param>
    /// <param name="workArea">The monitor's work area.</param>
    /// <param name="taskbarWindows">The window rectangles of every taskbar (one per monitor that has one). Only one
    /// that is wider than tall and reaches this monitor's bottom edge counts; taskbars of other monitors and on other
    /// edges are left out.</param>
    public static PixelRect ClearOfTaskbar(PixelRect monitor, PixelRect workArea, IReadOnlyList<PixelRect> taskbarWindows)
    {
        var bottom = workArea.Bottom;
        foreach (var window in taskbarWindows)
        {
            if (window.Width < window.Height) continue;
            var overlapsHorizontally = Math.Max(window.Left, monitor.Left) < Math.Min(window.Right, monitor.Right);
            var top = Math.Max(window.Top, monitor.Top);
            var reachesBottom = top < monitor.Bottom && window.Bottom >= monitor.Bottom;
            if (overlapsHorizontally && reachesBottom) bottom = Math.Min(bottom, top);
        }
        return workArea with { Bottom = Math.Max(workArea.Top, bottom) };
    }

    /// <param name="sizes">The cards' sizes, newest first.</param>
    /// <param name="gap">The space between two cards.</param>
    /// <returns>Each card's top-left corner, in the order of <paramref name="sizes"/>. The newest goes where the
    /// flyout would (<see cref="FlyoutPlacement.Place"/>), next to the taskbar; older ones line up away from it.</returns>
    public static IReadOnlyList<PixelPoint> Stack(TaskbarEdge edge, PixelRect taskbar, PixelRect workArea,
        IReadOnlyList<(int Width, int Height)> sizes, int margin, int gap)
    {
        var positions = new List<PixelPoint>(sizes.Count);
        for (var i = 0; i < sizes.Count; i++)
        {
            var (width, height) = sizes[i];
            var corner = FlyoutPlacement.Place(edge, taskbar, workArea, width, height, margin);
            if (i == 0)
            {
                positions.Add(corner);
                continue;
            }
            var previous = positions[i - 1];
            var y = edge == TaskbarEdge.Top ? previous.Y + sizes[i - 1].Height + gap : previous.Y - gap - height;
            positions.Add(corner with { Y = y });
        }
        return positions;
    }
}
