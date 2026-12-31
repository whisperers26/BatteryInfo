using BatteryInfo.App.ViewModels;
using BatteryInfo.Core.Settings;
using BatteryInfo.Core.Tests.Fakes;

namespace BatteryInfo.Core.Tests.App;

public class FlyoutSettingsTests
{
    private static FlyoutViewModel Flyout() => new(new FakeFlyoutServices(), new AppSettings());

    [Fact]
    public void Settings_start_collapsed()
    {
        Assert.False(Flyout().SettingsExpanded);
    }

    [Fact]
    public void Settings_button_toggles_them()
    {
        var flyout = Flyout();

        flyout.ToggleSettingsCommand.Execute(null);
        Assert.True(flyout.SettingsExpanded);

        flyout.ToggleSettingsCommand.Execute(null);
        Assert.False(flyout.SettingsExpanded);
    }

    [Fact]
    public void Closing_the_flyout_collapses_the_settings()
    {
        var flyout = Flyout();
        flyout.IsOpen = true;
        flyout.ToggleSettingsCommand.Execute(null);

        flyout.IsOpen = false;
        flyout.IsOpen = true;

        Assert.False(flyout.SettingsExpanded);
    }

    [Fact]
    public void The_update_alert_opens_the_settings_and_a_second_one_keeps_them_open()
    {
        var flyout = Flyout();
        flyout.IsOpen = true;

        flyout.ShowSettings();
        flyout.ShowSettings();

        Assert.True(flyout.SettingsExpanded);
    }

    [Fact]
    public void Expanding_notifies_the_view()
    {
        var flyout = Flyout();
        var changed = new List<string?>();
        flyout.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        flyout.ToggleSettingsCommand.Execute(null);

        Assert.Contains(nameof(FlyoutViewModel.SettingsExpanded), changed);
    }

    [Fact]
    public void The_tray_level_switch_starts_from_the_settings_and_saves_changes()
    {
        var services = new FakeFlyoutServices();
        var flyout = new FlyoutViewModel(services, new AppSettings(TrayShowsLevel: true));
        Assert.True(flyout.TrayShowsLevel);

        flyout.TrayShowsLevel = false;

        Assert.False(services.TrayShowsLevel);
    }

    [Fact]
    public void The_caps_lock_switch_starts_from_the_settings_and_saves_changes()
    {
        var services = new FakeFlyoutServices();
        var flyout = new FlyoutViewModel(services, new AppSettings(CapsLockNotifications: false));
        Assert.False(flyout.CapsLockNotifications);

        flyout.CapsLockNotifications = true;

        Assert.True(services.CapsLockNotifications);
    }

    [Fact]
    public void The_dpi_switch_starts_from_the_settings_and_saves_changes()
    {
        var services = new FakeFlyoutServices();
        var flyout = new FlyoutViewModel(services, new AppSettings(DpiNotifications: false));
        Assert.False(flyout.DpiNotifications);

        flyout.DpiNotifications = true;

        Assert.True(services.DpiNotifications);
    }

    [Fact]
    public void The_Bluetooth_mic_switch_starts_from_settings_and_saves_changes_independently()
    {
        var services = new FakeFlyoutServices();
        var flyout = new FlyoutViewModel(services, new AppSettings(BluetoothMicNotifications: true));
        Assert.True(flyout.BluetoothMicNotifications);

        flyout.BluetoothMicNotifications = false;

        Assert.False(services.BluetoothMicNotifications);
        Assert.Null(services.CapsLockNotifications);
        Assert.Null(services.DpiNotifications);
    }
}
