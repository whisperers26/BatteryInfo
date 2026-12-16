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
}
