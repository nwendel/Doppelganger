using System.Diagnostics;
using System.Globalization;

namespace Simulacra.Isolation;

// Times the startup hook's steps, for finding where a slow or hung test host stops. Off unless
// SIMULACRA_ISOLATION_LOG names a folder; each process then writes its own file there, flushed after every line, so a
// process killed mid-attach still leaves what it got through
internal sealed class StartupLog
{
    public const string FolderVariable = "SIMULACRA_ISOLATION_LOG";

    private readonly string _path;
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

    private StartupLog(string path)
    {
        _path = path;
    }

    public static StartupLog? Open()
    {
        var folder = Environment.GetEnvironmentVariable(FolderVariable);
        if (string.IsNullOrEmpty(folder))
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(folder);
            using var process = Process.GetCurrentProcess();
            var log = new StartupLog(Path.Combine(folder, $"{process.ProcessName}-{Environment.ProcessId}.log"));
            log.Write($"{Environment.CommandLine}; process started {(DateTime.Now - process.StartTime).TotalMilliseconds:F0} ms ago");
            return log;
        }
#pragma warning disable CA1031 // Logging must never stop the test host
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    public void Write(string message)
    {
        try
        {
            var line = string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:HH:mm:ss.fff} +{_stopwatch.ElapsedMilliseconds,6} ms [{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}");
            File.AppendAllText(_path, line);
        }
#pragma warning disable CA1031 // Logging must never stop the test host
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }
}
