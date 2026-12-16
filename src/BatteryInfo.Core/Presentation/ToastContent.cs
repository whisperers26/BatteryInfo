using System.Xml.Linq;

namespace BatteryInfo.Core.Presentation;

/// <summary>The XML of a Windows toast: a title line and an optional body, which may hold several lines.</summary>
public static class ToastContent
{
    /// <param name="title">The first, bold line.</param>
    /// <param name="text">The body; null for a toast that is only its title, such as "Caps Lock on".</param>
    /// <param name="silent">Plays no sound: for status toasts that follow the user's own key presses, where a sound
    /// each time would be noise.</param>
    public static string Build(string title, string? text = null, bool silent = false) =>
        new XElement("toast",
            new XElement("visual",
                new XElement("binding", new XAttribute("template", "ToastGeneric"),
                    new XElement("text", title),
                    text is null ? null : new XElement("text", text))),
            silent ? new XElement("audio", new XAttribute("silent", "true")) : null).ToString(SaveOptions.DisableFormatting);
}
