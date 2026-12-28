namespace PcMonitor;

/// <summary>The colours of the light and the dark look, and the fitting of the system's accent colour to them.</summary>
public static class Palette
{
    public static void Set(bool dark)
    {
        if (dark) Set(Rgb(0x111111), Rgb(0x191919), Rgb(0x262626), Rgb(0x333333), Rgb(0xEFEFEF), Rgb(0x9C9C9C), Rgb(0xFBB315), Rgb(0xF0716F));
        else Set(Rgb(0xF3F3F3), Rgb(0xFFFFFF), Rgb(0xEAEAEA), Rgb(0xD9D9D9), Rgb(0x191919), Rgb(0x5F5F5F), Rgb(0x8A5A00), Rgb(0xB3261E));
    }

    public static void Set(Color page, Color card, Color raised, Color border, Color text, Color muted, Color warning, Color critical)
    {
        (Ui.Page.Color, Ui.Card.Color, Ui.Raised.Color, Ui.Border.Color) = (page, card, raised, border);
        (Ui.Text.Color, Ui.Muted.Color, Ui.Warning.Color, Ui.Critical.Color) = (text, muted, warning, critical);
    }

    /// <summary>A very dark or very pale accent would vanish against the cards, so it is moved until it reads.</summary>
    public static void SetAccent(Color wanted)
    {
        var accent = Readable(wanted, Ui.Card.Color, Ui.Text.Color);
        Ui.Accent.Color = accent;
        Ui.AccentFill.Color = Color.FromArgb(28, accent.R, accent.G, accent.B);
        Ui.OnAccent.Color = Contrast(accent, Colors.White) >= Contrast(accent, Colors.Black) ? Colors.White : Colors.Black;
    }

    public static Color Rgb(int rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static Color Readable(Color c, Color background, Color toward)
    {
        for (int i = 0; i < 20 && Contrast(c, background) < 3; i++)
        {
            byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * .1);
            c = Color.FromRgb(Mix(c.R, toward.R), Mix(c.G, toward.G), Mix(c.B, toward.B));
        }
        return c;
    }

    public static double Contrast(Color a, Color b)
    {
        static double Linear(byte v) => v / 255.0 is var x && x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4);
        static double Luminance(Color c) => .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
}
