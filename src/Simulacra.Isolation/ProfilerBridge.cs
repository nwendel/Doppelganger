using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.NETCore.Client;

namespace Simulacra.Isolation;

internal static unsafe class ProfilerBridge
{
    private static readonly Guid _profilerGuid = new("5D0B4A3E-8F0C-4C3B-9C55-7E2B1D3C9A61");

    // Held as nint and cast where they're called: Visual Studio's Code Metrics fails on a member whose type is a
    // function pointer
    private static nint _rewrite;
    private static nint _lastError;
    private static nint _markCalls;

    // The marker in front of a call in the user's own code, for wrappers that mark calls the same way
    public static nint MarkOwnCallPointer => (nint)(delegate*<int, void>)&SimulacrumHooks.MarkOwnCall;

    private static nint _rewriteFailure;
    private static string? _rewriteFailureText;

    private static string? _editFailure;

    // Why the profiler isn't active, or null when it is: the attach failed, Hot Reload edited code, or a method could not
    // be rewritten
    public static string? Failure => AttachFailure ?? _editFailure ?? RewriteFailure();

    public static string? AttachFailure { get; private set; } = "The isolation startup hook did not run, so non-virtual members and sealed classes can't be mocked. Simulacra.Isolation's build targets (which Doppelganger.Isolation brings along) register it in runtimeconfig.json.";

    public static void Attach(StartupLog? log)
    {
        try
        {
            var path = FindProfiler();
            log?.Write($"Attaching {path}");

            // Self-attach through the diagnostics port, no CORECLR_* environment variables needed
            new DiagnosticsClient(Environment.ProcessId).AttachProfiler(TimeSpan.FromSeconds(30), _profilerGuid, path, []);
            log?.Write("Attached");

            // Already loaded by the attach; this returns the same instance
            var library = NativeLibrary.Load(path);
            log?.Write("Loaded");
            var setHooks = (delegate* unmanaged<nint, nint, nint, nint, nint, int>)NativeLibrary.GetExport(library, "simulacra_set_hooks");
            _markCalls = NativeLibrary.GetExport(library, "simulacra_mark_calls");
            _rewrite = NativeLibrary.GetExport(library, "simulacra_rewrite");
            _lastError = NativeLibrary.GetExport(library, "simulacra_last_error");
            _rewriteFailure = NativeLibrary.GetExport(library, "simulacra_rewrite_failure");

            var shouldIntercept = (nint)(delegate*<int, object?, bool>)&SimulacrumHooks.ShouldIntercept;
            var intercept = (nint)(delegate*<int, object?, object?[], object?>)&SimulacrumHooks.Intercept;
            var interceptGeneric = (nint)(delegate*<int, object?, object?[], RuntimeTypeHandle[], object?>)&SimulacrumHooks.InterceptGeneric;
            var getOutput = (nint)(delegate*<int, object?>)&SimulacrumHooks.GetOutput;
            var markOwnCall = MarkOwnCallPointer;
            Marshal.ThrowExceptionForHR(setHooks(shouldIntercept, intercept, interceptGeneric, getOutput, markOwnCall));

            AttachFailure = null;
        }
#pragma warning disable CA1031 // A failing startup hook would stop the test host; report it on first use instead
        catch (Exception ex)
#pragma warning restore CA1031
        {
            AttachFailure = $"The isolation profiler could not attach, so non-virtual members and sealed classes can't be mocked: {ex.Message}";
        }
    }

    // Rewriting a method adds metadata to its module, which an edit made from the module as it was built doesn't expect.
    // Neither the edited code nor what is rewritten after it can be relied on from then on.
    public static void ReportEdit()
    {
        if (AttachFailure is null)
        {
            _editFailure = "Hot Reload or Edit and Continue changed code in this process after the isolation profiler started rewriting it. The two can't be combined: the edited code may fail to run, and non-virtual members, sealed classes and statics can't be mocked reliably any more. Run the tests again.";
        }
    }

    // outputs has a bit for each parameter, by position, that the prologue assigns after the call
    public static void Rewrite(MethodBase method, int id, long outputs)
    {
        if (AttachFailure is { } failure)
        {
            throw new IsolationException(failure);
        }

        var modulePath = method.Module.FullyQualifiedName;

        fixed (char* path = modulePath)
        {
            var result = ((delegate* unmanaged<char*, int, int, int, long, int>)_rewrite)(path, modulePath.Length, method.MetadataToken, id, outputs);

            if (result < 0)
            {
                throw new IsolationException($"Could not rewrite {method.DeclaringType}.{method.Name} (0x{result:x8}): {LastError()}");
            }
        }
    }

    // Marks the calls in caller whose operand is one of operandTokens (tokens of caller's module) with their id. wrappers
    // stand in for the methods where caller takes their address, or are 0.
    public static void MarkCalls(MethodBase caller, int[] operandTokens, int[] ids, long[] wrappers)
    {
        if (AttachFailure is { } failure)
        {
            throw new IsolationException(failure);
        }

        var modulePath = caller.Module.FullyQualifiedName;

        // One block per pinned array: StyleCop wants braces around each
        fixed (char* path = modulePath)
        {
            fixed (int* tokens = operandTokens)
            {
                fixed (int* hookIds = ids)
                {
                    fixed (long* wrapperPointers = wrappers)
                    {
                        var result = ((delegate* unmanaged<char*, int, int, int*, int*, long*, int, int>)_markCalls)(path, modulePath.Length, caller.MetadataToken, tokens, hookIds, wrapperPointers, operandTokens.Length);
                        if (result < 0)
                        {
                            throw new IsolationException($"Could not mark calls in {caller.DeclaringType}.{caller.Name} (0x{result:x8}): {LastError()}");
                        }
                    }
                }
            }
        }
    }

    // Once set, it stays: the method it names runs unchanged for good
    private static string? RewriteFailure()
    {
        if (_rewriteFailureText is not null || _rewriteFailure == 0)
        {
            return _rewriteFailureText;
        }

        var buffer = stackalloc char[1024];
        var length = ((delegate* unmanaged<char*, int, int>)_rewriteFailure)(buffer, 1024);
        return length == 0 ? null : _rewriteFailureText = new string(buffer, 0, length);
    }

    public static string LastError()
    {
        var buffer = stackalloc char[1024];
        var length = ((delegate* unmanaged<char*, int, int>)_lastError)(buffer, 1024);
        return new string(buffer, 0, length);
    }

    private static string FindProfiler()
    {
        var fileName = OperatingSystem.IsWindows()
            ? "Simulacra.Isolation.Profiler.dll"
            : OperatingSystem.IsMacOS()
                ? "Simulacra.Isolation.Profiler.dylib"
                : "Simulacra.Isolation.Profiler.so";

        // Distro-built runtimes report e.g. ubuntu.24.04-x64, but the profiler ships under linux-x64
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
        var os = OperatingSystem.IsWindows()
            ? "win"
            : OperatingSystem.IsMacOS()
                ? "osx"
                : RuntimeInformation.RuntimeIdentifier.Contains("musl", StringComparison.Ordinal)
                    ? "linux-musl"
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
