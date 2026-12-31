using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using BatteryInfo.App.Screens;
using BatteryInfo.Core.Notifications;
using BatteryInfo.Core.Presentation;

namespace BatteryInfo.App.Notifications;

/// <summary>Draws the <see cref="StatusPopup"/>: a small card centred near the bottom of the monitor under the pointer,
/// like the Windows 11 volume flyout, above the taskbar when it is on screen. It never takes focus and every click goes
/// through it. All timing is the model's; this window only follows its phase, fading out over the model's fade time,
/// and while it shows it watches the taskbar so it rises when an auto-hiding taskbar slides in and drops when it hides.</summary>
internal partial class StatusPopupWindow : Window
{
    /// <summary>The gap between the card and the bottom of the work area or the taskbar, in DIPs.</summary>
    private const double GapDip = 24;

    /// <summary>The transparent margin around the card that holds its shadow (the Border's Margin in the XAML).</summary>
    private const double ShadowDip = 12;

    /// <summary>How often the taskbar is looked at while the card shows: often enough to follow it as it slides.</summary>
    private static readonly TimeSpan TaskbarWatchInterval = TimeSpan.FromMilliseconds(50);

    private readonly StatusPopup _popup;
    private MonitorArea? _monitor;

    /// <summary>The part of the monitor's work area the card goes in: clear of the taskbar as it was last seen.</summary>
    private PixelRect _area;

    /// <summary>Runs only while the card shows, fading included.</summary>
    private readonly DispatcherTimer _taskbarWatch;

    public StatusPopupWindow(StatusPopup popup)
    {
        InitializeComponent();
        _popup = popup;
        SourceInitialized += (_, _) => PopupWindowStyle.Apply(this, clickThrough: true);
        // A longer title, or a move to a monitor with another scale, changes the size: centre it again.
        SizeChanged += (_, _) => Reposition();
        DpiChanged += (_, _) => Reposition();
        popup.Changed += (_, _) => Render();
        _taskbarWatch = new DispatcherTimer { Interval = TaskbarWatchInterval };
        _taskbarWatch.Tick += (_, _) => FollowTaskbar();
    }

    private void Render()
    {
        switch (_popup.Phase)
        {
            case PopupPhase.Visible:
                ShowMessage();
                break;
            case PopupPhase.Fading:
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, new Duration(_popup.FadeDuration)));
                break;
            default:
                _taskbarWatch.Stop();
                BeginAnimation(OpacityProperty, null);
                Hide();
                break;
        }
    }

    // Every message is drawn at once at full opacity, even mid-fade, and goes to the monitor the pointer is on now.
    private void ShowMessage()
    {
        if (_popup.Message is not { } message) return;
        // Segoe Fluent Icons: Mouse, Microphone, KeyboardClassic.
        Glyph.Text = message.Icon switch
        {
            StatusIcon.Mouse => "\uE962",
            StatusIcon.Microphone => "\uE720",
            _ => "\uE765",
        };
        TitleText.Text = message.Title;
        DetailText.Text = message.Text ?? "";
        DetailText.Visibility = message.Text is null ? Visibility.Collapsed : Visibility.Visible;
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        _monitor = ScreenInfo.MonitorUnderCursor();
        if (_monitor is { } monitor) _area = AreaClearOfTaskbar(monitor);
        new WindowInteropHelper(this).EnsureHandle();
        Reposition();
        if (!IsVisible) Show();
        Reposition();
        if (!_taskbarWatch.IsEnabled) _taskbarWatch.Start();
    }

    private void Reposition()
    {
        if (_monitor is not { } monitor || _popup.Phase == PopupPhase.Hidden) return;
        var (width, height) = PopupWindowStyle.MeasurePixels(this, monitor.Scale);
        var position = PopupPlacement.BottomCentre(_area, width, height, (int)Math.Round((GapDip - ShadowDip) * monitor.Scale));
        PopupWindowStyle.MoveTo(this, position);
    }

    // Moves the card only when the taskbar moved; the move keeps it topmost and never activates it.
    private void FollowTaskbar()
    {
        if (_monitor is not { } monitor || _popup.Phase == PopupPhase.Hidden)
        {
            _taskbarWatch.Stop();
            return;
        }
        var area = AreaClearOfTaskbar(monitor);
        if (area == _area) return;
        _area = area;
        Reposition();
    }

    private static PixelRect AreaClearOfTaskbar(MonitorArea monitor) =>
        PopupPlacement.ClearOfTaskbar(monitor.Bounds, monitor.Work, ScreenInfo.TaskbarWindows());
}
