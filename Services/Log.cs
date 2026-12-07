using System.IO;

namespace NotchApp.Services;

/// <summary>Tiny debug log, only written when NOTCHAPP_LOG=1 is set or debug.flag exists.</summary>
public static class Log
{
    // NOTCHAPP_LOG=1, or a "debug.flag" file in the settings folder (stays on across restarts)
    static readonly bool Enabled = Environment.GetEnvironmentVariable("NOTCHAPP_LOG") == "1"
        || File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lagoon", "debug.flag"));
    static readonly string PathName = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Lagoon.log");

    public static void Write(string message)
    {
        if (!Enabled) return;
        try { File.AppendAllText(PathName, $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}"); } catch { }
    }
}
