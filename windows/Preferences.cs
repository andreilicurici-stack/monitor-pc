using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PcMonitor;

public sealed class PreferencesWindow : Window
{
    public PreferencesPage Page { get; } = new();

    public PreferencesWindow()
    {
        Title = "Preferințe – Monitor PC";
        (Width, Height, MinWidth, MinHeight) = (760, 820, 640, 400);
        Background = Ui.Page;
        FontFamily = new FontFamily("Segoe UI");
        Content = new ScrollViewer { Content = Page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Page.Attach();
        Closed += (_, _) => Page.Detach();
        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);
    }
}
