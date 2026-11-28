using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.NETCore.Client;

namespace Simulacra.Isolation;

/// <summary>
/// Attaches the native profiler to this process and talks to it through its exports.
/// </summary>
internal static unsafe class ProfilerBridge
{
    private static readonly Guid _profilerGuid = new("5D0B4A3E-8F0C-4C3B-9C55-7E2B1D3C9A61");

    // Held as nint and cast where they're called: Visual Studio's Code Metrics fails on a member whose type is a
    // function pointer
    private static nint _rewrite;
    private static nint _lastError;

    /// <summary>
    /// Why the profiler is not active, or <see langword="null"/> when it is.
    /// </summary>
    public static string? Failure { get; private set; } = "The isolation startup hook did not run, so non-virtual members and sealed classes can't be mocked. Simulacra.Isolation's build targets (which Doppelganger.Isolation brings along) register it in runtimeconfig.json.";

    public static void Attach()
    {
        try
        {
            var path = FindProfiler();

            // The diagnostics port lets a process attach a profiler to itself: no CORECLR_* environment variables
            new DiagnosticsClient(Environment.ProcessId).AttachProfiler(TimeSpan.FromSeconds(30), _profilerGuid, path, []);

            // The runtime loaded the library for the attach; loading it again returns the same instance
            var library = NativeLibrary.Load(path);
            var setHooks = (delegate* unmanaged<nint, nint, int>)NativeLibrary.GetExport(library, "simulacra_set_hooks");
            _rewrite = NativeLibrary.GetExport(library, "simulacra_rewrite");
            _lastError = NativeLibrary.GetExport(library, "simulacra_last_error");

            var shouldIntercept = (nint)(delegate*<int, object?, bool>)&SimulacrumHooks.ShouldIntercept;
            var intercept = (nint)(delegate*<int, object?, object?[], object?>)&SimulacrumHooks.Intercept;
            Marshal.ThrowExceptionForHR(setHooks(shouldIntercept, intercept));

            Failure = null;
        }
#pragma warning disable CA1031 // A failing startup hook would stop the test host; report it on first use instead
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Failure = $"The isolation profiler could not attach, so non-virtual members and sealed classes can't be mocked: {ex.Message}";
        }
    }

    public static void Rewrite(MethodBase method, int id)
    {
        if (Failure is not null)
        {
            throw new InvalidOperationException(Failure);
        }

        var modulePath = method.Module.FullyQualifiedName;

        fixed (char* path = modulePath)
        {
            var result = ((delegate* unmanaged<char*, int, int, int, int>)_rewrite)(path, modulePath.Length, method.MetadataToken, id);

            if (result < 0)
            {
                throw new InvalidOperationException($"Could not rewrite {method.DeclaringType}.{method.Name} (0x{result:x8}): {LastError()}");
            }
        }
    }

    public static string LastError()
    {
        var buffer = stackalloc char[1024];
        var length = ((delegate* unmanaged<char*, int, int>)_lastError)(buffer, 1024);
        return new string(buffer, 0, length);
    }

    private static string FindProfiler()
    {
        var fileName = OperatingSystem.IsWindows() ? "Simulacra.Isolation.Profiler.dll"
            : OperatingSystem.IsMacOS() ? "Simulacra.Isolation.Profiler.dylib"
            : "Simulacra.Isolation.Profiler.so";

        // A distro-built runtime (Ubuntu's dotnet packages, for one) reports a distro RID such as ubuntu.24.04-x64,
        // while the package ships the profiler under the portable RID (linux-x64), so look under both
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", fileName),
            Path.Combine(AppContext.BaseDirectory, "runtimes", PortableRuntimeIdentifier(), "native", fileName),
            Path.Combine(AppContext.BaseDirectory, fileName),
        ];

        return candidates.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException($"No profiler for {RuntimeInformation.RuntimeIdentifier} in {AppContext.BaseDirectory}", fileName);
    }

    private static string PortableRuntimeIdentifier()
    {
        var os = OperatingSystem.IsWindows() ? "win"
            : OperatingSystem.IsMacOS() ? "osx"
            : RuntimeInformation.RuntimeIdentifier.Contains("musl", StringComparison.Ordinal) ? "linux-musl"
            : "linux";

        var architecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.X86 => "x86",
            Architecture.Arm64 => "arm64",
            Architecture.Arm => "arm",
            var other => other.ToString(),
        };

        return $"{os}-{architecture}";
    }
}
