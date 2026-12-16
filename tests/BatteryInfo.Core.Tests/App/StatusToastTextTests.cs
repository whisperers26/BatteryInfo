using BatteryInfo.Core.Presentation;

namespace BatteryInfo.Core.Tests.App;

public class StatusToastTextTests
{
    [Theory]
    [InlineData(true, "Caps Lock on")]
    [InlineData(false, "Caps Lock off")]
    public void Caps_Lock_says_its_new_state(bool isOn, string title)
    {
        Assert.Equal(title, StatusToastText.CapsLockTitle(isOn));
    }
}
