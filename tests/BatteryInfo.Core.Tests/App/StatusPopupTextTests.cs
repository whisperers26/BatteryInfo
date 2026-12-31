using BatteryInfo.Core.Presentation;

namespace BatteryInfo.Core.Tests.App;

public class StatusPopupTextTests
{
    [Theory]
    [InlineData(true, "Caps Lock on")]
    [InlineData(false, "Caps Lock off")]
    public void Caps_Lock_says_its_new_state(bool isOn, string title)
    {
        Assert.Equal(title, StatusPopupText.CapsLockTitle(isOn));
    }

    [Theory]
    [InlineData(1600, 1600, "1600 DPI")]
    [InlineData(800, 800, "800 DPI")]
    [InlineData(26000, 26000, "26000 DPI")]
    [InlineData(1600, 800, "1600 \u00D7 800 DPI")]
    public void Dpi_says_the_new_dpi_and_both_axes_only_when_they_differ(int dpiX, int dpiY, string title)
    {
        Assert.Equal(title, StatusPopupText.DpiTitle(dpiX, dpiY));
    }

    [Theory]
    [InlineData(true, "Earbuds mic in use")]
    [InlineData(false, "Earbuds mic no longer in use")]
    public void Mic_popup_describes_use_even_when_playback_stays_stereo(bool inUse, string expected)
    {
        Assert.Equal(expected, StatusPopupText.MicrophoneTitle(inUse));
    }
}
