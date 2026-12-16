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
