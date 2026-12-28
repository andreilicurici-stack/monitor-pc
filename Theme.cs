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
            ? new State(Contrast(SystemColors.WindowColor, Colors.White) > 4.5, SystemColors.HighlightColor, true)
            : new State(dark, accent, false);
    }

    private static void Apply(State s)
    {
        if (s.HighContrast)
        {
            var (back, fore) = (SystemColors.WindowColor, SystemColors.WindowTextColor);
            Set(back, back, back, fore, fore, fore, fore, fore);
        }
        else if (s.Dark)
            Set(Hex("#111111"), Hex("#191919"), Hex("#262626"), Hex("#333333"), Hex("#EFEFEF"), Hex("#9C9C9C"), Hex("#FBB315"), Hex("#F0716F"));
        else
            Set(Hex("#F3F3F3"), Hex("#FFFFFF"), Hex("#EAEAEA"), Hex("#D9D9D9"), Hex("#191919"), Hex("#5F5F5F"), Hex("#8A5A00"), Hex("#B3261E"));

        // A very dark or very pale accent would vanish against the cards, so move it until it reads.
        var accent = Readable(s.Accent, Ui.Card.Color, Ui.Text.Color);
        Ui.Accent.Color = accent;
        Ui.AccentFill.Color = Color.FromArgb(28, accent.R, accent.G, accent.B);
        Ui.OnAccent.Color = Contrast(accent, Colors.White) >= Contrast(accent, Colors.Black) ? Colors.White : Colors.Black;

        var resources = Application.Current.Resources;
        foreach (var (key, brush) in new[]
        {
            ("Card", Ui.Card), ("Raised", Ui.Raised), ("Border", Ui.Border), ("Text", Ui.Text),
            ("Muted", Ui.Muted), ("Accent", Ui.Accent), ("OnAccent", Ui.OnAccent),
        })
            resources[key] = new SolidColorBrush(brush.Color); // a copy: WPF freezes application resources
    }

    private static void Set(Color page, Color card, Color raised, Color border, Color text, Color muted, Color warning, Color critical)
    {
        (Ui.Page.Color, Ui.Card.Color, Ui.Raised.Color, Ui.Border.Color) = (page, card, raised, border);
        (Ui.Text.Color, Ui.Muted.Color, Ui.Warning.Color, Ui.Critical.Color) = (text, muted, warning, critical);
    }

    private static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Color Readable(Color c, Color background, Color toward)
    {
        for (int i = 0; i < 20 && Contrast(c, background) < 3; i++)
        {
            byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * .1);
            c = Color.FromRgb(Mix(c.R, toward.R), Mix(c.G, toward.G), Mix(c.B, toward.B));
        }
        return c;
    }

    private static double Contrast(Color a, Color b)
    {
        static double Linear(byte v) => v / 255.0 is var x && x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4);
        static double Luminance(Color c) => .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
}
