using BatteryInfo.App.Tray;
using BatteryInfo.Core.Presentation;

namespace BatteryInfo.Core.Tests.App;

/// <summary>Without an app id (dotnet run, the demo, a publish.ps1 build) every toast falls back to a tray balloon,
/// which these check without touching WinRT.</summary>
public sealed class ToastSenderTests
{
    private readonly List<(string Title, string Text)> _warnings = [];
    private readonly List<(string Title, string Text)> _infos = [];

    private ToastSender Sender() =>
        new(appUserModelId: null, (title, text) => _warnings.Add((title, text)), (title, text) => _infos.Add((title, text)));

    [Fact]
    public void A_title_only_status_puts_its_title_in_the_balloon_body()
    {
        // WinForms throws for a balloon with empty text, so the title cannot stay in the title.
        Sender().ShowStatus(StatusToastText.CapsLockTag, "Caps Lock on");

        Assert.Equal([("", "Caps Lock on")], _infos);
        Assert.Empty(_warnings);
    }

    [Fact]
    public void A_status_with_text_keeps_its_title_and_text()
    {
        Sender().ShowStatus("dpi", "DPI 1600", "Logitech PRO X2");

        Assert.Equal([("DPI 1600", "Logitech PRO X2")], _infos);
        Assert.Empty(_warnings);
    }

    [Fact]
    public void An_alert_still_uses_the_warning_balloon()
    {
        Sender().Show("Mouse battery low", "15 %");

        Assert.Equal([("Mouse battery low", "15 %")], _warnings);
        Assert.Empty(_infos);
    }
}
