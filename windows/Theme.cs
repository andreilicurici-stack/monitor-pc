using System.Windows;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Win32;

namespace PcMonitor;

/// <summary>Follows the Windows app mode (light or dark), accent colour and contrast themes.</summary>
public static class Theme
{
    private sealed record State(bool Dark, Color Accent, bool HighContrast);
    private static State? _current;

    public static bool IsDark => _current?.Dark ?? false;

    /// <summary>Re-reads the Windows settings and recolours the app if they changed. Returns true if they did.</summary>
    /// <remarks>Called on every sensor refresh, because an elevated window may not receive the Windows change message.</remarks>
    public static bool Refresh()
    {
        var next = Read();
        if (next == _current) return false;
        _current = next;
        Apply(next);
        return true;
    }

    /// <summary>Windows draws the title bar, so it has to be told which mode to use.</summary>
    public static void ApplyTitleBar(Window window)
    {
        int dark = IsDark ? 1 : 0;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static State Read()
    {
        const string personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        bool dark = Settings.Current.Theme switch
        { "dark" => true, "light" => false, _ => Registry.GetValue(personalize, "AppsUseLightTheme", 1) is 0 };
        // Stored as 0xAABBGGRR.
        var accent = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int abgr
            ? Color.FromRgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16))
            : Color.FromRgb(0x25, 0x7D, 0xE0);
        return SystemParameters.HighContrast
            ? new State(Palette.Contrast(SystemColors.WindowColor, Colors.White) > 4.5, SystemColors.HighlightColor, true)
            : new State(dark, accent, false);
    }

    private static void Apply(State s)
    {
        if (s.HighContrast)
        {
            var (back, fore) = (SystemColors.WindowColor, SystemColors.WindowTextColor);
            Palette.Set(back, back, back, fore, fore, fore, fore, fore);
        }
        else Palette.Set(s.Dark);
        Palette.SetAccent(s.Accent);

        var resources = Application.Current.Resources;
        foreach (var (key, brush) in new[]
        {
            ("Card", Ui.Card), ("Raised", Ui.Raised), ("Border", Ui.Border), ("Text", Ui.Text),
            ("Muted", Ui.Muted), ("Accent", Ui.Accent), ("OnAccent", Ui.OnAccent),
        })
            resources[key] = new SolidColorBrush(brush.Color); // a copy: WPF freezes application resources
    }
}
