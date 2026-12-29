using System.Diagnostics;
using System.Windows;

namespace PcMonitor;

/// <summary>
/// The motherboard keeps the last speed it was given, even if the program that set it is gone. So while the app controls fans,
/// a second small process watches it. If the app is killed or hangs, that process runs the controlled fans at full speed and says so.
/// </summary>
public sealed class FanGuard : IDisposable
{
    public const string Option = "--fan-guard";
    private const int SilentSeconds = 30;
    private Process? _process;
    private EventWaitHandle? _alive, _done;

    /// <summary>Call after every reading while fans are controlled.</summary>
    public void Beat()
    {
        if (_process is null or { HasExited: true })
        {
            Close();
            string id = Guid.NewGuid().ToString("N");
            _alive = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PcMonitor.Alive." + id);
            _done = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\PcMonitor.Done." + id);
            _process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [Option, Environment.ProcessId.ToString(), id]) { UseShellExecute = false })
                ?? throw new InvalidOperationException("Procesul de siguranță nu a pornit.");
        }
        _alive!.Set();
    }

    /// <summary>Call only once every fan is back with the motherboard.</summary>
    public void Dispose()
    {
        _done?.Set();
        Close();
    }

    private void Close()
    {
        _process?.Dispose();
        _alive?.Dispose();
        _done?.Dispose();
        (_process, _alive, _done) = (null, null, null);
    }

    /// <summary>The body of the second process. Its arguments are the app's process id and the name of the events.</summary>
    public static void Watch(string[] args)
    {
        using var app = Process.GetProcessById(int.Parse(args[0]));
        using var alive = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PcMonitor.Alive." + args[1]);
        using var done = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\PcMonitor.Done." + args[1]);
        using var ended = new ManualResetEvent(false);
        app.EnableRaisingEvents = true;
        app.Exited += (_, _) => ended.Set();
        if (app.HasExited) ended.Set();

        // Two silent periods in a row: the first may only be the PC having slept.
        for (int silent = 0; silent < 2;)
        {
            int which = WaitHandle.WaitAny([done, ended, alive], TimeSpan.FromSeconds(SilentSeconds));
            if (which == 0) return;
            if (which == 1) break;
            silent = which == 2 ? 0 : silent + 1;
        }

        var source = new HardwareSource(boardOnly: true); // not disposed: closing it would undo the speeds set here
        source.Read();
        // An output that shows a percentage is the one left in the app's hands; the board's own show none.
        foreach (var fan in source.Fans.Where(f => f.Percent is not null)) source.SetFan(fan.Id, 100);
        MessageBox.Show("Monitor PC s-a oprit neașteptat în timp ce controla ventilatoarele. Pentru siguranță, ele merg acum la viteză maximă.\n\n" +
            "Repornește calculatorul ca să revină la reglajul automat al plăcii de bază.", "Monitor PC", MessageBoxButton.OK, MessageBoxImage.Warning,
            MessageBoxResult.OK, MessageBoxOptions.DefaultDesktopOnly);
        Environment.Exit(0);
    }
}
