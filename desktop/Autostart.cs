namespace PcMonitor;

/// <summary>Starting together with the desktop, through the file each system reads at sign-in.</summary>
public static class Autostart
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly string FilePath = OperatingSystem.IsMacOS()
        ? Path.Combine(Home, "Library", "LaunchAgents", "ro.monitorpc.app.plist")
        : Path.Combine(Settings.SystemFolder, "autostart", "monitor-pc.desktop");

    public static bool CanChange => true;
    public static bool IsOn => File.Exists(FilePath);

    /// <summary>Returns false if the system refused.</summary>
    public static bool Set(bool on)
    {
        try
        {
            if (!on) { File.Delete(FilePath); return true; }
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var program = Environment.ProcessPath!;
            File.WriteAllText(FilePath, OperatingSystem.IsMacOS()
                ? $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0"><dict>
                  <key>Label</key><string>ro.monitorpc.app</string>
                  <key>ProgramArguments</key><array><string>{System.Security.SecurityElement.Escape(program)}</string></array>
                  <key>RunAtLoad</key><true/>
                </dict></plist>
                """
                : $"""
                [Desktop Entry]
                Type=Application
                Name=Monitor PC
                Exec="{program.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("%", "%%")}"
                Terminal=false

                """);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write(e); return false; }
    }
}
