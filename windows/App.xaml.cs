using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using LibreHardwareMonitor.PawnIo;

namespace PcMonitor;

/// <summary>
/// Options: --demo (invented values), --no-elevate (skip the administrator prompt),
/// --images FOLDER (with default settings, save every page as PNG after 20 seconds and exit),
/// --theme light|dark (ignore the Windows mode),
/// --report FILE (write everything detected to a text file and exit),
/// --fan-guard (used by the app itself, see FanGuard),
/// --uninstall (used by the uninstaller: stop starting with Windows and exit).
/// </summary>
public partial class App : Application
{
    private const string NoElevate = "--no-elevate";
    private const string Restart = "--restart";
    private static Mutex? _single;
    private static EventWaitHandle? _callBack;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) => Log.Write(ex.Exception);

        if (e.Args.Contains("--uninstall"))
        {
            Autostart.RemoveIfThisCopy();
            Shutdown();
            return;
        }
        int guard = Array.IndexOf(e.Args, FanGuard.Option);
        if (guard >= 0)
        {
            try { FanGuard.Watch(e.Args[(guard + 1)..]); }
            catch (Exception ex) { Log.Write(ex); }
            Shutdown();
            return;
        }
        int report = Array.IndexOf(e.Args, "--report");
        if (report >= 0 && report + 1 < e.Args.Length)
        {
            int code = 0;
            try { WriteReport(e.Args[report + 1]); }
            catch (Exception ex) { Log.Write(ex); code = 1; }
            Shutdown(code);
            return;
        }

        bool demo = e.Args.Contains("--demo");
        if (!demo && !e.Args.Contains(NoElevate) && !Environment.IsPrivilegedProcess && RestartElevated(replaceThis: false))
        {
            Shutdown();
            return;
        }
        int images = Array.IndexOf(e.Args, "--images");
        Settings.Persistent = images < 0;
        Settings.Load();
        // Checked only here, so that the unelevated copy that merely asks for rights never counts.
        if (!demo && images < 0 && !IsOnlyInstance(waitForOld: e.Args.Contains(Restart))) { Shutdown(); return; }
        int theme = Array.IndexOf(e.Args, "--theme");
        if (theme >= 0 && theme + 1 < e.Args.Length) Settings.Current.Theme = e.Args[theme + 1];
        Theme.Refresh();
        var window = new MainWindow(demo);
        MainWindow = window;
        if (_callBack is not null)
            ThreadPool.RegisterWaitForSingleObject(_callBack, (_, _) => Dispatcher.BeginInvoke(window.BringBack), null, Timeout.Infinite, false);
        Exit += (_, args) => End(window, args.ApplicationExitCode);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        window.Show();
        if (Settings.Current.StartAsWidget && images < 0) window.EnterWidget();

        if (images >= 0 && images + 1 < e.Args.Length)
        {
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            timer.Tick += async (_, _) => { timer.Stop(); await window.SaveImages(e.Args[images + 1]); window.Close(); };
            timer.Start();
        }
    }

    /// <summary>True if no other copy runs. Otherwise asks that copy to show itself.</summary>
    private static bool IsOnlyInstance(bool waitForOld)
    {
        try
        {
            _callBack = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PcMonitor.Show");
            _single = new Mutex(false, @"Local\PcMonitor.Single");
            try { if (_single.WaitOne(waitForOld ? 10_000 : 0)) return true; }
            catch (AbandonedMutexException) { return true; } // the earlier copy crashed
            _callBack.Set();
        }
        catch (UnauthorizedAccessException) // the other copy is elevated and this one is not
        {
            MessageBox.Show("Monitor PC este deja pornit.", "Monitor PC");
        }
        return false;
    }

    /// <summary>Ends the process for certain: threads of the sensor library could otherwise keep it alive without a window.</summary>
    private static void End(MainWindow window, int code)
    {
        new Thread(() => { Thread.Sleep(5000); Process.GetCurrentProcess().Kill(); }) { IsBackground = true }.Start();
        Task.Run(window.ReleaseSensors).Wait(3000);
        Environment.Exit(code);
    }

    /// <param name="replaceThis">True when this copy already runs and is about to close, so the new one has to wait for it.</param>
    /// <summary>Starts an elevated copy. Returns false when the user declines the Windows prompt.</summary>
    public static bool RestartElevated(bool replaceThis = true)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, replaceThis ? NoElevate + " " + Restart : NoElevate) { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (Win32Exception) { return false; }
    }

    private static void WriteReport(string path)
    {
        using var source = new HardwareSource();
        source.Read();
        Thread.Sleep(1500); // loads and transfer rates need two samples
        var text = new StringBuilder()
            .AppendLine($"Administrator: {Environment.IsPrivilegedProcess}, PawnIO: {PawnIo.Version?.ToString() ?? "neinstalat"}");
        foreach (var d in source.Read())
        {
            text.AppendLine().AppendLine($"[{d.Type}] {d.Name}");
            foreach (var r in d.Readings) text.AppendLine($"  {r.Type,-12} {r.Name,-36} {Format.Value(r.Type, r.Value)}");
        }
        File.WriteAllText(path, text.ToString(), Encoding.UTF8);
    }
}
