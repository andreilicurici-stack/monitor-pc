using Avalonia.Platform;
using Avalonia.Styling;

namespace PcMonitor;

/// <summary>Follows the system's light or dark look and its accent colour.</summary>
public static class Theme
{
    private static (bool Dark, Color Accent)? _current;

    /// <summary>Re-reads the system settings and recolours the app if they changed.</summary>
    public static void Refresh()
    {
        var app = Application.Current!;
        var system = app.PlatformSettings?.GetColorValues();
        bool dark = Settings.Current.Theme switch
        { "dark" => true, "light" => false, _ => system?.ThemeVariant == PlatformThemeVariant.Dark };
        var next = (dark, system?.AccentColor1 ?? Palette.Rgb(0x257DE0));
        if (next == _current) return;
        _current = next;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Palette.Set(dark);
        Palette.SetAccent(next.Item2);
        foreach (var (key, brush) in new[]
        {
            ("Raised", Ui.Raised), ("Border", Ui.Border), ("Text", Ui.Text), ("Muted", Ui.Muted), ("Accent", Ui.Accent), ("OnAccent", Ui.OnAccent),
        })
            app.Resources[key] = brush;
    }
}
