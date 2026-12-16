using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using BatteryInfo.App.Interop;

namespace BatteryInfo.App.Tray;

/// <summary>A tray balloon without its sound. Status notifications are silent, but a copy with no toast app id
/// (a publish.ps1 build, dotnet run, the demo) shows them as balloons, and NotifyIcon.ShowBalloonTip has no way to
/// ask for NIIF_NOSOUND: without this, every Caps Lock press would chime. So the balloon is sent to the shell
/// directly, for the icon NotifyIcon added, whose window and id only NotifyIcon's private fields know.</summary>
internal static class SilentBalloon
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo? IdField = typeof(NotifyIcon).GetField("_id", Private);
    private static readonly FieldInfo? WindowField = typeof(NotifyIcon).GetField("_window", Private);

    /// <summary>False once a later WinForms renames or retypes the fields, which would bring the sound back.</summary>
    public static bool FieldsFound =>
        IdField?.FieldType == typeof(uint) && WindowField?.FieldType.IsSubclassOf(typeof(NativeWindow)) == true;

    /// <summary>The window and id the shell knows <paramref name="icon"/> by, or null when the fields are gone or the
    /// icon was never shown (NotifyIcon creates its window only then).</summary>
    public static (IntPtr Window, uint Id)? Find(NotifyIcon icon) =>
        IdField?.GetValue(icon) is uint id && WindowField?.GetValue(icon) is NativeWindow { Handle: var window } && window != IntPtr.Zero
            ? (window, id)
            : null;

    /// <summary>Shows an information balloon without sound on a visible <paramref name="icon"/>. False when it could
    /// not, so the caller can fall back to ShowBalloonTip. <paramref name="text"/> must not be empty: empty text
    /// tells the shell to remove the balloon.</summary>
    public static bool TryShow(NotifyIcon icon, string title, string text)
    {
        if (text.Length == 0 || Find(icon) is not { } shellIcon) return false;
        var data = new NativeMethods.NotifyIconData
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.NotifyIconData>(),
            Window = shellIcon.Window,
            Id = shellIcon.Id,
            Flags = NativeMethods.NifInfo,
            Tip = "",
            // The marshaller cuts longer strings to the buffers' 255 and 63 characters.
            Info = text,
            InfoTitle = title,
            InfoFlags = NativeMethods.NiifInfo | NativeMethods.NiifNoSound,
        };
        return NativeMethods.ShellNotifyIcon(NativeMethods.NimModify, ref data);
    }
}
