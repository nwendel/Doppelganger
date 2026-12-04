using System.Diagnostics;
using System.Globalization;

namespace Simulacra.Isolation;

// Times the startup hook's steps, and what the process does after it, for finding where a slow or hung test host
// stops. Off unless SIMULACRA_ISOLATION_LOG names a folder; each process then writes its own file there, flushed after
// every line, so a process killed mid-attach still leaves what it got through
internal sealed class StartupLog
{
    public const string FolderVariable = "SIMULACRA_ISOLATION_LOG";

    // An exception thrown while writing is itself a first chance exception; this keeps that from logging again
    [ThreadStatic]
    private static bool _writing;

    private readonly string _path;
    private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

    // Threads log at once; appending to the file from two of them can fail on Windows
    private readonly Lock _lock = new();

    // Lives as long as the process, and is held so it isn't collected
    private static Timer? _heartbeat;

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

    // After the hook: every assembly loaded and first chance exception, a line every five seconds while the process
    // lives, and its exit, so a gap in the log shows what the process was waiting on
    public void Follow()
    {
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) => Write($"Loaded assembly {e.LoadedAssembly.GetName().Name}");
        AppDomain.CurrentDomain.FirstChanceException += (_, e) => Write($"First chance {e.Exception.GetType().FullName}: {e.Exception.Message}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Write("Process exiting");
        _heartbeat = new Timer(_ => Write("Alive"), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
    }

    public void Write(string message)
    {
        if (_writing)
        {
            return;
        }

        _writing = true;
        try
        {
            var line = string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:HH:mm:ss.fff} +{_stopwatch.ElapsedMilliseconds,6} ms [{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}");
            lock (_lock)
            {
                File.AppendAllText(_path, line);
            }
        }
#pragma warning disable CA1031 // Logging must never stop the test host
        catch (Exception)
#pragma warning restore CA1031
        {
        }
        finally
        {
            _writing = false;
        }
    }
}
