using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using BatteryInfo.Core.Notifications;

namespace BatteryInfo.App.Notifications;

/// <summary>Draws one <see cref="Alert"/>: a card with the app's icon, a title, the text and a close button. It never
/// takes focus, but it can be clicked: the pointer over it holds its countdown, a click on it raises
/// <see cref="Clicked"/>, and the close button closes it. All timing is the model's; this window only follows its
/// phase, fading out over the model's fade time, and closes itself once the alert is hidden.</summary>
internal partial class AlertWindow : Window
{
    private static readonly Uri IconUri = new("pack://application:,,,/BatteryInfo.ico");
    private bool _closed;

    public AlertWindow(Alert alert)
    {
        InitializeComponent();
        Alert = alert;
        TitleText.Text = alert.Message.Title;
        BodyText.Text = alert.Message.Text;
        SourceInitialized += (_, _) => PopupWindowStyle.Apply(this, clickThrough: false);
        Loaded += (_, _) => LoadIcon();
        DpiChanged += (_, _) => LoadIcon();
        Card.MouseEnter += (_, _) => alert.Pause();
        Card.MouseLeave += (_, _) => alert.Resume();
        Card.MouseLeftButtonUp += OnCardClicked;
        CloseButton.Click += (_, _) => alert.Close();
        Closed += (_, _) => _closed = true;
        alert.Changed += (_, _) => Render();
    }

    public Alert Alert { get; }

    /// <summary>The card itself was clicked (not its close button).</summary>
    public event EventHandler? Clicked;

    /// <summary>Closes the window unless it already closed (on exit, or once its alert is hidden).</summary>
    public void CloseNow()
    {
        if (!_closed) Close();
    }

    private void OnCardClicked(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && IsInCloseButton(source)) return;
        e.Handled = true;
        Clicked?.Invoke(this, EventArgs.Empty);
    }

    private bool IsInCloseButton(DependencyObject source)
    {
        for (var element = source; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (element == CloseButton) return true;
        }
        return false;
    }

    private void Render()
    {
        switch (Alert.Phase)
        {
            case PopupPhase.Visible:
                BeginAnimation(OpacityProperty, null);
                Opacity = 1;
                break;
            case PopupPhase.Fading:
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, new Duration(Alert.FadeDuration)));
                break;
            default:
                CloseNow();
                break;
        }
    }

    // The icon file holds 16 to 256 px frames: take the smallest that fills 16 DIPs at this scale, so it is never
    // scaled up.
    private void LoadIcon()
    {
        try
        {
            var pixels = 16 * VisualTreeHelper.GetDpi(this).DpiScaleX;
            var decoder = BitmapDecoder.Create(IconUri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            AppIcon.Source = decoder.Frames.Where(f => f.PixelWidth >= pixels).MinBy(f => f.PixelWidth)
                ?? decoder.Frames.MaxBy(f => f.PixelWidth);
        }
        catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException)
        {
            AppIcon.Source = null;
        }
    }
}
