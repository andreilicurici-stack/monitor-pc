using System.IO;

namespace PcMonitor;

public static class Log
{
    /// <summary>Appends to erori.log in the app's local data folder.</summary>
    public static void Write(Exception e)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "PcMonitor");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "erori.log"), $"{DateTime.Now:s} {e}\n");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
}
