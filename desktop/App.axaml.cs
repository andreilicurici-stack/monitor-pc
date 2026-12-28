using System.Text;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace PcMonitor;

/// <summary>
/// Options: --demo (invented values), --images FOLDER (with default settings, save every page as PNG after 20 seconds and exit),
/// --theme light|dark (ignore the system's look), --report FILE (write everything detected to a text file and exit),
/// --sysroot FOLDER (Linux: read sensors from a copy of /proc and /sys).
/// </summary>
public sealed partial class App : Application
{
    private static string[] _args = [];

    [STAThread]
    public static int Main(string[] args)
    {
        _args = args;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception x) Log.Write(x); };
        if (Option("--report") is { } report)
        {
            try { WriteReport(report); return 0; }
            catch (Exception e) { Log.Write(e); return 1; }
        }
        Settings.Persistent = Option("--images") is null;
        Settings.Load();
        if (Settings.Persistent && !Demo && !SingleInstance.Claim()) return 0;
        if (Option("--theme") is { } theme) Settings.Current.Theme = theme;
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args, ShutdownMode.OnMainWindowClose);
    }

    public static bool Demo => _args.Contains("--demo");

    private static string? Option(string name) =>
        Array.IndexOf(_args, name) is >= 0 and var i && i + 1 < _args.Length ? _args[i + 1] : null;

    public static ISensorSource CreateSource() => Demo ? new DemoSource()
        : OperatingSystem.IsMacOS() ? new MacSource() : new LinuxSource(Option("--sysroot") ?? "/");

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        Dispatcher.UIThread.UnhandledException += (_, e) => Log.Write(e.Exception);
        Theme.Refresh();
        var window = new MainWindow(Demo);
        desktop.MainWindow = window;
        // A click on the Dock icon while only the widget or nothing is on screen.
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime dock)
            dock.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) window.BringBack(); };
        var images = Option("--images");
        if (images is null && Settings.Current.StartAsWidget) window.Opened += EnterWidget;
        if (images is not null)
            DispatcherTimer.RunOnce(async () =>
            {
                int code = 0;
                try { await window.SaveImages(images); }
                catch (Exception e) { Log.Write(e); code = 1; }
                desktop.Shutdown(code);
            }, TimeSpan.FromSeconds(20));

        void EnterWidget(object? sender, EventArgs e)
        {
            window.Opened -= EnterWidget; // only for the first time it opens
            Dispatcher.UIThread.Post(window.EnterWidget);
        }
    }

    private static void WriteReport(string path)
    {
        using var source = CreateSource();
        source.Read();
        Thread.Sleep(1500); // loads and transfer rates need two samples
        var text = new StringBuilder().AppendLine($"{System.Runtime.InteropServices.RuntimeInformation.OSDescription}, {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        foreach (var d in source.Read())
        {
            text.AppendLine().AppendLine($"[{d.Type}] {d.Name}");
            foreach (var r in d.Readings) text.AppendLine($"  {r.Type,-12} {r.Name,-36} {Format.Value(r.Type, r.Value)}");
        }
        File.WriteAllText(path, text.ToString());
    }
}

/// <summary>Keeps a second copy from starting; the second one asks the first to show itself instead.</summary>
public static class SingleInstance
{
    private static readonly string Folder = Path.Combine(Settings.SystemFolder, "PcMonitor");
    private static readonly string Call = Path.Combine(Folder, "arata");
    private static FileStream? _lock;

    public static bool Claim()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            _lock = new FileStream(Path.Combine(Folder, "pornit"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            File.Delete(Call);
            return true;
        }
        catch (UnauthorizedAccessException) { return true; } // cannot tell, so rather start
        catch (IOException) when (Directory.Exists(Folder))
        {
            try { File.WriteAllText(Call, ""); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return false;
        }
        catch (IOException) { return true; }
    }

    /// <summary>True once after another copy was started.</summary>
    public static bool WasCalled()
    {
        if (_lock is null || !File.Exists(Call)) return false;
        File.Delete(Call);
        return true;
    }
}
