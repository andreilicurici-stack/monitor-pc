using System.Diagnostics;
using System.IO;
using System.Text;
using System.Xml.Linq;

namespace PcMonitor;

/// <summary>Starts the app at sign-in through Task Scheduler, the only way to do so elevated without a prompt each time.</summary>
public static class Autostart
{
    private const string TaskName = "Monitor PC";

    public static bool CanChange => Environment.IsPrivilegedProcess;
    public static bool IsOn => Run("/Query", "/TN", TaskName) == 0;

    /// <summary>For the uninstaller: removes the task unless it starts a copy of the app somewhere else.</summary>
    public static void RemoveIfThisCopy()
    {
        if (Output("/Query", "/TN", TaskName, "/XML") is { } xml && xml.Contains(">" + System.Security.SecurityElement.Escape(Environment.ProcessPath) + "<", StringComparison.OrdinalIgnoreCase))
            Set(false);
    }

    /// <summary>Needs administrator rights. Returns false if Windows refused.</summary>
    public static bool Set(bool on)
    {
        if (!on) return Run("/Delete", "/TN", TaskName, "/F") == 0;
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        string user = Environment.UserDomainName + "\\" + Environment.UserName;
        var task = new XElement(ns + "Task", new XAttribute("version", "1.2"),
            new XElement(ns + "Triggers", new XElement(ns + "LogonTrigger", new XElement(ns + "UserId", user))),
            new XElement(ns + "Principals", new XElement(ns + "Principal", new XAttribute("id", "Author"),
                new XElement(ns + "UserId", user), new XElement(ns + "LogonType", "InteractiveToken"),
                new XElement(ns + "RunLevel", "HighestAvailable"))),
            new XElement(ns + "Settings",
                new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                new XElement(ns + "DisallowStartIfOnBatteries", false), new XElement(ns + "StopIfGoingOnBatteries", false),
                new XElement(ns + "ExecutionTimeLimit", "PT0S")), // the default would stop the app after three days
            new XElement(ns + "Actions", new XAttribute("Context", "Author"), new XElement(ns + "Exec",
                new XElement(ns + "Command", Environment.ProcessPath), new XElement(ns + "Arguments", "--no-elevate"))));
        string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            File.WriteAllText(file, "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n" + task, Encoding.Unicode);
            return Run("/Create", "/TN", TaskName, "/XML", file, "/F") == 0;
        }
        finally { File.Delete(file); }
    }

    private static ProcessStartInfo Command(string[] args) =>
        new(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args) { CreateNoWindow = true, UseShellExecute = false };

    private static int Run(params string[] args)
    {
        using var p = Process.Start(Command(args))!;
        p.WaitForExit();
        return p.ExitCode;
    }

    private static string? Output(params string[] args)
    {
        var start = Command(args);
        start.RedirectStandardOutput = true;
        using var p = Process.Start(start)!;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode == 0 ? text : null;
    }
}
