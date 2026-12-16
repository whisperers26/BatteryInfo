using System.Windows.Forms;
using BatteryInfo.App.Tray;

namespace BatteryInfo.Core.Tests.App;

/// <summary>The icon is never shown, so nothing reaches the notification area.</summary>
public sealed class SilentBalloonTests
{
    [Fact]
    public void Finds_the_NotifyIcon_fields_that_name_the_icon_to_the_shell()
    {
        // Fails when a WinForms update renames NotifyIcon's private fields, which would bring the sound back.
        Assert.True(SilentBalloon.FieldsFound);
    }

    [Fact]
    public void An_icon_never_shown_has_no_window_to_send_to()
    {
        using var icon = new NotifyIcon();

        Assert.Null(SilentBalloon.Find(icon));
        Assert.False(SilentBalloon.TryShow(icon, "", "Caps Lock on"));
    }

    [Fact]
    public void Refuses_empty_text_which_would_remove_the_balloon_instead()
    {
        using var icon = new NotifyIcon();

        Assert.False(SilentBalloon.TryShow(icon, "Caps Lock on", ""));
    }
}
