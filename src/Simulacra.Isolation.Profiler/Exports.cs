using System.Runtime.InteropServices;
using Silhouette;

namespace Simulacra.Isolation.Profiler;

/// <summary>
/// What Simulacra.Isolation calls after attaching: the profiler is already loaded in the process, so the managed
/// side loads the same library again and calls these exports directly.
/// </summary>
internal static unsafe class Exports
{
    [UnmanagedCallersOnly(EntryPoint = "simulacra_set_hooks")]
    public static int SetHooks(nint shouldIntercept, nint intercept)
    {
        if (IsolationProfiler.Instance is not { } profiler)
        {
            return HResult.E_FAIL;
        }

        profiler.SetHooks(shouldIntercept, intercept);
        return HResult.S_OK;
    }

    [UnmanagedCallersOnly(EntryPoint = "simulacra_rewrite")]
    public static int Rewrite(char* modulePath, int modulePathLength, int methodToken, int methodId)
    {
        if (IsolationProfiler.Instance is not { } profiler)
        {
            return HResult.E_FAIL;
        }

        var path = new string(modulePath, 0, modulePathLength);

        // As in Silhouette's sample, ReJIT is requested from a thread of the profiler's own runtime, not from the calling
        // thread of the instrumented runtime
        return Task.Run(() => profiler.Rewrite(path, methodToken, methodId)).Result;
    }

    [UnmanagedCallersOnly(EntryPoint = "simulacra_last_error")]
    public static int LastError(char* buffer, int bufferLength)
    {
        var error = IsolationProfiler.Instance?.LastError ?? string.Empty;
        var length = Math.Min(error.Length, bufferLength);

        error.AsSpan(0, length).CopyTo(new Span<char>(buffer, bufferLength));
        return length;
    }
}
